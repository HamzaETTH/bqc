using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Media.Animation;
using Windows.Devices.Radios;

namespace Bqc;

public partial class Flyout : Window
{
    readonly Automation automation;
    readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(2) };
    AnimationClock? refreshClock;
    bool scanning, refreshRequested, busy, quitting, menuOpen;
    Radio? radio;
    bool readingRadio;
    double deviceHeight, deviceWidth;
    bool autoHeight;
    List<Device> devices = [];
    readonly Target automatic = new("", "Use priority");
    string? automationError;

    internal Flyout(Preferences prefs)
    {
        InitializeComponent();
        options = prefs.Options;
        foreach (var list in new ItemsControl[] { Rows, OutputList, InputList, Profiles }) EnableReorder(list);
        TriggerMode.ItemsSource = new[] { "Foreground  ·  while focused", "Running  ·  including in the background" };
        TriggerMode.SelectedIndex = 0;
        automation = new(prefs.Rules);
        automation.Error += message => Status.Text = automationError = message;
        automation.PauseChanged += text =>
        {
            if (PauseLabel.Text == text) return;
            PauseLabel.Text = text;
            PausePanel.Visibility = text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            FitContent();
        };
        ApplyTheme();
        var legacyDefault = prefs.AutoHeight == null && prefs.Width == 386 && prefs.Height == 395;
        autoHeight = prefs.AutoHeight ?? (legacyDefault || prefs.Top == null);
        Width = deviceWidth = legacyDefault ? 354 : prefs.Width;
        Height = deviceHeight = legacyDefault ? 258 : prefs.Height;
        var area = SystemParameters.WorkArea;
        Left = (prefs.Left + prefs.Width ?? area.Right - 12) - Width;
        Top = (prefs.Top + prefs.Height ?? area.Bottom - 12) - Height;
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
        foreach (var element in new FrameworkElement[] { Rows, Status, OutputList, InputList, Profiles })
        {
            element.SizeChanged += (_, _) => FitContent();
            // Collapsing an empty list does not raise SizeChanged. Wait for its
            // associated buttons to collapse before measuring the page again.
            element.IsVisibleChanged += (_, _) =>
            {
                if (IsVisible) Dispatcher.InvokeAsync(FitContent, DispatcherPriority.Loaded);
            };
        }
        timer.Tick += (_, _) =>
        {
            // The adapter itself can be added or removed without a StateChanged event.
            RefreshRadio();
            Refresh();
        };
        Deactivated += (_, _) =>
        {
            if (!Topmost && !busy && !menuOpen && Devices.Visibility == Visibility.Visible) HidePanel();
        };
        PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) HidePanel(); };
        Closing += (_, e) => { if (!quitting) { e.Cancel = true; HidePanel(); } };
    }

    internal void Start()
    {
        automation.Configure(automation.Rules);
        ConfigureBattery();
    }

    internal nint Messages(nint hwnd, int msg, nint w, nint l, ref bool handled)
    {
        if (msg == 0x0312 && w == hotkeyId && hotkeyId != 0) ToggleWindow();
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
        RefreshRadio();
        timer.IsEnabled = Devices.Visibility == Visibility.Visible;
        if (timer.IsEnabled) Refresh(true);
        else if (SettingsPanel.IsVisible) RefreshMiddle();
        else LoadAudio();
    }

    private bool Persist(Rules? replacement = null)
    {
        try
        {
            RememberDeviceSize();
            new Preferences(replacement ?? automation.Rules, deviceWidth, deviceHeight,
                Left + Width - deviceWidth, Top + Height - deviceHeight, Topmost, autoHeight)
                { Options = options }.Save();
            return true;
        }
        catch (Exception e) { MessageBox.Show(e.Message, "Could not save BQC settings"); return false; }
    }

    void HidePanel()
    {
        if (!IsVisible) return;
        timer.Stop();
        StopRefreshAnimation();
        StopRadioWatch();
        Persist();
        Hide();
    }

    internal async Task Exit()
    {
        if (quitting) return;
        quitting = true;
        timer.Stop();
        StopRefreshAnimation();
        StopRadioWatch();
        batteryTimer.Stop();
        StopWatching();
        CloseReceivers();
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
        timer.IsEnabled = sender == DevicesTab && IsVisible;
        if (sender == SettingsTab) LoadSettings();
        else if (sender != DevicesTab) LoadAudio();
        else Refresh(true);
    }

    void Page(Button tab)
    {
        var settings = tab != DevicesTab;
        RememberDeviceSize();
        var right = Left + Width;
        Width = settings ? Math.Max(386, deviceWidth) : deviceWidth;
        Left = Math.Max(SystemParameters.VirtualScreenLeft, right - Width);
        foreach (var button in new[] { DevicesTab, PriorityTab, AppsTab, SettingsTab })
        {
            button.Foreground = (Brush)Resources[button == tab ? "Accent" : "Text"];
            button.Background = button == tab ? (Brush)Resources["Line"] : Brushes.Transparent;
        }
        Devices.Visibility = settings ? Visibility.Collapsed : Visibility.Visible;
        Options.Visibility = tab == AppsTab || tab == PriorityTab ? Visibility.Visible : Visibility.Collapsed;
        ApplyOptions.Visibility = SettingsPanel.Visibility = tab == SettingsTab ? Visibility.Visible : Visibility.Collapsed;
        Priority.Visibility = tab == PriorityTab ? Visibility.Visible : Visibility.Collapsed;
        Apps.Visibility = tab == AppsTab ? Visibility.Visible : Visibility.Collapsed;
        Status.Text = automationError ?? "";
        FitContent();
    }

    void RememberDeviceSize()
    {
        if (Devices.Visibility != Visibility.Visible) return;
        if (Math.Abs(Height - deviceHeight) > 1) autoHeight = false;
        deviceHeight = Height;
        deviceWidth = Width;
    }

    // Keep the bottom tabs anchored while fitting the visible controls. Long lists scroll.
    void FitContent()
    {
        var devicePage = Devices.Visibility == Visibility.Visible;
        var height = deviceHeight;
        if (!devicePage || (autoHeight && Rows.ItemsSource != null))
        {
            var root = (FrameworkElement)Content;
            root.Measure(new Size(Width, double.PositiveInfinity));
            height = Math.Clamp(Math.Ceiling(root.DesiredSize.Height), MinHeight,
                Math.Max(MinHeight, Math.Min(650, SystemParameters.WorkArea.Height - 24)));
        }
        if (devicePage) deviceHeight = height;
        if (Height == height) return;
        Top = Math.Max(SystemParameters.VirtualScreenTop, Top + Height - height);
        Height = height;
    }

    void Reload(object sender, RoutedEventArgs e)
    {
        RefreshRadio();
        if (Devices.Visibility == Visibility.Visible) Refresh(true);
        else if (SettingsPanel.Visibility == Visibility.Visible) RefreshMiddle();
        else LoadAudio();
    }

    void StopRefreshAnimation()
    {
        if (refreshClock == null) return;
        // Detaching a repeating animation alone can leave WPF ticking until GC.
        refreshClock.Controller!.Remove();
        RefreshRotation.ApplyAnimationClock(RotateTransform.AngleProperty, null);
        refreshClock = null;
    }

    async void Refresh(bool immediate = false)
    {
        if (quitting || !IsVisible || Devices.Visibility != Visibility.Visible) return;
        if (busy || scanning)
        {
            refreshRequested |= immediate;
            return;
        }
        immediate |= refreshRequested;
        refreshRequested = false;
        scanning = true;
        try
        {
            if (immediate)
            {
                var rotation = new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(800))
                    { RepeatBehavior = RepeatBehavior.Forever };
                refreshClock = rotation.CreateClock();
                RefreshRotation.ApplyAnimationClock(RotateTransform.AngleProperty, refreshClock);
            }
            var found = await ReadRows();
            if (refreshRequested || !IsVisible || !Devices.IsVisible) return;
            UpdateBattery(found);
            found = DeviceOrder.Sort(found, options.Order);
            if (dragging) return;
            if (Rows.ItemsSource == null || !devices.SequenceEqual(found))
            {
                RememberDeviceSize();
                Rows.ItemsSource = devices = found;
                if (Devices.Visibility == Visibility.Visible)
                    await Dispatcher.InvokeAsync(FitContent, DispatcherPriority.Loaded);
            }
            if (found.Count == 0) Status.Text = "No paired Classic Bluetooth devices found.";
            else if (Status.Text.StartsWith("No paired")) Status.Text = "";
        }
        catch (Exception e) { Status.Text = e.Message; }
        finally
        {
            StopRefreshAnimation();
            scanning = false;
            if (refreshRequested) Refresh(true);
        }
    }

    // The header stays live on every page. Only Devices runs the list timer.
    async void RefreshRadio()
    {
        if (readingRadio || quitting || !IsVisible) return;
        readingRadio = true;
        try
        {
            var found = (await Radio.GetRadiosAsync()).FirstOrDefault(r => r.Kind == RadioKind.Bluetooth);
            if (quitting || !IsVisible) return;
            if (found != radio)
            {
                StopRadioWatch();
                radio = found;
                if (radio != null) radio.StateChanged += RadioChanged;
            }
            DisplayRadio(radio?.State);
        }
        catch (Exception e)
        {
            if (quitting || !IsVisible) return;
            StopRadioWatch();
            DisplayRadio(null);
            Status.Text = e.Message;
        }
        finally { readingRadio = false; }
    }

    void StopRadioWatch()
    {
        if (radio != null) radio.StateChanged -= RadioChanged;
        radio = null;
    }

    void RadioChanged(Radio sender, object args) => Dispatcher.InvokeAsync(() =>
    {
        if (sender == radio && IsVisible && !quitting) DisplayRadio(sender.State);
    });

    void RadioSlotChanged(object sender, SizeChangedEventArgs e) => FitRadioLabel();

    void FitRadioLabel() => RadioLabel.Visibility =
        RadioSlot.ActualWidth >= (RadioButton.IsEnabled ? 116 : 156) ? Visibility.Visible : Visibility.Collapsed;

    internal void DisplayRadio(RadioState? state)
    {
        RadioButton.IsEnabled = state is RadioState.On or RadioState.Off;
        RadioStateText.Text = state?.ToString() ?? "Unavailable";
        FitRadioLabel();
        RadioButton.Background = state switch
        {
            RadioState.On => new SolidColorBrush(Color.FromRgb(20, 110, 73)),
            RadioState.Off => new SolidColorBrush(Color.FromRgb(166, 49, 57)),
            _ => Brushes.DimGray
        };
        AutomationProperties.SetName(RadioButton, "Bluetooth " + RadioStateText.Text);
        RadioButton.ToolTip = RadioButton.IsEnabled ? "Toggle Bluetooth radio" : "Bluetooth " + RadioStateText.Text;
    }

    async void SwitchRadio(object sender, RoutedEventArgs e)
    {
        var target = radio;
        if (target == null || busy) return;
        try
        {
            if (await Radio.RequestAccessAsync() != RadioAccessStatus.Allowed ||
                await target.SetStateAsync(target.State == RadioState.On ? RadioState.Off : RadioState.On) != RadioAccessStatus.Allowed)
                Status.Text = "Windows denied radio control.";
            if (target == radio) DisplayRadio(target.State);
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
        if (dragging) return;
        var button = (Button)sender;
        var device = (Device)button.DataContext;
        var menu = new ContextMenu { PlacementTarget = button };
        AddReceiverMenu(menu, device);
        var block = new MenuItem { Header = device.Blocked ? "Unblock device" : "Block automatic connections…",
            IsEnabled = device.CanBlock };
        block.Click += (_, _) => Operate(device, true);
        menu.Items.Add(block);
        var index = devices.IndexOf(device);
        var up = new MenuItem { Header = "Move up", IsEnabled = index > 0 };
        var down = new MenuItem { Header = "Move down", IsEnabled = index >= 0 && index < devices.Count - 1 };
        up.Click += (_, _) => MoveDevice(device.Address, index - 1);
        down.Click += (_, _) => MoveDevice(device.Address, index + 1);
        menu.Items.Add(up);
        menu.Items.Add(down);
        menu.Items.Add(new MenuItem { Header = device.Address, IsEnabled = false });
        menuOpen = true;
        menu.Closed += (_, _) => menuOpen = false;
        menu.IsOpen = true;
    }

    void Toggle(object sender, RoutedEventArgs e)
    {
        if (dragging) return;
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
        }
        catch (Exception e) { Status.Text = e.Message; }
    }

    async void LoadApps(object sender, EventArgs e)
    {
        try
        {
            var names = await Task.Run(WindowApps.Visible);
            if (!ProcessName.IsDropDownOpen) return;
            var text = ProcessName.Text;
            ProcessName.ItemsSource = names;
            ProcessName.Text = text;
        }
        catch (Exception error) { Status.Text = error.Message; }
    }

    void Fill(ComboBox priority, ComboBox apps, IEnumerable<Endpoint> endpoints)
    {
        var selected = (apps.SelectedItem as Target)?.Id;
        var priorityId = (priority.SelectedItem as Endpoint)?.Id;
        var choices = endpoints.OrderByDescending(d => d.Active).ThenBy(d => d.Name).ToArray();
        priority.ItemsSource = choices;
        priority.SelectedItem = choices.FirstOrDefault(d => d.Id == priorityId) ?? choices.FirstOrDefault();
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
        if (list.SelectedItem is not object target || next < 0 || next >= list.Items.Count) return;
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
        TriggerMode.SelectedIndex = p.Running ? 1 : 0;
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
        var profile = new Profile(name, Pick(AppOutput), Pick(AppInput), TriggerMode.SelectedIndex == 1);
        if (profile.Output == null && profile.Input == null)
        { Status.Text = "Choose a playback or recording device."; return; }
        var old = Profiles.Items.Cast<Profile>().FirstOrDefault(p => p.App.Equals(name, StringComparison.OrdinalIgnoreCase));
        var index = old == null ? Profiles.Items.Count : Profiles.Items.IndexOf(old);
        if (old != null) Profiles.Items.Remove(old);
        Profiles.Items.Insert(index, profile);
        Profiles.SelectedIndex = index;
        Status.Text = "Save rules to apply changes.";
    }
    void RemoveProfile(object sender, RoutedEventArgs e)
    {
        if (Profiles.SelectedIndex >= 0) Profiles.Items.RemoveAt(Profiles.SelectedIndex);
    }

    void Save(object sender, RoutedEventArgs e)
    {
        var rules = automation.Rules with
        {
            Enabled = Enabled.IsChecked == true,
            Outputs = OutputList.Items.Cast<Target>().ToList(),
            Inputs = InputList.Items.Cast<Target>().ToList(),
            Profiles = Profiles.Items.Cast<Profile>().ToList()
        };
        if (!Persist(rules)) return;
        automationError = null;
        Status.Text = rules.NeedsAudio() ? "Automatic switching on" : "Saved • No active rules";
        automation.Configure(rules);
    }

    internal void RenderPreview(string directory)
    {
        Rows.ItemsSource = devices = Task.Run(ReadRows).GetAwaiter().GetResult();
        PopulateSettings(devices);
        var radios = Task.Run(async () => await Radio.GetRadiosAsync()).GetAwaiter().GetResult();
        DisplayRadio(radios.FirstOrDefault(r => r.Kind == RadioKind.Bluetooth)?.State);
        RenderTabs(directory, Audio.Read(), 1);
    }

    void RenderTabs(string directory, List<Endpoint> endpoints, int scale)
    {
        Fill(Outputs, AppOutput, endpoints.Where(d => !d.Input));
        Fill(Inputs, AppInput, endpoints.Where(d => d.Input));
        if (Profiles.Items.Count > 0) Profiles.SelectedIndex = 0;
        foreach (var tab in new[] { DevicesTab, PriorityTab, AppsTab, SettingsTab })
        {
            Page(tab);
            // Leave space for the final row when rendering offscreen without a window.
            if (scale > 1 && tab == SettingsTab) Height = Math.Max(Height, 540);
            var root = (FrameworkElement)Content;
            root.Measure(new Size(Width, Height));
            root.Arrange(new Rect(0, 0, Width, Height));
            root.UpdateLayout();
            var bitmap = new RenderTargetBitmap((int)Width * scale, (int)Height * scale, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(root);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(directory, tab.Name + ".png"));
            encoder.Save(file);
        }
    }
}
