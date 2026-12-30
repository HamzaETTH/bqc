# BQC Plus

**Bluetooth & audio controls for Windows**

Connect headphones, play your phone through your PC, and choose which speakers and microphone Windows should use when you open a game or join a call.

[Download for Windows x64](https://github.com/HamzaETTH/bqc/releases/latest/download/BQC-Plus-win-x64.zip) · [User guide](FLYOUT.md) · [Release notes and source](https://github.com/HamzaETTH/bqc/releases)

<img src="img/devices.png" width="424" alt="BQC Plus device list with headphone battery level, phone playback active and a shortcut to Windows pairing">

BQC Plus is an independent fork of [pozitronik’s Bluetooth Quick Connect](https://github.com/pozitronik/bqc). The download contains the standalone Windows tray app and its command-line client. The original [Delphi application](CLASSIC.md) remains in the source tree.

## Get started

1. Install the [Microsoft .NET 10 **Desktop Runtime** for Windows x64](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) if you don’t already have it.
2. Extract the **entire ZIP** into a folder you can write to. Run **Bqc.Flyout.exe**. On the first launch, review the [setup instructions](FLYOUT.md#setup) and allow the two Microsoft Windows components to download from NuGet. No administrator access is needed for setup.
3. Open the tray icon or press **Ctrl+Alt+B**. Click a paired device to connect or disconnect. Use the gear to change the shortcut if another app already uses it.

Requires a Bluetooth adapter and 64-bit Windows 11 or Windows 10 version 2004 or newer. The list covers paired Classic Bluetooth devices. Pair new devices in Windows. BLE-only devices are outside this list.

## What the fork adds

### Pick the right output and microphone

Put your headphones above your speakers under **Priority**. When the headphones disconnect, BQC Plus can fall back to the speakers. Under **App profiles**, you can give Discord a USB microphone and use a different output for a music player. Drag to reorder, turn on **Automatic switching**, then **Save rules**.

<img src="img/priority.png" width="410" alt="Audio priority with headphones ahead of speakers and a USB microphone"> <img src="img/profiles.png" width="410" alt="App profiles for Discord in the foreground and a music player while running">

Rules switch the **Windows defaults**. An app already set to a specific device can keep using it. Switching is off until you enable it.

### Play phone audio on the PC

Click the phone-to-PC icon beside a supported phone. Blue means the PC is ready to receive sound. Select the PC as the phone’s media output and press Play if needed. The device menu can start playback automatically on reconnect.

### Make the tray work for you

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
