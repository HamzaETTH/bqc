using System.Windows.Input;
using Microsoft.Win32;

namespace Bqc;

internal record AppOptions
{
    public int Threshold { get; init; }
    public bool BatteryIcon { get; init; }
    public string Middle { get; init; } = "";
    public string Theme { get; init; } = "System";
    public int Modifiers { get; init; } = 3;
    public int KeyCode { get; init; } = 66;
    public List<string> Order { get; init; } = [];
    public List<string> AutoReceive { get; init; } = [];
}

public partial class Flyout
{
    private AppOptions options;
    private int hotkeyId;
    private int draftModifiers, draftKey;
    private bool capturing;
    private static readonly int[] Durations = [0, 5, 15, 30, 60, 120];
    private static readonly int[] Thresholds = [0, 5, 10, 15, 20, 25, 30, 40, 50];

    private void ApplyTheme()
    {
        var light = options.Theme == "Light" || options.Theme == "System" &&
            Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", 0) is 1;
        Resources["Panel"] = light ? Brushes.WhiteSmoke : new SolidColorBrush(Color.FromRgb(34, 34, 36));
        Resources["Text"] = light ? Brushes.Black : Brushes.WhiteSmoke;
        Resources["Sub"] = light ? Brushes.DimGray : new SolidColorBrush(Color.FromRgb(189, 189, 195));
        Resources["Line"] = new SolidColorBrush(light ? Color.FromArgb(22, 0, 0, 0) : Color.FromArgb(24, 255, 255, 255));
        var accent = SystemParameters.WindowGlassColor;
        var brightness = (accent.R * 3 + accent.G * 6 + accent.B) / 10;
        Resources["Accent"] = new SolidColorBrush(light && brightness > 145 ? Color.FromRgb(0, 91, 166)
            : !light && brightness < 155 ? Color.FromRgb(124, 201, 255) : Color.FromRgb(accent.R, accent.G, accent.B));
        UpdatePin();
    }

    private void ResumeClick(object sender, RoutedEventArgs e) => automation.Resume();
    private void ProfileUp(object sender, RoutedEventArgs e) => Move(Profiles, -1);
    private void ProfileDown(object sender, RoutedEventArgs e) => Move(Profiles, 1);

    private void LoadSettings()
    {
        PopulateSettings(devices);
        RefreshMiddle();
    }

    private async void RefreshMiddle()
    {
        try
        {
            var found = await ReadRows();
            if (SettingsPanel.IsVisible) PopulateMiddle(found, (MiddleClick.SelectedItem as Target)?.Id ?? options.Middle);
        }
        catch (Exception e) { Status.Text = e.Message; }
    }

    private void PopulateMiddle(List<Device> found, string selected)
    {
        List<Target> choices = [new("", "Do nothing"), new("show", "Open or hide the flyout"), new("settings", "Open settings")];
        choices.AddRange(found.Where(d => d.Receiver != ReceiverState.Unavailable)
            .Select(d => new Target(AudioAction + d.Address, "Toggle phone audio • " + d.Name)));
        choices.AddRange(found.Select(d => new Target(d.Address, "Toggle " + d.Name)));
        if (!choices.Any(t => t.Id == selected)) choices.Add(new(selected, selected.StartsWith(AudioAction)
            ? "Toggle phone audio (offline)" : "Toggle " + selected + " (offline)"));
        MiddleClick.ItemsSource = choices;
        MiddleClick.SelectedItem = choices.First(t => t.Id == selected);
    }

    private void PopulateSettings(List<Device> found)
    {
        var rules = automation.Rules;
        HoldTime.ItemsSource = Durations.Select(n => n == 0 ? "Off" : $"{n} minutes").ToArray();
        HoldTime.SelectedIndex = Math.Max(0, Array.IndexOf(Durations, rules.OverrideMinutes));
        Memory.IsChecked = rules.RememberVolume;
        AlertLevel.ItemsSource = Thresholds.Select(n => n == 0 ? "Low battery alerts off" : $"Alert at {n}% or lower").ToArray();
        AlertLevel.SelectedIndex = Math.Max(0, Array.IndexOf(Thresholds, options.Threshold));
        ShowBattery.IsChecked = options.BatteryIcon;
        ThemeChoice.ItemsSource = new[] { "System", "Light", "Dark" };
        ThemeChoice.SelectedItem = options.Theme;
        RunAtLogin.IsChecked = File.Exists(StartupLink);
        Shortcut.IsEnabled = RunAtLogin.IsEnabled = MiddleClick.IsEnabled = tray != null;
        draftKey = options.KeyCode;
        draftModifiers = options.Modifiers;
        capturing = false;
        ShowShortcut();
        PopulateMiddle(found, options.Middle);
    }

