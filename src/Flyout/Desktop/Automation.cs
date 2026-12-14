namespace Bqc;

// Only process IDs and strings cross the UI/worker boundary. No synchronous
// dispatcher calls from Windows event callbacks.
internal sealed class Automation
{
    private readonly Router router = new();
    private readonly SemaphoreSlim serial = new(1);
    private readonly WinEvent callback;
    private nint hook;
    private string lastApp = "";
    private bool stopping;
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(2) };
    public Rules Rules { get; private set; }
    public event Action<string>? Error;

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
        timer.IsEnabled = rules.NeedsAudio();
        // When the final rule goes away, restore any overrides once.
        if (timer.IsEnabled || wasEnabled) timer.Dispatcher.InvokeAsync(() => Schedule(true));
    }

    private bool pending, foregroundDirty;
    private async void Schedule(bool refreshApp)
    {
        if (stopping || (!Rules.NeedsAudio() && !wasEnabled)) return;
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
            foregroundDirty = false;
            wasEnabled |= rules.NeedsAudio();
            await Task.Run(() =>
            {
                if (!rules.NeedsForeground()) lastApp = "";
                else if (lookup) lastApp = WindowApps.Foreground(lastApp);
                router.Apply(rules, lastApp, Audio.Read(), Audio.Current, Audio.Set);
            });
            wasEnabled = rules.NeedsAudio();
        }
        catch (Exception e) { Error?.Invoke(e.Message); }
        finally { serial.Release(); }
    }

    private bool wasEnabled;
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
