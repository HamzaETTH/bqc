using System.Windows.Input;
using System.Windows.Media.Imaging;
using Windows.Devices.Radios;
using Microsoft.Win32;

namespace Bqc;

public partial class Flyout : Window
{
    readonly Automation automation;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(2) };
    bool scanning, busy, quitting, menuOpen;
    Radio? radio;
    double deviceHeight;
    List<Device> devices = [];
    readonly Target automatic = new("", "Use priority");
    string? automationError;

    internal Flyout(Preferences prefs)
    {
        InitializeComponent();
        automation = new(prefs.Rules);
        automation.Error += message => Status.Text = automationError = message;
        var light = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "AppsUseLightTheme", 0) is 1;
        if (light)
        {
            Resources["Panel"] = Brushes.WhiteSmoke;
            Resources["Text"] = Brushes.Black;
            Resources["Sub"] = Brushes.DimGray;
            Resources["Line"] = new SolidColorBrush(Color.FromArgb(22, 0, 0, 0));
        }
        var accent = SystemParameters.WindowGlassColor;
        var brightness = (accent.R * 3 + accent.G * 6 + accent.B) / 10;
        Resources["Accent"] = new SolidColorBrush(light && brightness > 145 ? Color.FromRgb(0, 91, 166)
            : !light && brightness < 155 ? Color.FromRgb(124, 201, 255) : Color.FromRgb(accent.R, accent.G, accent.B));
        Width = prefs.Width;
        Height = deviceHeight = prefs.Height;
        var area = SystemParameters.WorkArea;
        Left = prefs.Left ?? area.Right - Width - 12;
        Top = prefs.Top ?? area.Bottom - Height - 12;
        if (!System.Windows.Forms.Screen.AllScreens.Any(s =>
            s.WorkingArea.IntersectsWith(new System.Drawing.Rectangle((int)Left, (int)Top, 100, 30))))
        {
            Left = area.Right - Width - 12;
            Top = area.Bottom - Height - 12;
        }
        Topmost = prefs.Pinned;
        UpdatePin();
        Enabled.IsChecked = prefs.Rules.Enabled;
        foreach (var item in prefs.Rules.Outputs) OutputList.Items.Add(item);
        foreach (var item in prefs.Rules.Inputs) InputList.Items.Add(item);
        foreach (var item in prefs.Rules.Profiles) Profiles.Items.Add(item);
        Page(DevicesTab);
        timer.Tick += (_, _) => Refresh();
        Deactivated += (_, _) =>
        {
            if (!Topmost && !busy && !menuOpen && Devices.Visibility == Visibility.Visible) HidePanel();
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) HidePanel(); };
        Closing += (_, e) => { if (!quitting) { e.Cancel = true; HidePanel(); } };
    }

    internal void Start() => automation.Start();

    internal nint Messages(nint hwnd, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == 0x0312 && w == 1) ToggleWindow();
        return 0;
    }

    internal void ToggleWindow()
    {
        if (IsVisible) HidePanel();
        else Reveal();
    }

    internal void Reveal()
    {
        Show();
        Activate();
        timer.Start();
        Refresh();
    }

    private bool Persist(Rules? replacement = null)
    {
        try
        {
            var height = Devices.Visibility == Visibility.Visible ? Height : deviceHeight;
            new Preferences(replacement ?? automation.Rules, Width, height, Left, Top + Height - height, Topmost).Save();
            return true;
        }
        catch (Exception e) { MessageBox.Show(e.Message, "Could not save BQC settings"); return false; }
    }

    void HidePanel()
    {
        if (!IsVisible) return;
        timer.Stop();
        Persist();
        Hide();
    }

    internal async Task Exit()
    {
        if (quitting) return;
        quitting = true;
        timer.Stop();
        Persist();
        try { await automation.Stop(); }
        catch (Exception e) { MessageBox.Show(e.Message, "Could not restore audio defaults"); }
        Application.Current.Shutdown();
    }

    void UpdatePin()
    {
        Pin.Content = Topmost ? "\uE77A" : "\uE718";
        Pin.Foreground = (Brush)Resources[Topmost ? "Accent" : "Text"];
    }
    void PinClick(object sender, RoutedEventArgs e) { Topmost = !Topmost; UpdatePin(); Persist(); }
    void Dismiss(object sender, RoutedEventArgs e) => HidePanel();
    void Drag(object sender, MouseButtonEventArgs e) { if (e.LeftButton == MouseButtonState.Pressed) DragMove(); }

    void Navigate(object sender, RoutedEventArgs e)
    {
        Page((Button)sender);
        if (sender != DevicesTab) LoadAudio();
    }

    void Page(Button tab)
    {
        var settings = tab != DevicesTab;
        if (settings && Devices.Visibility == Visibility.Visible)
        {
            deviceHeight = Height;
            var bottom = Top + Height;
            Height = Math.Max(Height, Math.Min(575, SystemParameters.WorkArea.Height));
            Top = Math.Max(SystemParameters.VirtualScreenTop, bottom - Height);
        }
        else if (!settings && Devices.Visibility != Visibility.Visible)
        {
            Top += Height - deviceHeight;
            Height = deviceHeight;
        }
        foreach (var button in new[] { DevicesTab, PriorityTab, AppsTab })
        {
            button.Foreground = (Brush)Resources[button == tab ? "Accent" : "Text"];
            button.Background = button == tab ? (Brush)Resources["Line"] : Brushes.Transparent;
        }
        Devices.Visibility = settings ? Visibility.Collapsed : Visibility.Visible;
        Options.Visibility = settings ? Visibility.Visible : Visibility.Collapsed;
        Priority.Visibility = tab == PriorityTab ? Visibility.Visible : Visibility.Collapsed;
        Apps.Visibility = tab == AppsTab ? Visibility.Visible : Visibility.Collapsed;
        Status.Text = automationError ?? "";
    }

    void Reload(object sender, RoutedEventArgs e)
    {
        if (Devices.Visibility == Visibility.Visible) Refresh();
        else LoadAudio();
    }

    async void Refresh()
    {
        if (busy || scanning || !IsVisible || Devices.Visibility != Visibility.Visible) return;
        scanning = true;
        try
        {
            var found = await Task.Run(Bluetooth.Read);
            if (!devices.SequenceEqual(found)) Rows.ItemsSource = devices = found;
            if (found.Count == 0) Status.Text = "No paired Classic Bluetooth devices found.";
            else if (Status.Text.StartsWith("No paired")) Status.Text = "";
            radio = (await Radio.GetRadiosAsync()).FirstOrDefault(r => r.Kind == RadioKind.Bluetooth);
            RadioButton.IsEnabled = radio != null;
            RadioButton.Content = "Bluetooth   " + (radio?.State.ToString() ?? "unavailable");
            RadioButton.Foreground = (Brush)Resources[radio?.State == RadioState.On ? "Accent" : "Sub"];
        }
        catch (Exception e) { Status.Text = e.Message; }
        finally { scanning = false; }
    }

    async void SwitchRadio(object sender, RoutedEventArgs e)
    {
        if (radio == null || busy) return;
        try
        {
            if (await Radio.RequestAccessAsync() != RadioAccessStatus.Allowed ||
                await radio.SetStateAsync(radio.State == RadioState.On ? RadioState.Off : RadioState.On) != RadioAccessStatus.Allowed)
                Status.Text = "Windows denied radio control.";
            Refresh();
        }
        catch (Exception error) { Status.Text = error.Message; }
    }

    void WindowsSettings(object sender, RoutedEventArgs e)
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:bluetooth") { UseShellExecute = true }); }
        catch (Exception error) { Status.Text = error.Message; }
    }

    void More(object sender, RoutedEventArgs e)
    {
        var button = (Button)sender;
        var device = (Device)button.DataContext;
        var menu = new ContextMenu { PlacementTarget = button };
        var block = new MenuItem { Header = device.Blocked ? "Unblock device" : "Block automatic connections…",
            IsEnabled = device.CanBlock };
        block.Click += (_, _) => Operate(device, true);
        menu.Items.Add(block);
        menu.Items.Add(new MenuItem { Header = device.Address, IsEnabled = false });
        menuOpen = true;
        menu.Closed += (_, _) => menuOpen = false;
        menu.IsOpen = true;
    }

    void Toggle(object sender, RoutedEventArgs e)
    {
        var device = (Device)((Button)sender).DataContext;
        Operate(device, device.Blocked);
    }

    async void Operate(Device device, bool block)
    {
        if (busy) return;
        busy = true;
        Rows.IsEnabled = false;
        try
        {
            if (block)
            {
                var command = device.Blocked ? "unblock" : "block";
                if (!device.Blocked && MessageBox.Show(this,
                    $"Disable {device.Name} in Windows? This disconnects it and prevents all connections, even after restart, until you unblock it.",
                    "Block automatic connections", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
                    != MessageBoxResult.Yes) return;
                var start = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "bqcctl.exe"))
                    { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
                start.ArgumentList.Add(command);
                start.ArgumentList.Add(device.Address);
                using var helper = Process.Start(start)!;
                await helper.WaitForExitAsync();
                Status.Text = helper.ExitCode == 0 ? device.Name + (device.Blocked ? " unblocked" : " blocked")
                    : "Device change failed. Check Device Manager.";
            }
            else
            {
                Status.Text = device.Action + " • " + device.Name + "…";
                Status.Text = await Task.Run(() => Bluetooth.Execute(device.Connected ? "disconnect" : "connect", device.Address));
            }
        }
        catch (Exception e) { Status.Text = e.Message; }
        finally { busy = false; Rows.IsEnabled = true; Refresh(); }
    }

    async void LoadAudio()
    {
        try
        {
            var endpoints = await Task.Run(() => Audio.Read());
            Fill(Outputs, AppOutput, endpoints.Where(d => !d.Input));
            Fill(Inputs, AppInput, endpoints.Where(d => d.Input));
            var text = ProcessName.Text;
            ProcessName.ItemsSource = Process.GetProcesses().Select(p =>
            {
                using (p) { try { return p.MainWindowHandle != 0 ? p.ProcessName + ".exe" : ""; } catch { return ""; } }
            }).Where(s => s != "").Distinct().Order().ToArray();
            ProcessName.Text = text;
        }
        catch (Exception e) { Status.Text = e.Message; }
    }

    void Fill(ComboBox priority, ComboBox apps, IEnumerable<Endpoint> endpoints)
    {
        var selected = (apps.SelectedItem as Target)?.Id;
        var choices = endpoints.OrderByDescending(d => d.Active).ThenBy(d => d.Name).ToArray();
        priority.ItemsSource = choices;
        priority.SelectedIndex = 0;
        apps.ItemsSource = choices.Select(d => new Target(d.Id, d.ToString())).Prepend(automatic).ToList();
        apps.SelectedItem = apps.Items.Cast<Target>().FirstOrDefault(t => t.Id == selected) ?? automatic;
    }

    void AddOutput(object sender, RoutedEventArgs e) => Add(Outputs, OutputList);
    void AddInput(object sender, RoutedEventArgs e) => Add(Inputs, InputList);
    void Add(ComboBox choices, ListBox list)
    {
        if (choices.SelectedItem is Endpoint endpoint && !list.Items.Cast<Target>().Any(t => t.Id == endpoint.Id))
            list.SelectedIndex = list.Items.Add(new Target(endpoint.Id, endpoint.Name));
    }
    ListBox ListFor(object sender) => ((StackPanel)((Button)sender).Parent).Tag as string == "input" ? InputList : OutputList;
    void MoveUp(object sender, RoutedEventArgs e) => Move(ListFor(sender), -1);
    void MoveDown(object sender, RoutedEventArgs e) => Move(ListFor(sender), 1);
    void Move(ListBox list, int offset)
    {
        var next = list.SelectedIndex + offset;
        if (list.SelectedItem is not Target target || next < 0 || next >= list.Items.Count) return;
        list.Items.Remove(target);
        list.Items.Insert(next, target);
        list.SelectedIndex = next;
        list.ScrollIntoView(target);
    }
    void Remove(object sender, RoutedEventArgs e)
    {
        var list = ListFor(sender);
        if (list.SelectedIndex >= 0) list.Items.RemoveAt(list.SelectedIndex);
    }

    void EditProfile(object sender, SelectionChangedEventArgs e)
    {
        if (Profiles.SelectedItem is not Profile p) return;
        ProcessName.Text = p.App;
        AppOutput.SelectedItem = AppOutput.Items.Cast<Target>().FirstOrDefault(t => t.Id == p.Output?.Id) ?? automatic;
        AppInput.SelectedItem = AppInput.Items.Cast<Target>().FirstOrDefault(t => t.Id == p.Input?.Id) ?? automatic;
    }
    void AddProfile(object sender, RoutedEventArgs e)
    {
        var name = ProcessName.Text.Trim();
        if (name.Length == 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        { Status.Text = "Enter the app’s executable name."; return; }
        if (!name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name += ".exe";
        Target? Pick(ComboBox box) => box.SelectedItem is Target t && t != automatic ? t : null;
        var profile = new Profile(name, Pick(AppOutput), Pick(AppInput));
        if (profile.Output == null && profile.Input == null)
        { Status.Text = "Choose a playback or recording device."; return; }
        var old = Profiles.Items.Cast<Profile>().FirstOrDefault(p => p.App.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (old != null) Profiles.Items.Remove(old);
        Profiles.SelectedIndex = Profiles.Items.Add(profile);
        Status.Text = "Save rules to apply changes.";
    }
    void RemoveProfile(object sender, RoutedEventArgs e)
    {
        if (Profiles.SelectedIndex >= 0) Profiles.Items.RemoveAt(Profiles.SelectedIndex);
    }

    void Save(object sender, RoutedEventArgs e)
    {
        var rules = new Rules
        {
            Enabled = Enabled.IsChecked == true,
            Outputs = OutputList.Items.Cast<Target>().ToList(),
            Inputs = InputList.Items.Cast<Target>().ToList(),
            Profiles = Profiles.Items.Cast<Profile>().ToList()
        };
        if (!Persist(rules)) return;
        automation.Rules = rules;
        automationError = null;
        Status.Text = automation.Rules.Enabled ? "Automatic switching on" : "Saved • Automatic switching off";
        automation.Schedule();
    }

    internal void RenderPreview(string directory)
    {
        Rows.ItemsSource = Task.Run(Bluetooth.Read).GetAwaiter().GetResult();
        var radios = Task.Run(async () => await Radio.GetRadiosAsync()).GetAwaiter().GetResult();
        RadioButton.Content = "Bluetooth   " + (radios.FirstOrDefault(r => r.Kind == RadioKind.Bluetooth)?.State.ToString() ?? "unavailable");
        var endpoints = Audio.Read();
        Fill(Outputs, AppOutput, endpoints.Where(d => !d.Input));
        Fill(Inputs, AppInput, endpoints.Where(d => d.Input));
        foreach (var tab in new[] { DevicesTab, PriorityTab, AppsTab })
        {
            Page(tab);
            var root = (FrameworkElement)Content;
            root.Measure(new Size(Width, Height));
            root.Arrange(new Rect(0, 0, Width, Height));
            root.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)Width, (int)Height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(root);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(directory, tab.Name + ".png"));
            encoder.Save(file);
        }
    }
}
