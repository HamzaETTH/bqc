namespace Bqc;

public record Target(string Id, string Name)
{
    public override string ToString() => Name;
}

public record Profile(string App, Target? Output, Target? Input)
{
    public override string ToString() => $"{App}   →   {Output?.Name ?? "Auto"}  /  {Input?.Name ?? "Auto"}";
}

public record Rules
{
    public bool Enabled { get; init; }
    public List<Target> Outputs { get; init; } = [];
    public List<Target> Inputs { get; init; } = [];
    public List<Profile> Profiles { get; init; } = [];

    public bool NeedsForeground() => Enabled && Profiles.Count > 0;
    public bool NeedsAudio() => Enabled && (Outputs.Count > 0 || Inputs.Count > 0 || Profiles.Count > 0);

    public Target? Choose(string app, bool input, HashSet<string> active)
    {
        var profile = Profiles.FirstOrDefault(p => p.App.Equals(app, StringComparison.OrdinalIgnoreCase));
        var preferred = input ? profile?.Input : profile?.Output;
        return preferred != null && active.Contains(preferred.Id) ? preferred :
            (input ? Inputs : Outputs).FirstOrDefault(target => active.Contains(target.Id));
    }
}

public sealed class Router
{
    private readonly Dictionary<bool, string?[]> saved = new();

    // Capture all roles before the first write. Windows can couple console and multimedia.
    public void Apply(Rules rules, string app, List<Endpoint> endpoints,
        Func<bool, int, string?> current, Action<string, int> set)
    {
        foreach (var input in new[] { false, true })
        {
            var active = endpoints.Where(e => e.Input == input && e.Active).Select(e => e.Id).ToHashSet();
            var choice = rules.Enabled ? rules.Choose(app, input, active) : null;
            if (choice == null && !saved.ContainsKey(input)) continue;
            var defaults = Enumerable.Range(0, 3).Select(role => current(input, role)).ToArray();
            saved.TryAdd(input, defaults);
            for (var role = 0; role < 3; role++)
            {
                var id = choice?.Id ?? saved[input][role];
                if (id != null && active.Contains(id) && id != defaults[role]) set(id, role);
            }
            if (choice == null) saved.Remove(input);
        }
    }
}
