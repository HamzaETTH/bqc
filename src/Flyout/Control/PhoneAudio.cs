using System.Text.RegularExpressions;
using Windows.Devices.Enumeration;
using Windows.Media.Audio;

namespace Bqc;

public enum ReceiverState { Unavailable, Ready, Opening, Open }

public static class PhoneAudio
{
    public static async Task<bool> WaitForOpen(Func<bool> opened, Func<Task> wait)
    {
        for (int i = 0; i < 80; i++)
        {
            if (opened()) return true;
            await wait();
        }
        return opened();
    }

    // A Windows receiver interface identifies the remote Bluetooth source.
    // Match its instance address, never a display name or a local adapter address.
    public static string? Address(string interfaceId)
    {
        var match = Regex.Match(interfaceId, @"&([0-9a-f]{12})_[0-9a-f]+#", RegexOptions.IgnoreCase);
        return match.Success ? match.Groups[1].Value.ToUpperInvariant() : null;
    }

    public static async Task<Dictionary<string, string>> Discover()
    {
        var devices = await DeviceInformation.FindAllAsync(AudioPlaybackConnection.GetDeviceSelector())
            .AsTask().WaitAsync(TimeSpan.FromSeconds(6));
        return devices.Where(d => d.IsEnabled && Address(d.Id) != null)
            .GroupBy(d => Address(d.Id)!)
            .Where(g => g.Count() == 1)
            .ToDictionary(g => g.Key, g => g.Single().Id);
    }
}

// An explicit stop or a failed attempt must not reconnect on unrelated AEP updates.
public sealed class AutoPlayback
{
    private readonly HashSet<string> present = new();

    public string[] Arrivals(IEnumerable<string> selected, IEnumerable<Device> devices)
    {
        var allowed = selected.ToHashSet();
        var connected = devices.Where(d => d.Connected && !d.Blocked && allowed.Contains(d.Address))
            .Select(d => d.Address).ToHashSet();
        present.IntersectWith(connected);
        return connected.Where(present.Add).ToArray();
    }

    public void Suppress(string address) => present.Add(address);
    public void Forget(string address) => present.Remove(address);
}
