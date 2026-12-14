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
    public Rules Rules { get; set; }
    public event Action<string>? Error;

    public Automation(Rules rules)
    {
        Rules = rules;
        callback = (_, _, _, _, _, _, _) => timer.Dispatcher.InvokeAsync(Schedule);
        timer.Tick += (_, _) => Schedule();
    }

    public void Start()
    {
        hook = SetWinEventHook(3, 3, 0, callback, 0, 0, 2); // EVENT_SYSTEM_FOREGROUND, skip own process
        timer.Start();
        timer.Dispatcher.InvokeAsync(Schedule);
    }

    private bool pending;
    public async void Schedule()
    {
        if (stopping || pending || (!Rules.Enabled && !wasEnabled)) return;
        pending = true;
        await serial.WaitAsync();
        pending = false;
        try
        {
            if (stopping) return;
            var rules = Rules;
            wasEnabled |= rules.Enabled;
            await Task.Run(() =>
            {
                GetWindowThreadProcessId(GetForegroundWindow(), out int id);
                if (id != Environment.ProcessId && id > 0)
                {
                    try
                    {
                        using var process = Process.GetProcessById(id);
                        lastApp = process.ProcessName + ".exe";
                    }
                    catch (ArgumentException) { lastApp = ""; }
                }
                router.Apply(rules, lastApp, Audio.Read(), Audio.Current, Audio.Set);
            });
            wasEnabled = rules.Enabled;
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
        try { await Task.Run(() => router.Apply(new Rules(), "", Audio.Read(), Audio.Current, Audio.Set)); }
        finally { serial.Release(); }
    }

    private delegate void WinEvent(nint hook, uint kind, nint window, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")] static extern nint SetWinEventHook(uint min, uint max, nint dll, WinEvent callback, uint pid, uint tid, uint flags);
    [DllImport("user32.dll")] static extern bool UnhookWinEvent(nint hook);
    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window, out int pid);
}
