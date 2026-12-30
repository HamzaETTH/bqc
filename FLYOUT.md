# BQC Plus user guide

This fork adds a Windows 10 (2004+) / Windows 11 WPF flyout and a console client to BQC. Both need the .NET 10 Desktop Runtime. Keep all the published files together.

## Setup

The [Windows x64 release](https://github.com/HamzaETTH/bqc/releases) is unsigned. Extract it to a writable folder and run `Bqc.Flyout.exe` once before using the CLI or starting hidden. Install the [x64 .NET 10 Desktop Runtime](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) if prompted.

The ZIP leaves two Microsoft libraries out of the download. On first launch, BQC asks before fetching [Microsoft.Windows.SDK.NET.Ref 10.0.19041.87](https://www.nuget.org/packages/Microsoft.Windows.SDK.NET.Ref/10.0.19041.87) from NuGet. Read the [Windows SDK terms](https://aka.ms/WinSDKLicenseURL) before accepting. Choosing No exits without downloading anything. BQC checks the package's SHA-256 digest and extracts only `Microsoft.Windows.SDK.NET.dll` and `WinRT.Runtime.dll` beside the executable. It skips setup once both files exist. There is no ongoing update check.

For offline use, build on a connected Windows PC with the command below and copy the complete publish folder to your own PC. To update, exit the previous copy from the tray and extract the release into an empty folder. Settings are stored separately. If the previous folder had a sign-in shortcut, turn it off in the old copy before moving and re-enable it in the new one.

## Run it

- Launch `Bqc.Flyout.exe` on its own. Click its tray icon, use the flyout shortcut (default Ctrl+Alt+B), or launch it again to toggle the window. Use `--tray` for a hidden start. Right-click the icon to exit. If another app owns the shortcut you can still save other preferences and change the key in Settings.
- With the rebuilt Delphi host and flyout files side by side, launch `bqc.exe` instead. BQC owns the tray, settings, autostart and global shortcut. Shift-click the tray icon for the original list. The companion exits with its host. Without the flyout files, BQC uses its original UI.
- Drag the header or resize a window edge. The pin keeps the panel on top. Escape hides it. The window remembers placement and pin state in `%LOCALAPPDATA%\BQC\flyout.json`. Native BQC settings stay in `bqc.ini`.
- The flyout uses Windows device names and paired Classic Bluetooth devices with present BTHENUM roots. Native BQC retains its BLE, pairing, alias, notification, visibility and separate battery settings.
- Drag device rows or choose **… → Move up / Move down**. The new order is saved immediately by Bluetooth address. Drag entries in either audio list or the profile list, then **Save rules**.

## Settings

Click the gear or right-click the blue and mint tray icon and choose **Settings**. Click **Save settings** after editing. The standalone tray supports a sign-in shortcut, system/light/dark appearance, a global shortcut and a middle-click action. Middle-click can toggle a specific paired device, open settings, show the flyout or do nothing. Click the shortcut field and press a combination with Ctrl, Alt or Win. Backspace clears it. The integrated Delphi host owns its own tray and shortcuts.

- **Low battery** alerts use a threshold from 5% to 50%. A notification fires once per device at or below the threshold until a higher reading rearms it, the threshold changes or the app restarts. **Test alert** sends a sample notification. Windows notification settings may suppress popups.
- **Tray battery** replaces the tray icon with the percentage of the middle-click device, or the lowest reported level when that device has no reading. The glyph returns if no connected device reports a percentage. Alerts and the percentage require a battery reading from Windows. When either is enabled, the app listens for Bluetooth connection changes and checks charge once a minute in the background.
- **Manual override** pauses rules separately for playback and recording for 5, 15, 30, 60 or 120 minutes. If you pick speakers in EarTrumpet, your microphone rule can still run. Choose **Resume** to end the pause early. Disconnecting the chosen device also ends the pause. Windows does not identify the reason for default changes. BQC infers a manual choice from an unexpected multimedia default while the active device list is unchanged. A change from another app can also count.
- **Volume memory** samples active playback levels every two seconds and stores changes by endpoint ID in `%LOCALAPPDATA%\BQC\volumes.json`. It restores the last observed level when a device reconnects. It learns current levels at startup, leaves mute alone and never changes microphone gain. Very brief disconnects between checks can be missed.

## Phone audio

Click the **phone → PC** icon just to the left of the phone’s connection status. Gray means routing is available. Blue means Windows is ready to receive audio, even if the phone is silent. If your video pauses during the switch, press Play on the phone and check that this PC is selected as its Bluetooth media output. Click the blue icon again to stop routing. Clicking the device name controls the whole Bluetooth connection.

- In the phone's **…** menu, check **Play audio on this PC when connected** for automatic playback. This also applies at BQC startup or when you enable it with the phone already connected. A manual stop lasts until the next Bluetooth connection. Unchecking the option disables future automatic starts. Use Stop to close an existing session.
- Under **Settings → Middle-click the tray icon**, choose **Toggle phone audio • [phone name]** and save. The plain device toggle still controls Bluetooth itself.
- The route icon appears for paired devices that Windows exposes as audio sources. BQC uses Windows AudioPlaybackConnection directly. No separate receiver app is needed. If another receiver already has the stream, close that audio session first. Closing BQC releases its sessions. The phone option uses Bluetooth connection events and adds no background timer.

## Connections

The Bluetooth button in the header turns the PC’s Bluetooth radio on or off from any tab. Green means on, red means off and gray means Windows cannot offer the toggle. On narrow windows, the icon and state stay visible. **Pair a device** opens Windows Bluetooth settings.

Click a device to connect or disconnect. Use **…** to block automatic connections. **Blocking disables the whole selected device in Windows**, including manual use and other profiles, until unblocked. The change survives app exit and restart. Administrator approval is required. It does not remove pairing or disable the radio.

Click a blocked row to unblock, then connect if needed. Windows may reconnect immediately. If the app is unavailable, open Device Manager, expand Bluetooth and enable the individual device. Turn off native BQC auto-connect for that device if you do not want BQC to try to connect on startup.

The CLI works without the tray process or HTTP server. From PowerShell in the app directory, for example,

```powershell
.\bqcctl.exe list
.\bqcctl.exe list --json
.\bqcctl.exe audio
.\bqcctl.exe connect "My headphones"
.\bqcctl.exe disconnect AA:BB:CC:DD:EE:FF
.\bqcctl.exe toggle "My headphones"
# These two require an elevated PowerShell
.\bqcctl.exe block AABBCCDDEEFF
.\bqcctl.exe unblock AABBCCDDEEFF
```

Use an exact name or a compact, colon-separated or hyphenated address. Exit codes are 0 for success, 1 for usage, 2 for missing device, 3 for ambiguity and 4 for other failures. Windows must report the requested connection state. Drivers and device profiles determine which operations are supported. A timeout means the state was not confirmed. Recheck with `list` before retrying a toggle.

Audio devices use kernel streaming reconnect/disconnect requests matched by container ID. When unavailable or rejected, the Classic fallback changes Bluetooth service state using the same profile families as BQC. Disconnect through this fallback can leave a service disabled until an explicit connect. BLE-only peripherals are outside this path.

## Automatic switching

1. Open **Priority**, pick a playback or recording endpoint and click **Add**. Move the most preferred endpoint to the top. You can include unplugged devices in advance. Availability means Windows reports the audio endpoint active. Ranking does not attempt to connect a remote device.
2. Under **App profiles**, select a running app or enter an executable such as `Discord.exe`. Pick playback, recording or both, then click **Add or update**. Select an existing entry to edit it.
3. Turn on **Automatic switching** and click **Save rules**. This saves both tabs. Automation runs while the tray app runs.

**Foreground** follows the focused app. **Running** continues when the executable is minimized or in the background, including apps that remain in the tray. For each direction BQC tries the foreground profile first, then running profiles in list order, then device priority. With no applicable target the app restores the previous available defaults for that direction. Disable switching and save, or quit normally, to restore available prior defaults. Restoration is in memory and cannot run after a forced shutdown.

Without active profiles there is no process tracking. Only enabled foreground profiles install a foreground hook. Running profiles check the configured executable names in your session during the two-second audio checks. Priority alone only checks audio. The executable dropdown lists visible apps only when opened. The Devices view refreshes every two seconds while visible. With no active rules, volume memory or battery features, there is no background polling.

The tray app uses software rendering to reduce memory use. Opening Devices always requests a fresh scan. Finishing the scan or hiding the panel stops the spinner's animation clock. Hiding the panel leaves active phone sessions open.

The app changes system-wide console, multimedia and communications defaults. Applications with explicit output settings may ignore changes. Without manual override, an active rule can immediately replace a manual default change.

## Performance checks

The earlier flyout could keep scheduling frames after the refresh spinner disappeared. Explicitly removing its clock stopped those callbacks. Software rendering also reduced the memory used by the tray.

In an isolated comparison on one Windows PC, both versions used .NET 8 Release builds. Each process opened and hid Devices four times with three paired devices and one phone audio source. These are medians for this fork before and after the rendering change, not comparisons with the original Delphi app.

| Operation | Before | After |
| --- | ---: | ---: |
| First refresh after tray startup, 8 trials | 405 ms | 213 ms |
| Repeat refresh, 24 trials | 85 ms | 95 ms |
| Hide after repeat refresh, 24 trials | 39 ms | 3 ms |
| Private memory after settling, 3 trials | 94.8 MiB | 57.7 MiB |
| CPU time over 20 seconds hidden, 3 trials | 125 ms | 0 ms measured |

The first refresh includes device and radio enumeration. Repeat refreshes were slightly slower. A separate check on the .NET 10 build used the same private desktop fixture, waited 12 seconds after hiding and observed three 20-second intervals. Private bytes ranged from 55.7 to 56.8 MiB, with zero scans and no increase in measured CPU time. Neither a tray icon in Explorer nor a global shortcut was registered in the fixture. These numbers depend on drivers and timer resolution. They exclude setup, active playback and opt-in background features.

## Build and test

From the repository root with the .NET 10 SDK or newer,

```powershell
dotnet publish src/Flyout/Desktop -c Release -o build_temp/portable
dotnet run --project tests/Flyout -c Release
dotnet run --project tests/Flyout -c Release -- --live
```

Run `./package-flyout.ps1` in PowerShell to produce `build_temp/BQC-Plus-win-x64.zip`. The package script builds the standalone app only. The desktop and CLI share the Windows SDK version set in `src/Flyout/Directory.Build.props`. If upgrading it, update the matching download URL, digest and archive paths in `WindowsSupport.cs` and verify a fresh extraction.

To regenerate the four public screenshots, run `Bqc.Flyout.exe --sample <existing-folder>` from a full publish folder. It uses example data without querying Bluetooth or changing audio rules. Rebuild the executable icon from `Desktop/Mark.xaml` with `pwsh -STA -File src/Flyout/BuildIcon.ps1`.

The live checks enumerate hardware and defaults without changing them. `Bqc.Flyout.exe --preview <existing-folder>` renders all four views with local device names. Keep these images private. `--smoke-test` starts the tray briefly with automation off. For a combined build use the RAD Studio toolchain described in CLASSIC.md plus the .NET SDK. The batch scripts publish the companion with the host.

To check idle behavior, use a test profile with optional automation off. Open Devices, hide it during a refresh and immediately reopen it. Confirm the new scan finishes and the spinner stops. Hide it again, let startup work settle and measure process CPU time and private bytes over 20 seconds. A hidden window should have no repeating render callbacks or device scans. Check that reopening still refreshes the list.

## Source and licensing

The fork retains BQC's GPL-3.0 license. The Windows integration lives in `src/Presentation/UI.Flyout.pas`. The WPF presentation and command line share the new control layer under `src/Flyout`. No writable HTTP endpoint is introduced.

- [bluetooth-audio-switch](https://github.com/chrispoulter/bluetooth-audio-switch/tree/73b05d03b161b206c19d3fa80b6370e18f0b325b/src/BluetoothAudioSwitch) supplied MIT-licensed interop definitions and the basis for audio requests. See BluetoothAudioSwitch.LICENSE.txt in the package.
- [PauseMyBluetooth](https://github.com/MajMcCloud/PauseMyBluetooth/blob/96cd6ba0f65736f33e33d59a1147615ac41acc69/APIs/DeviceService.cs) informed the device-node approach. BQC uses a persistent disable flag and verifies device status.
- [WindowsAudioSwitcher](https://github.com/mariosemes/WindowsAudioSwitcher/blob/76fefe02530566f06f896172d7003e877a548d8c/src/WindowsAudioSwitcher/Rules/RuleEngine.cs) was studied for behavior only. The priority engine is independently implemented. No PolyForm Noncommercial source is included.
- [SoundSwitch](https://github.com/Belphemur/SoundSwitch/blob/a5098fa0ddcb6c70f539dfb30e202e7131ffc6b9/SoundSwitch.Audio.Manager/WindowMonitor.cs) informed foreground triggers. The flyout implements its own profile and restoration logic.
