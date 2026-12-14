namespace Bqc;

public record Target(string Id, string Name)
{
    public override string ToString() => Name;
}

public record Profile(string App, Target? Output, Target? Input, bool Running = false)
{
    public override string ToString() => $"{App}  ·  {(Running ? "Running" : "Foreground")}   →   {Output?.Name ?? "Auto"}  /  {Input?.Name ?? "Auto"}";
}

public record Rules
{
    public bool Enabled { get; init; }
    public int OverrideMinutes { get; init; }
    public bool RememberVolume { get; init; }
    public List<Target> Outputs { get; init; } = [];
    public List<Target> Inputs { get; init; } = [];
    public List<Profile> Profiles { get; init; } = [];

    public bool NeedsForeground() => Enabled && Profiles.Any(p => !p.Running);
    public bool NeedsRunning() => Enabled && Profiles.Any(p => p.Running);
    public bool NeedsAudio() => Enabled && (Outputs.Count > 0 || Inputs.Count > 0 || Profiles.Count > 0);

    public Target? Choose(string app, bool input, HashSet<string> active, ISet<string>? running = null)
    {
        var profile = Profiles.FirstOrDefault(p => !p.Running && p.App.Equals(app, StringComparison.OrdinalIgnoreCase));
        var preferred = input ? profile?.Input : profile?.Output;
        if (preferred != null && active.Contains(preferred.Id)) return preferred;
        if (running != null)
            foreach (var match in Profiles.Where(p => p.Running && running.Contains(p.App)))
            {
                var target = input ? match.Input : match.Output;
                if (target != null && active.Contains(target.Id)) return target;
            }
        return (input ? Inputs : Outputs).FirstOrDefault(target => active.Contains(target.Id));
    }
}

public sealed class Router
{
    private readonly Dictionary<bool, string?[]> saved = new();
    private readonly Dictionary<bool, (string Id, HashSet<string> Active)> expected = new();
    private readonly Dictionary<bool, (string Id, DateTimeOffset Until)> paused = new();
    public string PauseText => string.Join("  ·  ", paused.Select(p =>
        $"{(p.Key ? "Mic" : "Playback")} paused until {p.Value.Until.LocalDateTime:t}"));

    public void Resume()
    {
        paused.Clear();
        expected.Clear();
    }

    // Capture all roles before the first write. Windows can couple console and multimedia.
    public void Apply(Rules rules, string app, List<Endpoint> endpoints,
        Func<bool, int, string?> current, Action<string, int> set,
        ISet<string>? running = null, DateTimeOffset? timestamp = null)
    {
        var now = timestamp ?? DateTimeOffset.Now;
        foreach (var input in new[] { false, true })
        {
            var active = endpoints.Where(e => e.Input == input && e.Active).Select(e => e.Id).ToHashSet();
            var choice = rules.Enabled ? rules.Choose(app, input, active, running) : null;
            if (!rules.NeedsAudio() || rules.OverrideMinutes <= 0)
            {
                paused.Remove(input);
                expected.Remove(input);
            }
            if (choice == null && !saved.ContainsKey(input)) continue;
            var defaults = Enumerable.Range(0, 3).Select(role => current(input, role)).ToArray();
            // Windows does not identify the intent of an external default change.
            // Ignore our own writes and automatic changes during hot-plug.
            if (rules.NeedsAudio() && rules.OverrideMinutes > 0 &&
                expected.TryGetValue(input, out var prior) && prior.Active.SetEquals(active) &&
                defaults[1] is string selected && selected != prior.Id && active.Contains(selected))
            {
                paused[input] = (selected, now.AddMinutes(Math.Min(1440, rules.OverrideMinutes)));
                saved[input] = defaults;
            }
            if (paused.TryGetValue(input, out var hold))
            {
                if (hold.Until > now && active.Contains(hold.Id) && defaults[1] == hold.Id)
                {
                    expected[input] = (hold.Id, active);
                    continue;
                }
                paused.Remove(input);
            }
            saved.TryAdd(input, defaults);
            for (var role = 0; role < 3; role++)
            {
                var id = choice?.Id ?? saved[input][role];
                if (id != null && active.Contains(id) && id != defaults[role]) set(id, role);
            }
            if (choice == null)
            {
                saved.Remove(input);
                expected.Remove(input);
            }
            else if (rules.OverrideMinutes > 0) expected[input] = (choice.Id, active);
        }
    }
}
