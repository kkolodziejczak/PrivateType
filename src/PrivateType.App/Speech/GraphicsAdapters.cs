using System.Runtime.InteropServices;

namespace PrivateType.App.Speech;

// A graphics adapter Windows reports. Integrated graphics share the computer's memory and have little
// or none of their own, which is how the speech engine tells them apart and why Automatic skips them.
internal sealed record GraphicsAdapter(string Name, bool IsIntegrated);

// Lists the hardware graphics adapters through DXGI, the same list the speech engine chooses from.
internal static class GraphicsAdapters
{
    // Less dedicated memory than this means integrated graphics.
    private const ulong IntegratedBelowBytes = 512UL * 1024 * 1024;
    private const uint SoftwareAdapterFlag = 2;
    private const int NotFound = unchecked((int)0x887A0002);

    // Empty when DXGI is unavailable; the processor is always there.
    public static IReadOnlyList<GraphicsAdapter> List()
    {
        try
        {
            var factoryId = typeof(IDxgiFactory1).GUID;
            if (CreateDXGIFactory1(ref factoryId, out var factory) < 0)
                return [];
            try
            {
                return ListHardware(factory);
            }
            finally
            {
                Marshal.ReleaseComObject(factory);
            }
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or COMException or InvalidCastException)
        {
            return [];
        }
    }

    private static List<GraphicsAdapter> ListHardware(IDxgiFactory1 factory)
    {
        var adapters = new List<GraphicsAdapter>();
        for (uint index = 0; factory.EnumAdapters1(index, out var adapter) != NotFound; index++)
        {
            try
            {
                if (Describe(adapter) is { } found && !adapters.Any(known => known.Name == found.Name))
                    adapters.Add(found);
            }
            finally
            {
                Marshal.ReleaseComObject(adapter);
            }
        }
        return adapters;
    }

    // Null for a software adapter, an unnamed one, or one that can't be described.
    private static GraphicsAdapter? Describe(IDxgiAdapter1 adapter) =>
        adapter.GetDesc1(out var description) >= 0
        && (description.Flags & SoftwareAdapterFlag) == 0
        && description.Description.Trim() is { Length: > 0 } name
            ? new GraphicsAdapter(name, description.DedicatedVideoMemory < IntegratedBelowBytes)
            : null;

    [DllImport("dxgi.dll")]
    private static extern int CreateDXGIFactory1(ref Guid interfaceId, [MarshalAs(UnmanagedType.Interface)] out IDxgiFactory1 factory);

    // Only the methods called are typed; the others hold their place in the interface's method table.
    [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDxgiFactory1
    {
        void SetPrivateData();
        void SetPrivateDataInterface();
        void GetPrivateData();
        void GetParent();
        void EnumAdapters();
        void MakeWindowAssociation();
        void GetWindowAssociation();
        void CreateSwapChain();
        void CreateSoftwareAdapter();
        [PreserveSig]
        int EnumAdapters1(uint index, out IDxgiAdapter1 adapter);
    }

    [ComImport, Guid("29038f61-3839-4626-91fd-086879011a05"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDxgiAdapter1
    {
        void SetPrivateData();
        void SetPrivateDataInterface();
        void GetPrivateData();
        void GetParent();
        void EnumOutputs();
        void GetDesc();
        void CheckInterfaceSupport();
        [PreserveSig]
        int GetDesc1(out AdapterDescription description);
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct AdapterDescription
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
        public uint VendorId;
        public uint DeviceId;
        public uint SubSysId;
        public uint Revision;
        public nuint DedicatedVideoMemory;
        public nuint DedicatedSystemMemory;
        public nuint SharedSystemMemory;
        public uint AdapterLuidLow;
        public int AdapterLuidHigh;
        public uint Flags;
    }
}
