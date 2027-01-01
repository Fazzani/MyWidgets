using System.Runtime.InteropServices;

static class Adapters
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Description
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Name;
        public uint Vendor, Device, Subsystem, Revision;
        public nuint VideoMemory, SystemMemory, SharedMemory;
        public ulong Luid;
    }

    [DllImport("dxgi.dll")]
    static extern int CreateDXGIFactory(in Guid id, out IntPtr factory);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int Enumerate(IntPtr factory, uint index, out IntPtr adapter);

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int Describe(IntPtr adapter, out Description description);

    // Both interfaces inherit the eight IUnknown and IDXGIObject slots.
    static T Method<T>(IntPtr instance, int slot) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * IntPtr.Size));

    public static (string? Intel, string? Nvidia) Find()
    {
        string? intel = null, nvidia = null;
        var id = new Guid("7b7166ec-21c7-44ae-b21a-c9ae321ae369");
        if (CreateDXGIFactory(id, out var factory) < 0) return (null, null);
        try
        {
            var enumerate = Method<Enumerate>(factory, 7);
            for (uint index = 0; enumerate(factory, index, out var adapter) == 0; index++)
            {
                try
                {
                    if (Method<Describe>(adapter, 8)(adapter, out var desc) < 0) continue;
                    var prefix = $"luid_0x{desc.Luid >> 32:X8}_0x{(uint)desc.Luid:X8}_";
                    if (desc.Vendor == 0x8086) intel = prefix;
                    if (desc.Vendor == 0x10DE) nvidia = prefix;
                }
                finally { Marshal.Release(adapter); }
            }
        }
        finally { Marshal.Release(factory); }
        return (intel, nvidia);
    }
}
