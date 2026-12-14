using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using BluetoothAudioSwitch.Interop;

namespace Bqc;

internal record DeviceNode(string Address, uint Handle, bool Blocked)
{
    // Resolve only Bluetooth device roots, never the radio or an arbitrary user-supplied PnP ID.
    internal static IEnumerable<DeviceNode> Read()
    {
        const uint enumerator = 1;
        Check(CM_Get_Device_ID_List_SizeW(out var size, "BTHENUM", enumerator));
        var buffer = new char[size];
        Check(CM_Get_Device_ID_ListW("BTHENUM", buffer, size, enumerator));
        foreach (var path in new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries))
        {
            var match = Regex.Match(path, @"^BTHENUM\\DEV_([0-9A-F]{12})\\[^\\]+$", RegexOptions.IgnoreCase);
            if (!match.Success || CM_Locate_DevNodeW(out var node, path, 0) != 0) continue;
            if (CM_Get_DevNode_Status(out _, out var problem, node, 0) != 0) continue;
            yield return new(match.Groups[1].Value.ToUpperInvariant(), node, problem == 22);
        }
    }

    private byte[] Property(Guid format, uint id)
    {
        var key = new PropertyKey(format, id);
        var bytes = new byte[1024];
        uint length = (uint)bytes.Length;
        return CM_Get_DevNode_PropertyW(Handle, ref key, out _, bytes, ref length, 0) == 0
            ? bytes[..(int)length] : [];
    }

    public string Name => System.Text.Encoding.Unicode.GetString(
        Property(new("a45c254e-df1c-4efd-8020-67d146a850e0"), 14)).TrimEnd('\0');

    public int? Battery => Property(new("104ea319-6ee2-4701-bd47-8ddbf425bbe5"), 2)
        is [var value, ..] && value <= 100 ? value : null;

    public void SetBlocked(bool block)
    {
        if (Blocked == block) return;
        const uint persistent = 0x8; // CM_DISABLE_PERSIST
        Check(block ? CM_Disable_DevNode(Handle, persistent) : CM_Enable_DevNode(Handle, 0));
        Check(CM_Get_DevNode_Status(out _, out var problem, Handle, 0));
        if ((problem == 22) != block) throw new InvalidOperationException("Windows did not confirm the device state.");
    }

    private static void Check(uint result)
    {
        if (result != 0) throw new InvalidOperationException($"Device Manager returned 0x{result:X}. Check permissions and adapter status.");
    }

    private const string Lib = "cfgmgr32.dll";
    [DllImport(Lib, CharSet = CharSet.Unicode)] static extern uint CM_Get_Device_ID_List_SizeW(out uint size, string filter, uint flags);
    [DllImport(Lib, CharSet = CharSet.Unicode)] static extern uint CM_Get_Device_ID_ListW(string filter, [Out] char[] buffer, uint size, uint flags);
    [DllImport(Lib, CharSet = CharSet.Unicode)] static extern uint CM_Locate_DevNodeW(out uint node, string id, uint flags);
    [DllImport(Lib)] static extern uint CM_Get_DevNode_Status(out uint status, out uint problem, uint node, uint flags);
    [DllImport(Lib)] static extern uint CM_Get_DevNode_PropertyW(uint node, ref PropertyKey key, out uint type, [Out] byte[] data, ref uint size, uint flags);
    [DllImport(Lib)] static extern uint CM_Disable_DevNode(uint node, uint flags);
    [DllImport(Lib)] static extern uint CM_Enable_DevNode(uint node, uint flags);
}
