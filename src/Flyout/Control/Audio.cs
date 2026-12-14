using System.Runtime.InteropServices;
using BluetoothAudioSwitch.Interop;

namespace Bqc;

public record Endpoint(string Id, string Name, bool Input, bool Active, Guid? Container, string? Filter)
{
    public override string ToString() => Name + (Active ? "" : "  (offline)");
}

public static class Audio
{
    private static IMMDeviceEnumerator Enumerator() =>
        (IMMDeviceEnumerator)Activator.CreateInstance(Type.GetTypeFromCLSID(ComIds.MMDeviceEnumeratorClsid, true)!)!;

    public static List<Endpoint> Read(bool filters = false)
    {
        var enumerator = Enumerator();
        var result = new List<Endpoint>();
        foreach (var flow in new[] { EDataFlow.Render, EDataFlow.Capture })
        {
            enumerator.EnumAudioEndpoints(flow, DeviceState.Active | DeviceState.Unplugged, out var devices);
            devices.GetCount(out var count);
            for (uint i = 0; i < count; i++)
            {
                try
                {
                    devices.Item(i, out var device);
                    device.GetId(out var id);
                    device.GetState(out var state);
                    device.OpenPropertyStore(0, out var store);
                    var name = ReadProperty(store, PropertyKeys.DeviceFriendlyName, v => v.AsString());
                    var container = ReadProperty(store, PropertyKeys.DeviceContainerId, v => v.AsGuid());
                    result.Add(new(id, name ?? id, flow == EDataFlow.Capture, state == DeviceState.Active,
                        container, filters ? Filter(device) : null));
                }
                catch (COMException) { } // Endpoint removed during enumeration.
            }
        }
        return result;
    }

    private static T? ReadProperty<T>(IPropertyStore store, PropertyKey key, Func<PropVariant, T?> get)
    {
        try
        {
            store.GetValue(ref key, out var value);
            try { return get(value); }
            finally { NativeMethods.PropVariantClear(ref value); }
        }
        catch (COMException) { return default; }
    }

    // Adapted from bluetooth-audio-switch (MIT). Only follow the selected container.
    private static string? Filter(IMMDevice device)
    {
        try
        {
            var iid = ComIds.DeviceTopologyIid;
            device.Activate(ref iid, ComIds.ClsCtxAll, 0, out var topology);
            ((IDeviceTopology)topology).GetConnector(0, out var connector);
            connector.GetDeviceIdConnectedTo(out var filter);
            return filter;
        }
        catch (COMException) { return null; }
    }

    internal static bool OneShot(Guid container, bool connect)
    {
        if (container == Guid.Empty) return false;
        var enumerator = Enumerator();
        var accepted = false;
        foreach (var filter in Read(true).Where(e => e.Container == container)
                     .Select(e => e.Filter).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                enumerator.GetDevice(filter, out var device);
                var iid = ComIds.KsControlIid;
                device.Activate(ref iid, ComIds.ClsCtxAll, 0, out var control);
                var property = new KsProperty
                {
                    Set = KsBluetoothAudio.PropertySet,
                    Id = connect ? KsBluetoothAudio.OneShotReconnect : KsBluetoothAudio.OneShotDisconnect,
                    Flags = KsBluetoothAudio.KsPropertyTypeGet
                };
                accepted |= ((IKsControl)control).KsProperty(ref property, (uint)Marshal.SizeOf<KsProperty>(),
                    0, 0, out _) >= 0;
            }
            catch (COMException) { } // Another profile may still accept the request.
        }
        return accepted;
    }

    public static string? Current(bool input, int role)
    {
        try
        {
            Enumerator().GetDefaultAudioEndpoint(input ? EDataFlow.Capture : EDataFlow.Render, role, out var device);
            device.GetId(out var id);
            return id;
        }
        catch (COMException ex) when (ex.HResult == unchecked((int)0x80070490)) { return null; }
    }

    public static void Set(string id, int role)
    {
        var clsid = new Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9");
        var policy = (IPolicyConfig)Activator.CreateInstance(Type.GetTypeFromCLSID(clsid, true)!)!;
        policy.SetDefaultEndpoint(id, role);
    }

    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        void GetMixFormat();
        void GetDeviceFormat();
        void ResetDeviceFormat();
        void SetDeviceFormat();
        void GetProcessingPeriod();
        void SetProcessingPeriod();
        void GetShareMode();
        void SetShareMode();
        void GetPropertyValue();
        void SetPropertyValue();
        void SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role);
    }
}
