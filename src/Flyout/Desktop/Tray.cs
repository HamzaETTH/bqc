using Forms = System.Windows.Forms;
using Drawing = System.Drawing;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace Bqc;

public partial class Flyout
{
    private Forms.NotifyIcon? tray;
    private Drawing.Icon? currentIcon;
    private string iconText = "";
    private DeviceWatcher? watcher;
    private BatteryPolicy batteryPolicy = new();
    private readonly DispatcherTimer batteryTimer = new() { Interval = TimeSpan.FromMinutes(1) };
    private bool checkingBattery;

    internal void AttachTray(Forms.NotifyIcon icon)
    {
        tray = icon;
        SetIcon(null);
        tray.ContextMenuStrip = new Forms.ContextMenuStrip();
        tray.ContextMenuStrip.Items.Add("Open BQC Plus", null, (_, _) => Reveal());
        tray.ContextMenuStrip.Items.Add("Settings", null, (_, _) => OpenSettings());
        tray.ContextMenuStrip.Items.Add("Resume automatic switching", null, (_, _) => automation.Resume());
        tray.ContextMenuStrip.Items.Add("About and licenses", null, (_, _) => ShowNotices());
        tray.ContextMenuStrip.Items.Add("Exit", null, async (_, _) => await Exit());
        tray.MouseClick += (_, e) =>
        {
            if (e.Button == Forms.MouseButtons.Left) ToggleWindow();
            else if (e.Button == Forms.MouseButtons.Middle) MiddleAction();
        };
        tray.Visible = true;
        if (!SetShortcut(options)) Notify("BQC shortcut unavailable", "Choose another shortcut in Settings.");
    }

    private void AboutClick(object sender, RoutedEventArgs e) => ShowNotices();

    private static void ShowNotices() => MessageBox.Show(
        "BQC Plus • An independent fork of pozitronik/bqc\n" +
        "© BQC contributors. Flyout changes © 2026 HamzaETTH.\n\n" +
        "You may modify and redistribute this program under the GNU GPL version 3. " +
        "It comes without warranty.\n\n" +
        "See LICENSE.txt and NOTICE.txt in the application folder for the license and credits.",
        "About BQC Plus", MessageBoxButton.OK, MessageBoxImage.Information);

    private void OpenSettings()
    {
        Page(SettingsTab);
        PopulateSettings(devices);
        Reveal();
    }

    private async void MiddleAction()
    {
        var action = options.Middle;
        if (action == "show") { ToggleWindow(); return; }
        if (action == "settings") { OpenSettings(); return; }
        if (action.StartsWith(AudioAction, StringComparison.Ordinal))
        {
            await ToggleReceiver(action[AudioAction.Length..], true);
            return;
        }
        if (string.IsNullOrEmpty(action) || busy) return;
        busy = true;
        try
        {
            var result = await Task.Run(() => Bluetooth.Execute("toggle", action));
            Notify("Bluetooth Quick Connect", result);
        }
        catch (Exception ex) { Notify("Bluetooth action failed", ex.Message); }
        finally { busy = false; Refresh(); CheckBattery(); }
    }

    private void Notify(string title, string message)
    {
        if (tray != null) tray.ShowBalloonTip(5000, title, message, Forms.ToolTipIcon.Info);
        else MessageBox.Show(message, title);
    }

    private void TestAlert(object sender, RoutedEventArgs e)
    {
        var threshold = AlertLevel.SelectedIndex > 0 ? Thresholds[AlertLevel.SelectedIndex] : 20;
        Notify("Low battery • Test", $"Example headphones have {threshold}% remaining.");
    }

    private void ConfigureBattery()
    {
        batteryTimer.Tick -= BatteryTick;
        batteryTimer.Stop();
        SetIcon(null);
        if (options.Threshold > 0 || options.BatteryIcon)
        {
            batteryTimer.Tick += BatteryTick;
            batteryTimer.Start();
            Dispatcher.InvokeAsync(CheckBattery);
        }
        ConfigureWatcher();
    }

    private void ConfigureWatcher()
    {
        StopWatching();
        if (!batteryTimer.IsEnabled && options.AutoReceive.Count == 0) return;
        try
        {
            watcher = DeviceInformation.CreateWatcher(BluetoothDevice.GetDeviceSelectorFromPairingState(true),
                new[] { "System.Devices.Aep.IsConnected" }, DeviceInformationKind.AssociationEndpoint);
            watcher.Added += WatchAdded;
            watcher.Updated += WatchUpdated;
            watcher.Removed += WatchUpdated;
            watcher.Start();
        }
        catch (Exception e)
        {
            StopWatching();
            if (options.AutoReceive.Count > 0) Notify("Automatic phone audio unavailable", e.Message);
        }
        if (options.AutoReceive.Count > 0) Dispatcher.InvokeAsync(CheckAutoPlayback);
    }

