using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Win32;

namespace PcDeck;

/// <summary>Sistem tepsisi simgesi ve menüsü.</summary>
public sealed class TrayContext : ApplicationContext
{
    readonly AppConfig _cfg;
    readonly DeckHub _hub;
    readonly NotifyIcon _icon;
    readonly WindowsFormsSynchronizationContext _ui;
    readonly PerfService _perf;
    readonly ToolStripMenuItem _addrItem, _pinItem, _clientsItem, _startupItem, _tempItem;

    public TrayContext(AppConfig cfg, DeckHub hub, PerfService perf)
    {
        _cfg = cfg;
        _hub = hub;
        _perf = perf;
        _ui = new WindowsFormsSynchronizationContext();

        _addrItem = new ToolStripMenuItem { Enabled = false };
        _pinItem = new ToolStripMenuItem("", null, (_, _) => ShowInfo());
        _clientsItem = new ToolStripMenuItem { Enabled = false };
        _tempItem = new ToolStripMenuItem { Enabled = false };
        _startupItem = new ToolStripMenuItem("Windows ile başlat", null, (_, _) => ToggleStartup())
        {
            Checked = Startup.IsEnabled()
        };

        var menu = new ContextMenuStrip();
        var title = "PcDeck" + (Elevation.IsElevated ? "  (yönetici)" : "");
        menu.Items.Add(new ToolStripMenuItem(title) { Enabled = false, Font = new Font(menu.Font, FontStyle.Bold) });
        menu.Items.Add(_addrItem);
        menu.Items.Add(_pinItem);
        menu.Items.Add(_clientsItem);
        menu.Items.Add(_tempItem);
        menu.Items.Add(new ToolStripSeparator());
        if (!Elevation.IsElevated)
        {
            menu.Items.Add(new ToolStripMenuItem("Yönetici olarak yeniden başlat (CPU sıcaklığı için)", null,
                (_, _) => RestartAsAdmin()));
        }
        menu.Items.Add(_startupItem);
        menu.Opening += (_, _) => UpdateTexts();
        menu.Items.Add(new ToolStripMenuItem("Eşleşmeleri sıfırla (yeni PIN)", null, (_, _) => ResetPairing()));
        menu.Items.Add(new ToolStripMenuItem("Veri klasörünü aç", null,
            (_, _) => Process.Start("explorer.exe", AppConfig.DataDir)));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Çıkış", null, (_, _) => ExitThread()));

        _icon = new NotifyIcon
        {
            Icon = TrayIcon.Create(),
            Text = "PcDeck",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _icon.DoubleClick += (_, _) => ShowInfo();

        _hub.PairingRequested += name => _ui.Post(_ =>
            _icon.ShowBalloonTip(15000, "PcDeck eşleştirme",
                $"{name} bağlanmak istiyor.\nTelefona bu PIN'i girin: {_cfg.Pin}", ToolTipIcon.Info), null);
        _hub.ClientsChanged += () => _ui.Post(_ => UpdateTexts(), null);
        _hub.PairingLocked += (ip, lockFor, _) => _ui.Post(_ =>
        {
            UpdateTexts();
            _icon.ShowBalloonTip(15000, "PcDeck: eşleştirme kilitlendi",
                $"{ip} adresinden çok sayıda hatalı PIN denendi.\n" +
                $"Eşleştirme {Math.Ceiling(lockFor.TotalMinutes)} dakika kilitlendi ve PIN yenilendi.",
                ToolTipIcon.Warning);
        }, null);
        _hub.ApprovePairing = (name, ip) =>
        {
            var tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            _ui.Post(_ =>
            {
                try { tcs.TrySetResult(PairingApproval.Ask(name, ip)); }
                catch (Exception ex) { tcs.TrySetException(ex); }
            }, null);
            return tcs.Task;
        };

        UpdateTexts();
        _icon.ShowBalloonTip(5000, "PcDeck çalışıyor",
            $"Telefondan bağlanabilirsiniz.\nEşleştirme PIN'i: {_cfg.Pin}", ToolTipIcon.Info);
    }

    void UpdateTexts()
    {
        _addrItem.Text = "Adres: " + string.Join(", ", LocalIps().Select(ip => $"{ip}:{_cfg.Port}"));
        _pinItem.Text = $"Eşleştirme PIN'i: {_cfg.Pin}";
        var devices = _hub.ConnectedDevices;
        _clientsItem.Text = devices.Count == 0 ? "Bağlı cihaz yok" : "Bağlı: " + string.Join(", ", devices);
        _tempItem.Text = _perf.CpuTempAvailable == true ? "CPU sıcaklığı: okunuyor" : _perf.CpuTempHint;
        _startupItem.Checked = Startup.IsEnabled();
        var tip = $"PcDeck — {devices.Count} cihaz bağlı";
        _icon.Text = tip.Length > 63 ? tip[..63] : tip;
    }

    void ShowInfo()
    {
        var devices = _hub.ConnectedDevices;
        MessageBox.Show(
            $"Eşleştirme PIN'i: {_cfg.Pin}\n\n" +
            $"Adres: {string.Join(", ", LocalIps())}  (port {_cfg.Port})\n\n" +
            $"Bağlı cihazlar: {(devices.Count == 0 ? "yok" : string.Join(", ", devices))}",
            "PcDeck", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    void ToggleStartup()
    {
        try
        {
            Startup.Set(!Startup.IsEnabled());
            _startupItem.Checked = Startup.IsEnabled();
            if (_startupItem.Checked && Elevation.IsElevated)
                _icon.ShowBalloonTip(5000, "PcDeck",
                    "Oturum açtığınızda PcDeck yönetici olarak (UAC sormadan) başlayacak.", ToolTipIcon.Info);
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "PcDeck"); }
    }

    /// <summary>Başka bir iş parçacığından güvenle kapatma.</summary>
    public void RequestExit() => _ui.Post(_ => ExitThread(), null);

    void RestartAsAdmin()
    {
        if (!Elevation.RestartAsAdmin()) return; // UAC'de iptal edildi: olduğu gibi devam et
        Log.Write("Yönetici olarak yeniden başlatılıyor");
        ExitThread();
    }

    void ResetPairing()
    {
        var r = MessageBox.Show("Tüm eşleşmiş cihazların bağlantısı kesilecek ve yeni bir PIN oluşturulacak. Devam edilsin mi?",
            "PcDeck", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (r != DialogResult.Yes) return;
        _cfg.ResetPairing();
        _hub.DisconnectAll();
        UpdateTexts();
        ShowInfo();
    }

    static IEnumerable<string> LocalIps()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up
                            && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                .Select(a => a.Address.ToString())
                .Where(ip => !ip.StartsWith("169.254."))
                .Distinct()
                .ToList();
        }
        catch { return Array.Empty<string>(); }
    }

    protected override void ExitThreadCore()
    {
        _icon.Visible = false;
        _icon.Dispose();
        base.ExitThreadCore();
    }
}

/// <summary>
/// Oturum açılışında başlatma. Standart modda HKCU\...\Run kaydı; yönetici modunda
/// "en yüksek yetkiyle" çalışan bir zamanlanmış görev (UAC sormadan yönetici olarak başlar).
/// </summary>
static class Startup
{
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name = "PcDeck";

