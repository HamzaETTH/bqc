global using System;
global using System.Collections.Generic;
global using System.Diagnostics;
global using System.IO;
global using System.Linq;
global using System.Runtime.InteropServices;
global using System.Threading;
global using System.Threading.Tasks;
global using System.Windows;
global using System.Windows.Controls;
global using System.Windows.Interop;
global using System.Windows.Media;
global using System.Windows.Threading;
using System.Text.Json;
using Forms = System.Windows.Forms;

namespace Bqc;

internal record Preferences(Rules Rules, double Width = 354, double Height = 258,
    double? Left = null, double? Top = null, bool Pinned = false, bool? AutoHeight = null)
{
    public AppOptions Options { get; init; } = new();
    static readonly string FileName = Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "BQC", "flyout.json");

    public static Preferences Load() => File.Exists(FileName)
        ? JsonSerializer.Deserialize<Preferences>(File.ReadAllText(FileName)) ?? throw new InvalidDataException()
        : new(new Rules());

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FileName)!);
        File.WriteAllText(FileName + ".tmp", JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(FileName + ".tmp", FileName, true);
    }
}

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        // The small flyout doesn't need a hardware render target resident in the tray.
        RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        try
        {
            if (args is ["--preview" or "--sample", var directory])
            {
                if (args[0] == "--sample") Flyout.RenderSample(directory);
                else new Flyout(new(new Rules())).RenderPreview(directory);
                return 0;
            }

            using var mutex = new Mutex(true, @"Local\Bqc.Flyout", out bool first);
            using var signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Bqc.Flyout.Toggle");
            if (!first) { if (args.Length == 0) signal.Set(); return 0; }

            if (!WindowsSupport.IsInstalled)
            {
                if (args.Length != 0) throw new InvalidOperationException("Run Bqc.Flyout.exe once to finish setup.");
                if (!WindowsSupport.Install()) return 0;
            }

            var window = new Flyout(Preferences.Load());
            var handle = new WindowInteropHelper(window).EnsureHandle();
            using var host = args is ["--host", var pid] ? Process.GetProcessById(int.Parse(pid)) : null;
            using var tray = new Forms.NotifyIcon();
            if (host == null)
            {
                HwndSource.FromHwnd(handle)!.AddHook(window.Messages);
                window.AttachTray(tray);
            }
            else
            {
                host.Exited += (_, _) => app.Dispatcher.InvokeAsync(async () => await window.Exit());
                host.EnableRaisingEvents = true;
            }

            var wait = ThreadPool.RegisterWaitForSingleObject(signal,
                (_, _) => app.Dispatcher.InvokeAsync(window.ToggleWindow), null, Timeout.Infinite, false);
            if (args is ["--smoke-test"])
            {
                var check = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
                check.Tick += async (_, _) => { check.Stop(); await window.Exit(); };
                check.Start();
            }
            else window.Start();
            if (args.Length == 0) app.Dispatcher.InvokeAsync(window.Reveal);
            app.Run();
            wait.Unregister(null);
            return 0;
        }
        catch (Exception e)
        {
            if (args is ["--preview" or "--sample", var dir]) File.WriteAllText(Path.Combine(dir, "error.txt"), e.ToString());
            else MessageBox.Show(e.Message, "BQC could not start");
            return 1;
        }
    }

}
