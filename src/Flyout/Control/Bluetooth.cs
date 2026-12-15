using System.ComponentModel;
using System.Runtime.InteropServices;
using Windows.Devices.Bluetooth;
using Windows.Devices.Enumeration;

namespace Bqc;

public record Device(string Address, string Name, bool Connected, bool Blocked, bool CanBlock,
    Guid Container, int? Battery, bool Headset)
{
    public string State => Blocked ? "Blocked" : Connected ? "Connected" : "Disconnected";
    public string Action => Blocked ? "Unblock" : Connected ? "Disconnect" : "Connect";
    public string Icon => Headset ? "\uE7F6" : "\uE702";
    public string Level => Connected && Battery != null ? Battery + "%" : "";
    [System.Text.Json.Serialization.JsonIgnore]
    public ReceiverState Receiver { get; init; }
}

public static class Bluetooth
{
    public static string Compact(string address) => address.Replace(":", "").Replace("-", "").ToUpperInvariant();

    public static Device Resolve(List<Device> devices, string selector)
    {
        var matches = devices.Where(d => d.Address == Compact(selector)).ToList();
        if (matches.Count == 0)
            matches = devices.Where(d => d.Name.Equals(selector, StringComparison.OrdinalIgnoreCase)).ToList();
        return matches.Count switch
        {
            0 => throw new KeyNotFoundException("No paired device matches. Run bqcctl list."),
            1 => matches[0],
            _ => throw new ArgumentException("Ambiguous device name. Specify a Bluetooth address.")
        };
    }

    public static async Task<List<Device>> Read()
    {
        const string prefix = "System.Devices.Aep.";
        string[] properties = [prefix + "IsConnected", prefix + "ContainerId", prefix + "DeviceAddress",
            prefix + "Bluetooth.Cod.Major"];
        var nodes = DeviceNode.Read(includeBatterySources: true).ToLookup(n => n.Address);
        var result = new List<Device>();
        var paired = await DeviceInformation.FindAllAsync(BluetoothDevice.GetDeviceSelectorFromPairingState(true),
            properties, DeviceInformationKind.AssociationEndpoint).AsTask().WaitAsync(TimeSpan.FromSeconds(8));
        foreach (var info in paired)
        {
            object? Value(int i) => info.Properties.TryGetValue(properties[i], out var value) ? value : null;
            var address = Compact(Value(2) as string ?? info.Id.Split('-').Last());
            if (address.Length != 12 || !address.All(Uri.IsHexDigit)) continue;
            var node = nodes[address].Count() == 1 ? nodes[address].First() : null;
            result.Add(new(address, info.Name, Value(0) is true, node?.Blocked == true,
                node != null, Value(1) is Guid guid ? guid : Guid.Empty, Value(0) is true ? node?.Battery : null,
                Convert.ToInt32(Value(3)) == 4));
        }
        // A disabled device can disappear from the paired AEP list.
        foreach (var node in nodes.SelectMany(group => group).Where(n => n.Blocked))
            if (!result.Any(d => d.Address == node.Address))
                result.Add(new(node.Address, node.Name, false, true, nodes[node.Address].Count() == 1, Guid.Empty, null, false));
        // AEP also returns historical pairings from other adapters.
        return result.Where(d => nodes.Contains(d.Address))
            .GroupBy(d => d.Address).Select(g => g.OrderByDescending(d => d.Connected).First())
            .OrderByDescending(d => d.Connected).ThenBy(d => d.Name).ToList();
    }

    public static async Task<string> Execute(string command, string selector)
    {
        var device = Resolve(await Read(), selector);
        using var gate = new Semaphore(1, 1, @"Local\BQC.Control." + device.Address);
        if (!gate.WaitOne(0)) throw new InvalidOperationException("Device is busy.");
        try
        {
            device = Resolve(await Read(), device.Address);
            if (command is "block" or "unblock")
            {
                var node = DeviceNode.Read().Single(n => n.Address == device.Address);
                node.SetBlocked(command == "block");
                return device.Name + (command == "block" ? " blocked" : " unblocked");
            }
            if (device.Blocked) throw new InvalidOperationException("Unblock the device first.");
            var connect = command switch
            {
                "connect" => true, "disconnect" => false, "toggle" => !device.Connected,
                _ => throw new ArgumentException("Unsupported command")
            };
            if (device.Connected == connect) return device.State;
            if (!Audio.OneShot(device.Container, connect)) ChangeServices(device.Address, connect);
            for (var i = 0; i < 20; i++)
            {
                await Task.Delay(500);
                var observed = (await Read()).FirstOrDefault(d => d.Address == device.Address);
                if (observed != null && observed.Connected == connect) return observed.Name + " • " + observed.State;
            }
            throw new TimeoutException("Windows did not confirm the connection change. Check range and device status.");
        }
        finally { gate.Release(); }
    }

    // Same Classic Bluetooth service families as BQC's Bluetooth.ConnectionStrategies.
    private static void ChangeServices(string address, bool enable)
    {
        var info = new DeviceInfo { Size = Marshal.SizeOf<DeviceInfo>(), Address = Convert.ToUInt64(address, 16) };
        var error = BluetoothGetDeviceInfo(0, ref info);
        if (error != 0) throw new Win32Exception(error);
        int[] services = ((info.Class >> 8) & 31) switch
        {
            4 => [0x110b, 0x111e, 0x1108, 0x110e],
            5 => [0x1124],
            _ => [0x110b, 0x111e, 0x1124]
        };
        var success = false;
        foreach (var service in services)
        {
            var id = new Guid($"{service:x8}-0000-1000-8000-00805f9b34fb");
            error = BluetoothSetServiceState(0, ref info, ref id, enable ? 1 : 0);
            success |= error == 0;
        }
        if (!success) throw new Win32Exception(error);
    }

    // BLUETOOTH_DEVICE_INFO includes two SYSTEMTIMEs and a 248-WCHAR name.
    [StructLayout(LayoutKind.Sequential, Size = 560)]
    private struct DeviceInfo { public int Size; public ulong Address; public uint Class; }
    [DllImport("bthprops.cpl")] static extern int BluetoothGetDeviceInfo(nint radio, ref DeviceInfo info);
    [DllImport("bthprops.cpl")] static extern int BluetoothSetServiceState(nint radio, ref DeviceInfo info, ref Guid id, int flags);
}