    public static bool IsEnabled() => RunKeyExists() || TaskExists();

    static bool RunKeyExists()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey);
        return k?.GetValue(Name) is string;
    }

    static bool TaskExists() => Schtasks($"/Query /TN \"{Name}\"") == 0;

    public static void Set(bool on)
    {
        if (Elevation.IsElevated)
        {
            SetRunKey(false);
            if (on) CreateTask();
            else if (TaskExists() && Schtasks($"/Delete /F /TN \"{Name}\"") != 0)
                throw new InvalidOperationException("Zamanlanmış görev silinemedi.");
        }
        else
        {
            if (!on && TaskExists())
                throw new InvalidOperationException(
                    "PcDeck yönetici olarak başlayacak şekilde ayarlı. Kapatmak için önce yönetici olarak yeniden başlatın.");
            SetRunKey(on);
        }
    }

    static void SetRunKey(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) k.SetValue(Name, $"\"{Environment.ProcessPath}\"");
        else k.DeleteValue(Name, false);
    }

    static void CreateTask()
    {
        var user = System.Security.SecurityElement.Escape(System.Security.Principal.WindowsIdentity.GetCurrent().Name);
        var exe = System.Security.SecurityElement.Escape(Environment.ProcessPath!);
        // XML ile oluştur: varsayılan 72 saatlik çalışma limiti ve pil kısıtları kapalı olsun.
        var xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>PcDeck telefon kontrol paneli sunucusu</Description></RegistrationInfo>
              <Triggers>
                <LogonTrigger><Enabled>true</Enabled><UserId>{user}</UserId><Delay>PT5S</Delay></LogonTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{user}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>7</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec><Command>{exe}</Command></Exec>
              </Actions>
            </Task>
            """;
        var file = Path.Combine(Path.GetTempPath(), "pcdeck-task.xml");
        File.WriteAllText(file, xml, System.Text.Encoding.Unicode);
        try
        {
            if (Schtasks($"/Create /F /TN \"{Name}\" /XML \"{file}\"") != 0)
                throw new InvalidOperationException("Zamanlanmış görev oluşturulamadı.");
        }
        finally { File.Delete(file); }
    }

    static int Schtasks(string args)
    {
        using var p = Process.Start(new ProcessStartInfo("schtasks.exe", args)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        p.StandardOutput.ReadToEnd();
        p.StandardError.ReadToEnd();
        p.WaitForExit(10000);
        return p.ExitCode;
    }
}

static class TrayIcon
{
    public static Icon Create()
    {
        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var bg = new SolidBrush(Color.FromArgb(124, 92, 255));
            using (var path = Rounded(new Rectangle(1, 1, 30, 30), 8)) g.FillPath(bg, path);
            using var w = new SolidBrush(Color.White);
            for (int i = 0; i < 2; i++)
                for (int j = 0; j < 2; j++)
                    using (var p = Rounded(new Rectangle(7 + i * 10, 7 + j * 10, 8, 8), 2)) g.FillPath(w, p);
        }
        return Icon.FromHandle(bmp.GetHicon());
    }

    static GraphicsPath Rounded(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        int d = radius * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
