namespace Bqc;

// Only process IDs and strings cross the UI/worker boundary. No synchronous
// dispatcher calls from Windows event callbacks.
internal sealed class Automation
{
    private readonly Router router = new();
    private readonly VolumeMemory volumes = new();
    private static readonly string VolumeFile = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "BQC", "volumes.json");
    private bool volumesLoaded, volumeActive, resumeRequested;
    private readonly SemaphoreSlim serial = new(1);
    private readonly WinEvent callback;
    private nint hook;
    private string lastApp = "";
    private bool stopping;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(2) };
    public Rules Rules { get; private set; }
    public event Action<string>? Error;
    public event Action<string>? PauseChanged;
    public void Resume()
    {
        resumeRequested = true;
        Schedule(false);
    }

    public Automation(Rules rules)
    {
        Rules = rules;
        callback = (_, _, _, _, _, _, _) => timer.Dispatcher.InvokeAsync(() => Schedule(true));
        timer.Tick += (_, _) => Schedule(hook == 0);
    }

    public void Configure(Rules rules)
    {
        Rules = rules;
        if (rules.NeedsForeground() && hook == 0)
            hook = SetWinEventHook(3, 3, 0, callback, 0, 0, 2); // EVENT_SYSTEM_FOREGROUND
        else if (!rules.NeedsForeground() && hook != 0)
        {
            UnhookWinEvent(hook);
            hook = 0;
        }
        timer.IsEnabled = rules.NeedsAudio() || rules.RememberVolume;
        // When the final rule goes away, restore any overrides once.
        if (timer.IsEnabled || wasEnabled || volumeActive) timer.Dispatcher.InvokeAsync(() => Schedule(true));
    }

    private bool pending, foregroundDirty;
    private async void Schedule(bool refreshApp)
    {
        if (stopping || (!timer.IsEnabled && !wasEnabled && !volumeActive)) return;
        foregroundDirty |= refreshApp;
        if (pending) return;
        pending = true;
        await serial.WaitAsync();
        pending = false;
        try
        {
            if (stopping) return;
            var rules = Rules;
            var lookup = rules.NeedsForeground() && foregroundDirty;
            var resume = resumeRequested;
            resumeRequested = false;
            foregroundDirty = false;
            wasEnabled |= rules.NeedsAudio();
            volumeActive = rules.RememberVolume;
            await Task.Run(() =>
            {
                if (resume) router.Resume();
                if (!rules.NeedsForeground()) lastApp = "";
                else if (lookup) lastApp = WindowApps.Foreground(lastApp);
                var running = rules.NeedsRunning() ? WindowApps.Running(rules.Profiles) : null;
                var endpoints = Audio.Read();
                router.Apply(rules, lastApp, endpoints, Audio.Current, Audio.Set, running);
                if (rules.RememberVolume) TrackVolume(endpoints);
                else volumes.Reset();
            });
            PauseChanged?.Invoke(router.PauseText);
            wasEnabled = rules.NeedsAudio();
        }
        catch (Exception e) { Error?.Invoke(e.Message); }
        finally { serial.Release(); }
    }

    private bool wasEnabled;

    private void TrackVolume(List<Endpoint> endpoints)
    {
        if (!volumesLoaded)
        {
            volumesLoaded = true;
            if (File.Exists(VolumeFile))
                foreach (var pair in System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, float>>(
                    File.ReadAllText(VolumeFile)) ?? [])
                    volumes.Levels[pair.Key] = pair.Value;
        }
        if (!volumes.Update(endpoints, Audio.ReadVolume, Audio.SetVolume)) return;
        Directory.CreateDirectory(Path.GetDirectoryName(VolumeFile)!);
        File.WriteAllText(VolumeFile + ".tmp", System.Text.Json.JsonSerializer.Serialize(volumes.Levels));
        File.Move(VolumeFile + ".tmp", VolumeFile, true);
    }

    public async Task Stop()
    {
        stopping = true;
        timer.Stop();
        if (hook != 0) UnhookWinEvent(hook);
        await serial.WaitAsync();
        try
        {
            if (wasEnabled)
                await Task.Run(() => router.Apply(new Rules(), "", Audio.Read(), Audio.Current, Audio.Set));
        }
        finally { serial.Release(); }
    }

    private delegate void WinEvent(nint hook, uint kind, nint window, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] static extern nint SetWinEventHook(uint min, uint max, nint dll, WinEvent callback, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(nint hook);
}

internal static class WindowApps
{
    public static HashSet<string> Running(IEnumerable<Profile> profiles)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var profile in profiles.Where(p => p.Running))
        {
            var matches = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(profile.App));
            foreach (var process in matches)
            {
                using (process)
                {
                    try { if (process.SessionId == Session) names.Add(profile.App); }
                    catch (InvalidOperationException) { } // Exited during enumeration.
                }
            }
        }
        return names;
    }

    private static readonly int Session = CurrentSession();
    private static int CurrentSession()
    {
        using var process = Process.GetCurrentProcess();
        return process.SessionId;
    }

    public static string Foreground(string previous)
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out int id);
        return id == Environment.ProcessId ? previous : Name(id);
    }

    public static string[] Visible()
    {
        var ids = new HashSet<int>();
        EnumWindows((window, _) =>
        {
            if (IsWindowVisible(window) && GetWindowTextLengthW(window) > 0)
            {
                GetWindowThreadProcessId(window, out int id);
                if (id != Environment.ProcessId) ids.Add(id);
            }
            return true;
        }, 0);
        return ids.Select(Name).Where(name => name.Length > 0).Distinct().Order().ToArray();
    }

    private static string Name(int id)
    {
        if (id <= 0) return "";
        try
        {
            using var process = Process.GetProcessById(id);
            return process.ProcessName + ".exe";
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return ""; // Exited or inaccessible.
        }
    }

    private delegate bool Visitor(nint window, nint state);
    [DllImport("user32.dll")] static extern bool EnumWindows(Visitor visitor, nint state);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] static extern int GetWindowTextLengthW(nint window);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window, out int pid);
}
