using System.Diagnostics;
using System.Net.NetworkInformation;
using LibreHardwareMonitor.Hardware;

namespace PcDeck;

public sealed record PerfSample(
    string T, float? Cpu, float? CpuTemp, float? Ram, float? RamUsed, float? RamTotal,
    float? Gpu, float? GpuTemp, float? VramUsed, float? VramTotal,
    float NetDown, float NetUp, float? Disk, string? CpuTempHint,
    float? Fps, string? FpsApp, string? FpsHint, int? MonitorHz);

/// <summary>Anlık sistem performansı: CPU, RAM, GPU, sıcaklıklar, ağ, disk.</summary>
public sealed class PerfService : IDisposable
{
    bool _init;
    PerformanceCounter? _cpu, _diskIdle;
    List<PerformanceCounter> _gpuCounters = new();
    DateTime _gpuRefresh = DateTime.MinValue;
    Computer? _lhm;
    long _lastRx, _lastTx;
    DateTime _lastNet;

    void Init()
    {
        _init = true;
        Log.Write($"Sensörler: yönetici={Elevation.IsElevated}, PawnIO={_pawnIo}");
        try
        {
            _cpu = new PerformanceCounter("Processor Information", "% Processor Utility", "_Total");
            _cpu.NextValue();
        }
        catch
        {
            try { _cpu = new PerformanceCounter("Processor", "% Processor Time", "_Total"); _cpu.NextValue(); }
            catch (Exception ex) { _cpu = null; Log.Write("CPU sayacı yok: " + ex.Message); }
        }
        try { _diskIdle = new PerformanceCounter("PhysicalDisk", "% Idle Time", "_Total"); _diskIdle.NextValue(); }
        catch (Exception ex) { _diskIdle = null; Log.Write("Disk sayacı yok: " + ex.Message); }
        try
        {
            _lhm = new Computer { IsCpuEnabled = true, IsGpuEnabled = true };
            _lhm.Open();
        }
        catch (Exception ex) { _lhm = null; Log.Write("LibreHardwareMonitor açılamadı: " + ex.Message); }
        (_lastRx, _lastTx) = NetTotals();
        _lastNet = DateTime.UtcNow;
    }

    public PerfSample Sample()
    {
        if (!_init) Init();

        float? cpu = Pct(Safe(() => _cpu?.NextValue()));

        float? ram = null, ramUsed = null, ramTotal = null;
        var m = new Native.MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.MEMORYSTATUSEX>() };
        if (Native.GlobalMemoryStatusEx(ref m))
        {
            ramTotal = (float)(m.ullTotalPhys / 1073741824.0);
            ramUsed = (float)((m.ullTotalPhys - m.ullAvailPhys) / 1073741824.0);
            ram = ramUsed / ramTotal * 100f;
        }

        float? cpuTemp = null, gpu = null, gpuTemp = null, vramUsed = null, vramTotal = null;
        if (_lhm != null)
        {
            try
            {
                foreach (var hw in _lhm.Hardware)
                {
                    hw.Update();
                    foreach (var sub in hw.SubHardware) sub.Update();
                    if (hw.HardwareType == HardwareType.Cpu)
                    {
                        cpuTemp ??= Pick(hw, SensorType.Temperature, "Tctl", "Package", "Tdie", "Core");
                    }
                    else if (hw.HardwareType is HardwareType.GpuAmd or HardwareType.GpuNvidia or HardwareType.GpuIntel)
                    {
                        // Ayrık ekran kartını tercih et (ilk bulunan AMD/NVIDIA).
                        if (gpuTemp != null && hw.HardwareType == HardwareType.GpuIntel) continue;
                        gpuTemp = Pick(hw, SensorType.Temperature, "GPU Core", "Core", "GPU");
                        gpu = Pick(hw, SensorType.Load, "GPU Core", "D3D 3D", "Core");
                        var used = Pick(hw, SensorType.SmallData, "GPU Memory Used", "D3D Dedicated Memory Used");
                        var total = Pick(hw, SensorType.SmallData, "GPU Memory Total");
                        if (used != null) vramUsed = used / 1024f;
                        if (total != null) vramTotal = total / 1024f;
                    }
                }
            }
            catch (Exception ex) { Log.Write("LHM okuma: " + ex.Message); }
        }
        gpu ??= GpuFromCounters();

