# BQC Plus

**Bluetooth & audio controls for Windows**

Manage paired devices and switch Windows audio from the system tray. Press **Ctrl+Alt+B** to open the flyout.

[Download for Windows x64](https://github.com/HamzaETTH/bqc/releases/latest/download/BQC-Plus-win-x64.zip) · [User guide](FLYOUT.md) · [Release notes and source](https://github.com/HamzaETTH/bqc/releases)

- **[Audio routing and app profiles](#how-audio-routing-works)** — Switch Windows to headphones and a USB mic when you focus Discord. Use your speakers while your music player runs in the background.
- **[Device priority](FLYOUT.md#automatic-switching)** — Rank playback devices and microphones independently. If your headphones disconnect, Windows can fall back to your speakers.
- **[Phone audio](FLYOUT.md#phone-audio)** — Play music or videos from your phone through your PC. Start receiving audio automatically when the phone reconnects.
- **[Bluetooth controls](FLYOUT.md#connections)** — Connect or disconnect paired devices, toggle Bluetooth and open Windows pairing from the tray.
- **[Volume and battery](#make-the-tray-work-for-you)** — Restore each device’s volume on reconnect, show its charge in the tray and get low-battery alerts.

<img src="img/devices.png" width="424" alt="BQC Plus device list with headphone battery level, phone playback active and a shortcut to Windows pairing">

BQC Plus is an independent fork of [pozitronik’s Bluetooth Quick Connect](https://github.com/pozitronik/bqc). The download contains the standalone Windows tray app and its command-line client. The original [Delphi application](CLASSIC.md) remains in the source tree.

## Get started

1. Install the [Microsoft .NET 10 **Desktop Runtime** for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) if you don’t already have it.
2. Extract the **entire ZIP** into a folder you can write to. Run **Bqc.Flyout.exe**. On the first launch, review the [setup instructions](FLYOUT.md#setup) and allow the two Microsoft Windows components to download from NuGet. No administrator access is needed for setup.
3. Open the tray icon or press **Ctrl+Alt+B**. Click a paired device to connect or disconnect. Use the gear to change the shortcut if another app already uses it.

Requires a Bluetooth adapter and 64-bit Windows 11 or Windows 10 version 2004 or newer. The list covers paired Classic Bluetooth devices. Pair new devices in Windows. BLE-only devices are outside this list.

## How audio routing works

BQC Plus changes the **Windows default playback device and microphone**. Apps set to use a specific device may ignore those changes. Switching is off until you turn on **Automatic switching** and click **Save rules**.

BQC Plus checks these rules in order, once for playback and once for recording. The example matches the screenshots below.

| Order | Rule | What happens in this example |
| --- | --- | --- |
| 1 | **Foreground** app profile | While Discord has focus, Windows uses the studio headphones and USB mic. |
| 2 | **Running** app profiles, in list order | Switch away from Discord while Music is running and playback moves to the desk speakers. Music leaves the mic choice to the next rule. |
| 3 | **Priority** lists | With neither profile active, the first available device in each list wins. Headphones come before speakers, and the USB mic is first for recording. |

If a device is unavailable, BQC Plus skips it. If no rule applies, it restores your previous default when available. [Set up your own rules](FLYOUT.md#automatic-switching).

<img src="img/priority.png" width="410" alt="Audio priority with headphones ahead of speakers and a USB microphone"> <img src="img/profiles.png" width="410" alt="App profiles for Discord in the foreground and a music player while running">

## Play phone audio on the PC

On a supported phone’s row, click the **phone-to-PC icon** just left of the connection status. Blue means the PC is ready to receive sound. Select the PC as the phone’s media output and press Play if needed. The device menu can start playback automatically on reconnect.

## Make the tray work for you

- Show battery percentage or get a low-charge notification when Windows reports a reading.
- Remember playback volume on reconnect and pause automation after a manual switch.
- Middle-click to toggle a favorite device or phone audio. Pin the panel, resize it or reorder the device list.
- Use [`bqcctl`](FLYOUT.md#connections) to list or control paired devices from a terminal.

<img src="img/settings.png" width="424" alt="Settings for manual overrides, volume memory, battery alerts, middle click and shortcuts">

*Screenshots show the actual app with sample devices and rules.*

**Device blocking** disables the entire selected device in Windows until you unblock it. This persists across restarts and requires administrator approval. See [connections and recovery](FLYOUT.md#connections).

## Idle behavior

The device list refreshes on open and every two seconds while visible. Hiding the panel stops the refresh timer and animation. Optional audio rules, volume memory, battery monitoring and active playback can still use resources.

In three 20-second idle measurements on one Windows PC, the .NET 10 build recorded **0 ms of measurable process CPU time**, zero device scans and a median **57 MiB of private memory**. This measures an idle tray with optional features off. [Test conditions and before/after timings](FLYOUT.md#performance-checks).

## Build from source

Use Windows and the [.NET 10 SDK](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) or later. The standalone app builds without Delphi.

```powershell
dotnet publish src/Flyout/Desktop -c Release -o build_temp/portable
dotnet run --project tests/Flyout -c Release
.\build_temp\portable\Bqc.Flyout.exe
```

For packaging, screenshots, optional hardware checks and integration with the Delphi host, see [build and test](FLYOUT.md#build-and-test).

## License and credits

Modified by **HamzaETTH**, December 14–30, 2026. BQC Plus is free software under the [GNU GPL version 3](LICENSE.txt), provided without warranty. The [notices](src/Flyout/NOTICE.txt) credit the original authors and the [MIT-licensed audio code](src/Flyout/BluetoothAudioSwitch.LICENSE.txt) adapted from Chris Poulter’s bluetooth-audio-switch. See [source and licensing](FLYOUT.md#source-and-licensing) for details.