    private void StopWatching()
    {
        if (watcher == null) return;
        watcher.Added -= WatchAdded;
        watcher.Updated -= WatchUpdated;
        watcher.Removed -= WatchUpdated;
        if (watcher.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted)
            watcher.Stop();
        watcher = null;
    }

    private void WatchAdded(DeviceWatcher source, DeviceInformation info)
    {
        if (source.Status == DeviceWatcherStatus.EnumerationCompleted) Dispatcher.InvokeAsync(OnConnectionEvent);
    }

    private void WatchUpdated(DeviceWatcher source, DeviceInformationUpdate change)
    {
        if (change.Properties.Count == 0 || change.Properties.ContainsKey("System.Devices.Aep.IsConnected"))
            Dispatcher.InvokeAsync(OnConnectionEvent);
    }

    private void OnConnectionEvent()
    {
        CheckBattery();
        CheckAutoPlayback();
    }

    private void BatteryTick(object? sender, EventArgs e) => CheckBattery();

    private async void CheckBattery()
    {
        if (checkingBattery || !batteryTimer.IsEnabled || quitting || timer.IsEnabled) return;
        checkingBattery = true;
        try
        {
            var found = await Task.Run(Bluetooth.Read);
            if (!quitting) UpdateBattery(found);
        }
        catch (Exception ex) { Status.Text = ex.Message; }
        finally { checkingBattery = false; }
    }

    private void UpdateBattery(List<Device> found)
    {
        if (!batteryTimer.IsEnabled) return;
        var alerts = batteryPolicy.Check(found, options.Threshold);
        if (alerts.Count > 0)
            Notify("Low Bluetooth battery", string.Join(Environment.NewLine, alerts.Select(d => $"{d.Name} • {d.Battery}% remaining")));
        SetIcon(options.BatteryIcon ? BatteryPolicy.Indicator(found, options.Middle) : null);
    }

    private void SetIcon(Device? device)
    {
        if (tray == null) return;
        var label = device == null ? "BQC Plus • Bluetooth and audio controls" : $"BQC Plus • {device.Name} • {device.Battery}%";
        if (iconText == label) return;
        var old = currentIcon;
        currentIcon = MakeIcon(device?.Battery);
        tray.Icon = currentIcon;
        tray.Text = label[..Math.Min(label.Length, 63)];
        iconText = label;
        old?.Dispose();
    }

    internal static Drawing.Icon MakeIcon(int? level)
    {
        // Match the shell's small-icon metrics to avoid resampling the HICON mask.
        var size = Forms.SystemInformation.SmallIconSize;
        if (level == null)
        {
            using var stream = typeof(Flyout).Assembly.GetManifestResourceStream("Bqc.ico")!;
            using var icon = new Drawing.Icon(stream, size);
            return (Drawing.Icon)icon.Clone();
        }
        using var image = new Drawing.Bitmap(size.Width, size.Height, Drawing.Imaging.PixelFormat.Format32bppPArgb);
        using (var g = Drawing.Graphics.FromImage(image))
        {
            g.Clear(Drawing.Color.FromArgb(0, 0, 0, 0));
            g.ScaleTransform(size.Width / 32f, size.Height / 32f);
            g.PixelOffsetMode = Drawing.Drawing2D.PixelOffsetMode.Half;
            g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var blue = Drawing.Color.FromArgb(110, 196, 255);
            var percent = level.Value;
            using var brush = new Drawing.SolidBrush(percent <= 15 ? Drawing.Color.Orange : blue);
            using var font = new Drawing.Font("Segoe UI", percent == 100 ? 17 : 23, Drawing.FontStyle.Bold, Drawing.GraphicsUnit.Pixel);
            using var format = new Drawing.StringFormat { Alignment = Drawing.StringAlignment.Center, LineAlignment = Drawing.StringAlignment.Center };
            g.TextRenderingHint = Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            g.DrawString(percent.ToString(), font, brush, new Drawing.PointF(16, 15), format);
        }
        var handle = image.GetHicon();
        try { using var raw = Drawing.Icon.FromHandle(handle); return (Drawing.Icon)raw.Clone(); }
        finally { DestroyIcon(handle); }
    }

    [DllImport("user32.dll")] static extern bool DestroyIcon(nint icon);
}
