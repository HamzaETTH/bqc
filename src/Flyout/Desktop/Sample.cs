using Windows.Devices.Radios;

namespace Bqc;

public partial class Flyout
{
    // Public documentation. Keep this separate from --preview, which uses local devices.
    internal static void RenderSample(string directory)
    {
        var headphones = new Target("headphones", "Studio headphones");
        var speakers = new Target("speakers", "Desk speakers");
        var mic = new Target("mic", "USB mic");
        var rules = new Rules
        {
            Enabled = true, RememberVolume = true, OverrideMinutes = 15,
            Outputs = [headphones, speakers], Inputs = [mic],
            Profiles = [new("Discord.exe", headphones, mic), new("Music.exe", speakers, null, true)]
        };
        var panel = new Flyout(new(rules, Width: 424, AutoHeight: true)
        {
            Options = new() { Theme = "Dark", Threshold = 20, BatteryIcon = true, Middle = "receive:phone" }
        });
        panel.Rows.ItemsSource = panel.devices =
        [
            new("headset", "Studio headphones", true, false, true, Guid.Empty, 86, true),
            new("phone", "Pixel 9", true, false, true, Guid.Empty, 64, false) { Receiver = ReceiverState.Open },
            new("buds", "Travel earbuds", false, false, true, Guid.Empty, null, true),
            new("keyboard", "Wireless keyboard", false, false, true, Guid.Empty, null, false)
        ];
        panel.PopulateSettings(panel.devices);
        panel.RunAtLogin.IsChecked = false;
        panel.Shortcut.IsEnabled = panel.RunAtLogin.IsEnabled = panel.MiddleClick.IsEnabled = true;
        panel.DisplayRadio(RadioState.On);
        panel.RenderTabs(directory,
        [
            new(headphones.Id, headphones.Name, false, true, null, null),
            new(speakers.Id, speakers.Name, false, true, null, null),
            new(mic.Id, mic.Name, true, true, null, null)
        ], 2);
    }
}
