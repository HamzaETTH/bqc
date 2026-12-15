using Windows.Media.Audio;

namespace Bqc;

// All sessions and UI changes are owned by the flyout dispatcher. The WinRT
// state callback only posts work, including when Windows closes a remote link.
public partial class Flyout
{
    private const string AudioAction = "receive:";
    private readonly AutoPlayback autoPlayback = new();
    private readonly Dictionary<string, AudioPlaybackConnection> receivers = new();
    private readonly HashSet<string> opening = new();
    private bool checkingPhones, phonesDirty;

    private ReceiverState StateFor(Device device, bool available)
    {
        if (opening.Contains(device.Address)) return ReceiverState.Opening;
        if (receivers.ContainsKey(device.Address)) return ReceiverState.Open;
        return available && !device.Blocked ? ReceiverState.Ready : ReceiverState.Unavailable;
    }

    private async Task<List<Device>> ReadRows()
    {
        var bluetooth = Task.Run(Bluetooth.Read);
        Dictionary<string, string> sources;
        try { sources = await Task.Run(PhoneAudio.Discover); }
        catch (Exception) { sources = []; } // Bluetooth controls still work if the receiver service is unavailable.
        var found = await bluetooth;
        return found.Select(d => d with { Receiver = StateFor(d, sources.ContainsKey(d.Address)) }).ToList();
    }

    private void UpdateRow(string address)
    {
        if (dragging || quitting) return;
        var index = devices.FindIndex(d => d.Address == address);
        if (index < 0) return;
        var device = devices[index];
        var next = devices.ToList();
        next[index] = device with { Receiver = StateFor(device, device.Receiver != ReceiverState.Unavailable) };
        Rows.ItemsSource = devices = next;
    }

    private void ReceiverChanged(AudioPlaybackConnection sender, object args)
    {
        Dispatcher.InvokeAsync(() =>
        {
            if (quitting) return;
            // The event can arrive after a stop or from a different WinRT wrapper.
            // Inspect only sessions we still own, never a stale sender.
            foreach (var (address, session) in receivers.ToArray())
            {
                if (opening.Contains(address)) continue;
                try { if (session.State != AudioPlaybackConnectionState.Closed) continue; }
                catch (COMException) { } // The remote device was removed.
                ConfirmClosed(address, session);
            }
        });
    }

    private async void ConfirmClosed(string address, AudioPlaybackConnection session)
    {
        // A source can briefly report Closed while the media transport changes.
        await Task.Delay(1200);
        if (quitting || !receivers.TryGetValue(address, out var current) || !ReferenceEquals(current, session)) return;
        try { if (session.State != AudioPlaybackConnectionState.Closed) return; }
        catch (COMException) { }
        ReleaseReceiver(address);
        UpdateRow(address);
        if (IsVisible) Status.Text = "Phone audio closed";
    }

    private void ReleaseReceiver(string address)
    {
        if (!receivers.Remove(address, out var session)) return;
        try { session.StateChanged -= ReceiverChanged; }
        catch (COMException) { }
        try { session.Dispose(); }
        catch (COMException) { } // Windows may have already torn down the device.
    }

    private void CloseReceivers()
    {
        foreach (var address in receivers.Keys.ToArray()) ReleaseReceiver(address);
    }

    private async Task StartReceiver(string address, bool automatic)
    {
        if (quitting || receivers.ContainsKey(address) || !opening.Add(address)) return;
        UpdateRow(address);
        try
        {
            var sources = await Task.Run(PhoneAudio.Discover);
            if (quitting || (automatic && !options.AutoReceive.Contains(address))) return;
            if (!sources.TryGetValue(address, out var id))
                throw new InvalidOperationException("Phone audio unavailable. Check pairing and Bluetooth media audio on the phone.");
            var session = await Task.Run(() => AudioPlaybackConnection.TryCreateFromId(id))
                ?? throw new InvalidOperationException("Windows could not create the phone audio receiver.");
            if (quitting) { session.Dispose(); return; }
            receivers.Add(address, session);
            session.StateChanged += ReceiverChanged;
            await Task.Run(() => OpenTransport(session));
        }
        catch
        {
            ReleaseReceiver(address);
            throw;
        }
        finally
        {
            opening.Remove(address);
            UpdateRow(address);
        }
    }

    private static async Task OpenTransport(AudioPlaybackConnection session)
    {
        await session.StartAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(10));
        var result = await session.OpenAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(20));
        if (result.Status != AudioPlaybackConnectionOpenResultStatus.Success)
            throw new InvalidOperationException($"Phone audio failed ({result.Status}). Check media audio on your phone.");

        // Success and the Opened notification are asynchronous. Keep the receiver
        // alive during negotiation, returning immediately when already open.
        if (!await PhoneAudio.WaitForOpen(() => session.State == AudioPlaybackConnectionState.Opened,
                () => Task.Delay(100)))
            throw new InvalidOperationException("Windows did not confirm phone audio. Check the phone’s media output and try again.");
    }

    private async Task ToggleReceiver(string address, bool fromTray)
    {
        if (busy || quitting || opening.Contains(address)) return;
        var stop = receivers.ContainsKey(address);
        autoPlayback.Suppress(address);
        try
        {
            if (stop)
            {
                ReleaseReceiver(address);
                UpdateRow(address);
            }
            else await StartReceiver(address, false);
            if (quitting) return;
            if (fromTray) Notify("Phone audio", stop ? "Audio stopped" : "Ready to play through this PC");
            else Status.Text = "";
        }
        catch (Exception e)
        {
            if (quitting) return;
            Status.Text = e.Message;
            if (fromTray) Notify("Phone audio", e.Message);
        }
    }

    private async void SpeakerClick(object sender, RoutedEventArgs e)
    {
        if (dragging) return;
        var device = (Device)((Button)sender).DataContext;
        await ToggleReceiver(device.Address, false);
    }

    private void AddReceiverMenu(ContextMenu menu, Device device)
    {
        var address = device.Address;
        if (device.Receiver == ReceiverState.Unavailable && !options.AutoReceive.Contains(address)) return;
        var automatic = new MenuItem
        {
            Header = "Play audio on this PC when connected",
            IsCheckable = true, IsChecked = options.AutoReceive.Contains(address)
        };
        automatic.Click += (_, _) =>
        {
            var previous = options;
            var selected = options.AutoReceive.ToHashSet();
            if (automatic.IsChecked) selected.Add(address);
            else selected.Remove(address);
            options = options with { AutoReceive = selected.ToList() };
            if (!Persist()) { options = previous; return; }
            autoPlayback.Forget(address);
            ConfigureWatcher();
        };
        menu.Items.Add(automatic);
        menu.Items.Add(new Separator());
    }

    // Only called on opt-in, startup, and Bluetooth connection events.
    private async void CheckAutoPlayback()
    {
        if (quitting || options.AutoReceive.Count == 0) return;
        if (checkingPhones) { phonesDirty = true; return; }
        checkingPhones = true;
        try
        {
            do
            {
                phonesDirty = false;
                var current = await Task.Run(Bluetooth.Read);
                if (quitting) return;
                foreach (var address in autoPlayback.Arrivals(options.AutoReceive, current))
                {
                    try { await StartReceiver(address, true); }
                    catch (Exception e) { if (!quitting) Notify("Automatic phone audio", e.Message); }
                }
            } while (phonesDirty && !quitting);
        }
        catch (Exception e) { if (!quitting) Status.Text = e.Message; }
        finally { checkingPhones = false; }
    }
}