    private void ShowShortcut()
    {
        Shortcut.Content = draftKey == 0 ? "Disabled" :
            ((draftModifiers & 2) != 0 ? "Ctrl+" : "") + ((draftModifiers & 1) != 0 ? "Alt+" : "") +
            ((draftModifiers & 4) != 0 ? "Shift+" : "") + ((draftModifiers & 8) != 0 ? "Win+" : "") +
            KeyInterop.KeyFromVirtualKey(draftKey);
    }

    private void CaptureShortcut(object sender, RoutedEventArgs e)
    {
        capturing = true;
        Shortcut.Focus();
        Shortcut.Content = "Press shortcut…";
    }

    private void ShortcutKey(object sender, KeyEventArgs e)
    {
        if (!capturing) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return;
        e.Handled = true;
        if (key == Key.Back) draftModifiers = draftKey = 0;
        else if (key != Key.Escape)
        {
            if ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Windows)) == 0)
            {
                Status.Text = "Include Ctrl, Alt or Win in the shortcut.";
                return;
            }
            draftModifiers = (int)Keyboard.Modifiers;
            draftKey = KeyInterop.VirtualKeyFromKey(key);
        }
        capturing = false;
        ShowShortcut();
        Status.Text = "";
    }

    private bool SetShortcut(AppOptions desired)
    {
        if (tray == null || (hotkeyId != 0 && desired.KeyCode == options.KeyCode && desired.Modifiers == options.Modifiers)) return true;
        var handle = new WindowInteropHelper(this).Handle;
        var next = hotkeyId == 1 ? 2 : 1;
        if (desired.KeyCode != 0 && !RegisterHotKey(handle, next, desired.Modifiers | 0x4000, desired.KeyCode)) return false;
        if (hotkeyId != 0) UnregisterHotKey(handle, hotkeyId);
        hotkeyId = desired.KeyCode == 0 ? 0 : next;
        return true;
    }

    private static string StartupLink => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "BQC Custom.lnk");

    private static void SetStartup(bool enabled)
    {
        if (enabled == File.Exists(StartupLink)) return;
        var executable = Environment.ProcessPath!;
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true)!)!;
        dynamic link = shell.CreateShortcut(StartupLink);
        if (!enabled)
        {
            if (!string.Equals((string)link.TargetPath, executable, StringComparison.OrdinalIgnoreCase))
                throw new IOException("The existing shortcut belongs to another installation.");
            var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "BQC");
            Directory.CreateDirectory(folder);
            File.Move(StartupLink, Path.Combine(folder, "Startup.disabled.lnk"), true);
            return;
        }
        link.TargetPath = executable;
        link.WorkingDirectory = AppContext.BaseDirectory;
        link.Arguments = "--tray";
        link.Save();
    }

    private void SaveSettings(object sender, RoutedEventArgs e)
    {
        var prior = options;
        var login = File.Exists(StartupLink);
        try
        {
            var next = options with
            {
                Threshold = Thresholds[AlertLevel.SelectedIndex],
                BatteryIcon = ShowBattery.IsChecked == true,
                Theme = (string)ThemeChoice.SelectedItem,
                Middle = ((Target)MiddleClick.SelectedItem).Id,
                Modifiers = draftModifiers, KeyCode = draftKey
            };
            var rules = automation.Rules with
            {
                OverrideMinutes = Durations[HoldTime.SelectedIndex],
                RememberVolume = Memory.IsChecked == true
            };
            var shortcutChanged = next.KeyCode != prior.KeyCode || next.Modifiers != prior.Modifiers;
            var available = SetShortcut(next);
            if (!available && shortcutChanged) { Status.Text = "Shortcut in use. Choose another combination."; return; }
            options = next;
            if (tray != null) SetStartup(RunAtLogin.IsChecked == true);
            if (!Persist(rules)) throw new IOException("Settings were not saved.");
            ApplyTheme();
            Page(SettingsTab);
            automation.Configure(rules);
            if (prior.Threshold != next.Threshold) batteryPolicy = new();
            ConfigureBattery();
            Status.Text = available ? "Settings saved" : "Settings saved. Shortcut in use by another app.";
        }
        catch (Exception ex)
        {
            SetShortcut(prior);
            options = prior;
            try { if (tray != null) SetStartup(login); }
            catch (Exception rollback) { Status.Text = rollback.Message; return; }
            Status.Text = ex.Message;
        }
    }

    [DllImport("user32.dll")] static extern bool RegisterHotKey(nint handle, int id, int modifiers, int key);
    [DllImport("user32.dll")] static extern bool UnregisterHotKey(nint handle, int id);
}
