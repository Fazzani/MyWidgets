using System.Runtime.InteropServices;

record Disk(double Free, double Total)
{
    public double FreePercent => 100 * Free / Total;
}

record Machine(Disk? C, Disk? D, int? Ram, double? Cpu, double? Intel, double? Nvidia)
{
    static Disk? ReadDisk(string drive)
    {
        try
        {
            var disk = new DriveInfo(drive);
            if (disk.IsReady && disk.TotalSize > 0)
                return new Disk(disk.AvailableFreeSpace, disk.TotalSize);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return null;
    }

    public static double? Peak(IEnumerable<(string Name, double Load)> samples)
    {
        var engines = new Dictionary<string, double>();
        foreach (var (name, load) in samples)
        {
            int index = name.IndexOf("luid_", StringComparison.Ordinal);
            if (index < 0 || !double.IsFinite(load) || load < 0) continue;
            string engine = name[index..];
            engines[engine] = engines.GetValueOrDefault(engine) + load;
        }
        return engines.Count == 0 ? null : Math.Min(100, engines.Values.Max());
    }

    public static double? AdapterLoad(IEnumerable<(string Name, double Load)> samples, string? prefix)
    {
        if (prefix == null) return null;
        return Peak(samples.Where(s => s.Name.Contains(prefix, StringComparison.OrdinalIgnoreCase)));
    }

    public static Machine Capture()
    {
        double? cpu = null;
        double? intel = null, nvidia = null;
        try
        {
            dynamic locator = Activator.CreateInstance(Type.GetTypeFromProgID("WbemScripting.SWbemLocator", true)!)!;
            dynamic service = locator.ConnectServer(".", @"root\cimv2");
            foreach (dynamic row in service.ExecQuery("SELECT PercentProcessorTime FROM Win32_PerfFormattedData_PerfOS_Processor WHERE Name='_Total'"))
                cpu = Convert.ToDouble(row.Properties_.Item("PercentProcessorTime").Value);
            var engines = new List<(string, double)>();
            foreach (dynamic row in service.ExecQuery("SELECT * FROM Win32_PerfFormattedData_GPUPerformanceCounters_GPUEngine"))
            {
                object? load = row.Properties_.Item("UtilizationPercentage").Value;
                if (load != null)
                    engines.Add(((string)row.Properties_.Item("Name").Value, Convert.ToDouble(load)));
            }
            var adapters = Adapters.Find();
            intel = AdapterLoad(engines, adapters.Intel);
            nvidia = AdapterLoad(engines, adapters.Nvidia);
        }
        catch (COMException) { }
        var memory = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        int? ram = GlobalMemoryStatusEx(ref memory) ? (int)memory.Load : null;
        return new(ReadDisk("C"), ReadDisk("D"), ram, cpu, intel, nvidia);
    }

    [StructLayout(LayoutKind.Sequential, Size = 64)]
    struct MemoryStatus
    {
        public uint Length;
        public uint Load;
    }

    [DllImport("kernel32.dll")]
    static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
}
