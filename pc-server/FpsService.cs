using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;

namespace PcDeck;

/// <summary>
/// Oyun FPS'i: Intel PresentMon (ETW) çıktısını okur ve öndeki pencerenin son 1 saniyedeki
/// kare hızını hesaplar. Oyuna hiçbir şey enjekte edilmez. ETW için yönetici yetkisi gerekir.
/// </summary>
public sealed class FpsService : IDisposable
{
    const string SessionName = "PcDeckFPS";
    const long WindowMs = 1000;

    static string ExePath => Path.Combine(AppContext.BaseDirectory, "tools", "PresentMon.exe");

    readonly object _lock = new();
    readonly Dictionary<int, Queue<(long at, double ms)>> _frames = new();
    readonly Dictionary<int, string> _names = new();
    Process? _pm;
    DateTime _nextStart = DateTime.MinValue;
    int _colApp = -1, _colPid = -1, _colMs = -1;
    bool _disposed;

    public sealed record Reading(float? Fps, string? App, string? Hint, int? Hz);

    public Reading Get()
    {
        int? hz = MonitorHz(GetForegroundWindow());
        var r = GetFps();
        return r with { Hz = hz };
    }

    Reading GetFps()
    {
        if (!Elevation.IsElevated) return new(null, null, "FPS için PcDeck'i yönetici olarak başlatın", null);
        EnsureRunning();
        if (_pm == null || _pm.HasExited) return new(null, null, "FPS ölçümü başlatılamadı", null);

        int fg = ForegroundPid();
        long now = Environment.TickCount64;
        lock (_lock)
        {
            foreach (var p in _frames.Keys.ToList())
            {
                var q = _frames[p];
                while (q.Count > 0 && now - q.Peek().at > WindowMs) q.Dequeue();
                if (q.Count == 0) { _frames.Remove(p); _names.Remove(p); }
            }
            // Öndeki pencere çizim yapan süreçle aynı değilse (bazı oyunlar birden fazla süreç açar),
            // aynı exe adına sahip ve kare üreten süreci kullan.
            int pid = fg;
            if (fg > 0 && !_frames.ContainsKey(fg))
            {
                var fgName = ProcessName(fg);
                if (fgName != null)
                    pid = _frames.Where(kv => string.Equals(_names.GetValueOrDefault(kv.Key), fgName, StringComparison.OrdinalIgnoreCase))
                        .OrderByDescending(kv => kv.Value.Count).Select(kv => kv.Key).FirstOrDefault(fg);
            }
            if (DateTime.UtcNow > _nextDiag)
            {
                _nextDiag = DateTime.UtcNow.AddSeconds(60);
                Log.Write($"FPS tanı: satır={Interlocked.Read(ref _lines)}, süreç={_frames.Count}, ön={fg}/{ProcessName(fg)}, eşleşen={pid}, başlık={_colPid >= 0}");
            }
            if (pid > 0 && _frames.TryGetValue(pid, out var frames) && frames.Count >= 2)
            {
                double avg = frames.Average(f => f.ms);
                var name = _names.GetValueOrDefault(pid, "");
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
                return new((float)Math.Round(1000.0 / avg, 1), name, null, null);
            }
        }
        return new(null, null, "Önde çalışan oyun yok", null);
    }

