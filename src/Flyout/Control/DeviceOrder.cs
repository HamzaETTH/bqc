namespace Bqc;

public static class DeviceOrder
{
    public static List<Device> Sort(IEnumerable<Device> devices, List<string> order) =>
        devices.OrderBy(d =>
        {
            var index = order.IndexOf(d.Address);
            return index >= 0 ? index : int.MaxValue;
        }).ToList();

    public static List<string> Move(List<Device> visible, List<string> existing, string address, int target)
    {
        var addresses = visible.Select(d => d.Address).ToList();
        if (target < 0 || target >= addresses.Count || !addresses.Remove(address)) return existing;
        addresses.Insert(target, address);
        // Keep places for devices which are currently absent.
        var ordered = new Queue<string>(addresses);
        var result = existing.Distinct().Select(a => addresses.Contains(a) ? ordered.Dequeue() : a).ToList();
        result.AddRange(ordered);
        return result;
    }
}
