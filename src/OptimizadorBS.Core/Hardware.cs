using System.Management;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace OptimizadorBS.Core;

internal sealed partial class WindowsHardware(IRegistry registry) : IHardwareProbe
{
    public HardwareInfo Read()
    {
        var name = "";
        int physical = 0, clock = 0;
        foreach (var cpu in Query("SELECT Name, NumberOfCores, MaxClockSpeed FROM Win32_Processor"))
        {
            name = (cpu["Name"] as string)?.Trim() ?? name;
            physical += Convert.ToInt32(cpu["NumberOfCores"] ?? 0);
            clock = Math.Max(clock, Convert.ToInt32(cpu["MaxClockSpeed"] ?? 0));
        }
        var gpus = Query("SELECT Name FROM Win32_VideoController").Select(g => g["Name"] as string)
            .Where(g => !string.IsNullOrWhiteSpace(g)).Select(g => g!).ToList();
        var hypervisor = Query("SELECT HypervisorPresent FROM Win32_ComputerSystem").Any(c => c["HypervisorPresent"] is true);
        var memory = Memory();
        var onBattery = GetSystemPowerStatus(out var power) && power.AcLineStatus == 0;
        var integrity = registry.GetValue(RegistryHive.LocalMachine, RegistryView.Registry64,
            @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled") is 1;
        return new(name, physical, Environment.ProcessorCount, clock, (int)(memory.TotalPhysical >> 20), gpus,
            gpus.Any(IsDedicatedGpu), RefreshRate(), onBattery, integrity, hypervisor);
    }

    public int AvailableRamMb() => (int)(Memory().AvailablePhysical >> 20);

    [GeneratedRegex(@"(NVIDIA.*(GeForce|RTX|GTX|Quadro))|Radeon\s*(\(TM\)\s*)?(RX|Pro)\b|Intel.*\bArc\b(?!\s*(\(TM\)\s*)?Graphics)", RegexOptions.IgnoreCase)]
    private static partial Regex Dedicated();

    internal static bool IsDedicatedGpu(string name) => Dedicated().IsMatch(name);

    /// <summary>Carga un núcleo ~1,5 s y devuelve la frecuencia mediana del núcleo más rápido.</summary>
    public static int MeasureMhz(int maxClockMhz, CancellationToken ct)
    {
        if (maxClockMhz <= 0) return 0;
        var stop = false;
        ulong sink = 0;
        var load = new Thread(() =>
        {
            ulong x = 0x9E3779B97F4A7C15;
            while (!Volatile.Read(ref stop))
                for (var i = 0; i < 100_000; i++) { x ^= x << 13; x ^= x >> 7; x ^= x << 17; }
            sink = x;
        }) { IsBackground = true };
        var samples = new List<int>();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        load.Start();
        try
        {
            ct.WaitHandle.WaitOne(500);
            do
            {
                ct.ThrowIfCancellationRequested();
                var best = Query("SELECT Name, PercentProcessorPerformance FROM Win32_PerfFormattedData_Counters_ProcessorInformation")
                    .Where(r => r["Name"] is string n && CoreName().IsMatch(n))
                    .Select(r => Convert.ToInt32(r["PercentProcessorPerformance"] ?? 0))
                    .DefaultIfEmpty(0).Max();
                if (best > 0) samples.Add((int)((long)best * maxClockMhz / 100));
                ct.WaitHandle.WaitOne(150);
            } while (watch.ElapsedMilliseconds < 1500);
        }
        finally
        {
            Volatile.Write(ref stop, true);
            load.Join();
        }
        GC.KeepAlive(sink);
        samples.Sort();
        return samples.Count == 0 ? 0 : samples[samples.Count / 2];
    }

    [GeneratedRegex(@"^\d+,\d+$")]
    private static partial Regex CoreName();

    private static List<Dictionary<string, object?>> Query(string query)
    {
        try
        {
            using var searcher = new ManagementObjectSearcher(query);
            using var results = searcher.Get();
            var rows = new List<Dictionary<string, object?>>();
            foreach (var item in results)
                using (item)
                    rows.Add(item.Properties.Cast<PropertyData>().ToDictionary(p => p.Name, p => (object?)p.Value));
            return rows;
        }
        catch (Exception e) when (e is ManagementException or COMException or UnauthorizedAccessException) { return []; }
    }

    private static MemoryStatus Memory()
    {
        var status = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() };
        return GlobalMemoryStatusEx(ref status) ? status : default;
    }

    private static int RefreshRate()
    {
        // DEVMODEW ocupa 220 bytes: dmSize en el byte 68 y dmDisplayFrequency en el 184.
        var mode = new byte[220];
        BitConverter.TryWriteBytes(mode.AsSpan(68), (ushort)mode.Length);
        return EnumDisplaySettings(null, -1 /* modo actual */, mode) && BitConverter.ToInt32(mode, 184) is > 1 and var hz ? hz : 60;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatus
    {
        public uint Length, Load;
        public ulong TotalPhysical, AvailablePhysical, TotalPageFile, AvailablePageFile, TotalVirtual, AvailableVirtual, Extended;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PowerStatus
    {
        public byte AcLineStatus, BatteryFlag, BatteryPercent, Reserved;
        public uint BatteryLifeTime, BatteryFullLifeTime;
    }

    [DllImport("kernel32.dll")]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

    [DllImport("kernel32.dll")]
    private static extern bool GetSystemPowerStatus(out PowerStatus status);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "EnumDisplaySettingsW")]
    private static extern bool EnumDisplaySettings(string? device, int mode, [In, Out] byte[] devMode);
}