        float? disk = null;
        var idle = Safe(() => _diskIdle?.NextValue());
        if (idle != null) disk = Math.Clamp(100f - idle.Value, 0f, 100f);

        var (rx, tx) = NetTotals();
        var now = DateTime.UtcNow;
        var secs = Math.Max(0.1, (now - _lastNet).TotalSeconds);
        float down = (float)Math.Max(0, (rx - _lastRx) / secs);
        float up = (float)Math.Max(0, (tx - _lastTx) / secs);
        _lastRx = rx; _lastTx = tx; _lastNet = now;

        CpuTempAvailable = cpuTemp != null;
        FpsService.Reading fps;
        try { fps = _fps.Get(); }
        catch (Exception ex) { Log.Write("FPS: " + ex.Message); fps = new(null, null, "FPS okunamadı", null); }
        return new PerfSample("perf", R(cpu), R(cpuTemp), R(ram), R(ramUsed, 2), R(ramTotal, 1),
            R(Pct(gpu)), R(gpuTemp), R(vramUsed, 2), R(vramTotal, 1), MathF.Round(down), MathF.Round(up), R(disk),
            cpuTemp != null ? null : CpuTempHint,
            R(fps.Fps), fps.App, fps.Hint, fps.Hz);
    }

    public bool? CpuTempAvailable { get; private set; }

    /// <summary>CPU sıcaklığı okunamıyorsa nedeni (telefonda ve tepsi menüsünde gösterilir).</summary>
    public string CpuTempHint =>
        !Elevation.IsElevated ? "Sıcaklık için PcDeck'i yönetici olarak başlatın"
        : !_pawnIo ? "Sıcaklık için PawnIO sürücüsü gerekli"
        : "CPU sıcaklık sensörü okunamadı";

    readonly bool _pawnIo = Elevation.PawnIoInstalled();
    readonly FpsService _fps = new();

    static float? Pick(IHardware hw, SensorType type, params string[] names)
    {
        var sensors = hw.Sensors.Concat(hw.SubHardware.SelectMany(s => s.Sensors))
            .Where(s => s.SensorType == type && s.Value != null && !float.IsNaN(s.Value.Value)).ToList();
        foreach (var n in names)
        {
            var s = sensors.FirstOrDefault(x => x.Name.Contains(n, StringComparison.OrdinalIgnoreCase));
            // Yönetici izni olmadan bazı sensörler 0 döner: bunu "bilinmiyor" say.
            if (s != null && !(type == SensorType.Temperature && s.Value <= 0)) return s.Value;
        }
        return null;
    }

    float? GpuFromCounters()
    {
        try
        {
            if (DateTime.UtcNow - _gpuRefresh > TimeSpan.FromSeconds(10))
            {
                foreach (var c in _gpuCounters) c.Dispose();
                _gpuCounters = new();
                var cat = new PerformanceCounterCategory("GPU Engine");
                foreach (var name in cat.GetInstanceNames().Where(n => n.EndsWith("engtype_3D")))
                {
                    var pc = new PerformanceCounter("GPU Engine", "Utilization Percentage", name);
                    pc.NextValue();
                    _gpuCounters.Add(pc);
                }
                _gpuRefresh = DateTime.UtcNow;
            }
            float sum = 0;
            foreach (var c in _gpuCounters)
            {
                try { sum += c.NextValue(); } catch { }
            }
            return Math.Min(100f, sum);
        }
        catch { return null; }
    }

    static (long rx, long tx) NetTotals()
    {
        long rx = 0, tx = 0;
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up) continue;
                if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                var st = ni.GetIPStatistics();
                rx += st.BytesReceived;
                tx += st.BytesSent;
            }
        }
        catch { }
        return (rx, tx);
    }

    static float? Safe(Func<float?> f)
    {
        try { return f(); } catch { return null; }
    }

    static float? Pct(float? v) => v == null || float.IsNaN(v.Value) ? null : Math.Clamp(v.Value, 0f, 100f);

    static float? R(float? v, int digits = 1) =>
        v == null || float.IsNaN(v.Value) || float.IsInfinity(v.Value) ? null : MathF.Round(v.Value, digits);

    public void Dispose()
    {
        _fps.Dispose();
        try { _lhm?.Close(); } catch { }
        _cpu?.Dispose();
        _diskIdle?.Dispose();
        foreach (var c in _gpuCounters) c.Dispose();
    }
}
