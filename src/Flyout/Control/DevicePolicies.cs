namespace Bqc;

public sealed class BatteryPolicy
{
    private readonly HashSet<string> alerted = new();

    public List<Device> Check(IEnumerable<Device> devices, int threshold)
    {
        var alerts = new List<Device>();
        if (threshold <= 0) { alerted.Clear(); return alerts; }
        foreach (var device in devices)
        {
            if (!device.Connected || device.Battery is not int level) continue;
            if (level > threshold) alerted.Remove(device.Address);
            else if (alerted.Add(device.Address)) alerts.Add(device);
        }
        return alerts;
    }

    public static Device? Indicator(IEnumerable<Device> devices, string? favorite) =>
        devices.Where(d => d.Connected && d.Battery.HasValue)
            .OrderByDescending(d => d.Address == favorite).ThenBy(d => d.Battery).FirstOrDefault();
}

public sealed class VolumeMemory
{
    private HashSet<string>? previous;
    public Dictionary<string, float> Levels { get; } = new();

    public void Reset() => previous = null;

    public bool Update(IEnumerable<Endpoint> endpoints, Func<string, float> read, Action<string, float> write)
    {
        var live = endpoints.Where(d => !d.Input && d.Active).Select(d => d.Id).ToHashSet();
        var changed = false;
        foreach (var id in live)
        {
            var known = Levels.TryGetValue(id, out var remembered);
            if (previous != null && !previous.Contains(id) && known && remembered is >= 0 and <= 1)
            {
                write(id, remembered);
                continue;
            }
            var value = read(id);
            if (value is >= 0 and <= 1 && (!known || Math.Abs(value - remembered) > 0.001f))
            {
                Levels[id] = value;
                changed = true;
            }
        }
        previous = live;
        return changed;
    }
}
