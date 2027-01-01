using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

static class TunnelLifetime
{
    [StructLayout(LayoutKind.Sequential, Size = 144)]
    struct ExtendedLimits
    {
        public long PerProcessTime, PerJobTime;
        public uint Flags;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern SafeFileHandle CreateJobObject(IntPtr attributes, string? name);

    [DllImport("kernel32.dll")]
    static extern bool SetInformationJobObject(SafeFileHandle job, int kind, ref ExtendedLimits limits, int size);

    [DllImport("kernel32.dll")]
    static extern bool AssignProcessToJobObject(SafeFileHandle job, SafeProcessHandle child);

    public static SafeFileHandle Bind(Process child)
    {
        var job = CreateJobObject(IntPtr.Zero, null);
        var limits = new ExtendedLimits { Flags = 0x2000 }; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
        if (!job.IsInvalid && SetInformationJobObject(job, 9, ref limits, Marshal.SizeOf<ExtendedLimits>()) &&
            AssignProcessToJobObject(job, child.SafeHandle)) return job;
        job.Dispose();
        throw new InvalidOperationException("Tunnel lifetime could not be bound to the widget.");
    }
}