    void EnsureRunning()
    {
        if (_disposed || (_pm != null && !_pm.HasExited) || DateTime.UtcNow < _nextStart) return;
        _nextStart = DateTime.UtcNow.AddSeconds(15);
        if (!File.Exists(ExePath))
        {
            Log.Write("PresentMon bulunamadı: " + ExePath);
            return;
        }
        KillStale();
        lock (_lock)
        {
            _colApp = _colPid = _colMs = -1;
            _frames.Clear();
            _names.Clear();
        }
        try
        {
            var psi = new ProcessStartInfo(ExePath,
                "--output_stdout --no_console_stats --v1_metrics --no_track_display --no_track_input " +
                $"--no_track_gpu --stop_existing_session --session_name {SessionName} --exclude dwm.exe")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true,
            };
            var p = new Process { StartInfo = psi, EnableRaisingEvents = true };
            p.OutputDataReceived += (_, e) => OnLine(e.Data);
            p.ErrorDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data)) Log.Write("PresentMon: " + e.Data);
            };
            p.Exited += (_, _) => Log.Write("PresentMon kapandı");
            p.Start();
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            _pm = p;
            Log.Write("PresentMon başlatıldı");
        }
        catch (Exception ex) { Log.Write("PresentMon başlatılamadı: " + ex.Message); }
    }

    void OnLine(string? line)
    {
        if (string.IsNullOrEmpty(line)) return;
        // Çıktı UTF-16 gelirse tek baytlık okumada her karakterin arasına \0 düşer: temizle.
        line = line.Replace("\0", "").Trim('\uFEFF', ' ', '\r');
        if (line.Length == 0) return;
        Interlocked.Increment(ref _lines);
        if (_rawLogged < 2)
        {
            _rawLogged++;
            Log.Write("PresentMon çıktı: " + (line.Length > 300 ? line[..300] : line));
        }
        var cols = line.Split(',').Select(c => c.Trim().Trim('"')).ToArray();
        lock (_lock)
        {
            if (_colPid < 0)
            {
                // Başlık satırı: sütunların yerini bul (v1: MsBetweenPresents, v2: FrameTime).
                _colApp = Col(cols, "Application");
                _colPid = Col(cols, "ProcessID");
                _colMs = Col(cols, "MsBetweenPresents");
                if (_colMs < 0) _colMs = Col(cols, "FrameTime");
                if (_colMs < 0) _colMs = Col(cols, "MsBetweenAppStart");
                if (_colPid < 0 || _colMs < 0)
                {
                    _colPid = -1;
                    if (_headerFails++ < 3) Log.Write("PresentMon başlığı tanınmadı");
                    return;
                }
                Log.Write($"PresentMon sütunları okundu (pid={_colPid}, ms={_colMs} '{cols[_colMs]}')");
                return;
            }
            if (cols.Length <= Math.Max(_colPid, _colMs)) return;
            if (!int.TryParse(cols[_colPid], out int pid)) return;
            if (!double.TryParse(cols[_colMs], NumberStyles.Float, CultureInfo.InvariantCulture, out double ms)) return;
            if (ms <= 0 || ms > 1000) return;
            if (!_frames.TryGetValue(pid, out var q)) _frames[pid] = q = new();
            q.Enqueue((Environment.TickCount64, ms));
            if (q.Count > 2000) q.Dequeue();
            if (_colApp >= 0 && _colApp < cols.Length) _names[pid] = cols[_colApp];
        }
    }

    static int Col(string[] cols, string name) =>
        Array.FindIndex(cols, c => string.Equals(c, name, StringComparison.OrdinalIgnoreCase));

    long _lines;
    int _rawLogged, _headerFails;
    DateTime _nextDiag = DateTime.MinValue;

    /// <summary>PcDeck çökerse geride kalan PresentMon kopyalarını temizle.</summary>
    static void KillStale()
    {
        foreach (var p in Process.GetProcessesByName("PresentMon"))
        {
            try
            {
                if (string.Equals(p.MainModule?.FileName, ExePath, StringComparison.OrdinalIgnoreCase))
                    p.Kill();
            }
            catch { }
            finally { p.Dispose(); }
        }
    }

    static string? ProcessName(int pid)
    {
        if (pid <= 0) return null;
        try
        {
            using var p = Process.GetProcessById(pid);
            return p.ProcessName + ".exe";
        }
        catch { return null; }
    }

    static int ForegroundPid()
    {
        var h = GetForegroundWindow();
        if (h == IntPtr.Zero) return 0;
        GetWindowThreadProcessId(h, out uint pid);
        return (int)pid;
    }

    /// <summary>Pencerenin bulunduğu monitörün geçerli yenileme hızı (Hz).</summary>
    static int? MonitorHz(IntPtr hwnd)
    {
        try
        {
            var mon = MonitorFromWindow(hwnd, 1 /* MONITOR_DEFAULTTOPRIMARY */);
            var mi = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (mon == IntPtr.Zero || !GetMonitorInfo(mon, ref mi)) return null;
            var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf<DEVMODE>() };
            if (!EnumDisplaySettings(mi.szDevice, -1 /* ENUM_CURRENT_SETTINGS */, ref dm)) return null;
            return dm.dmDisplayFrequency > 1 ? dm.dmDisplayFrequency : null;
        }
        catch { return null; }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor, rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szDevice;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields;
        public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency;
        public int dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2,
            dmPanningWidth, dmPanningHeight;
    }

    [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFOEX mi);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string device, int mode, ref DEVMODE dm);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);

    public void Dispose()
    {
        _disposed = true;
        try
        {
            if (_pm != null && !_pm.HasExited) _pm.Kill(true);
        }
        catch { }
        _pm?.Dispose();
    }
}
