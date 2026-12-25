using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace PcDeck;

/// <param name="Icon">İkonun alınacağı yol (null ise Target).</param>
/// <param name="Game">Steam / Epic oyunu: listede en üstte gösterilir.</param>
public sealed record AppEntry(string Name, string Target, string? Icon = null, bool Game = false);

/// <summary>
/// Kısayolları çalıştırır ve bilgisayardaki programları listeler:
/// Başlat menüsü + masaüstü kısayolları, Steam ve Epic oyunları, Microsoft Store uygulamaları.
/// </summary>
public static class ShortcutService
{
    public const string AppsFolderPrefix = @"shell:AppsFolder\";

    static List<AppEntry>? _apps;
    static DateTime _appsAt;
    static readonly object _scanLock = new();

    /// <summary>Adında bunlardan biri geçen kısayollar atlanır.</summary>
    static readonly string[] Skip =
    {
        "uninstall", "kaldır", "readme", "release notes", "help", "yardım", "documentation",
        "website", "web site", "license", "lisans", "manual", "changelog", "support center",
        "localization reference", "skin format reference", "(online)", "benchmark", "device selector",
        "kılavuz", "guide", "dil tercihleri", "language preferences", "(x86)", "setup",
        "bug report", "install manager",
    };

    /// <summary>Tam adı bunlardan biri olan girdiler atlanır (Windows araçları, yardımcı programlar).</summary>
    static readonly HashSet<string> SkipExact = new(StringComparer.CurrentCultureIgnoreCase)
    {
        "Administrative Tools", "Windows Tools", "Windows Araçları", "Run", "Çalıştır", "Character Map",
        "Steps Recorder", "Windows Media Player Legacy", "Desktop Overlay Host", "Samples",
        "Başlarken", "Get Started", "Tıklayarak Yap", "Click to Do", "Windows Yedekleme", "Windows Backup",
        "Riot İstemcisi", "Riot Client",
    };

    /// <summary>Bu klasörlerin içindeki kısayollar atlanır.</summary>
    static readonly string[] SkipFolders =
    {
        "Administrative Tools", "Windows Tools", "Accessibility", "Erişilebilirlik", "SDK",
        "Microsoft Office Araçları", "Microsoft Office Tools", "Maintenance",
    };

    static bool IsNoise(string name) =>
        SkipExact.Contains(name) || Skip.Any(name.ToLowerInvariant().Contains);

    static readonly Regex InstallerExe = new(@"unins|uninst|setup|install|update|helper|crash|report",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static void Run(Shortcut s)
    {
        switch (s.Kind)
        {
            case "app":
            case "url":
                Native.AllowSetForegroundWindow(Native.ASFW_ANY);
                if (s.Target.StartsWith(AppsFolderPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    // Microsoft Store uygulaması
                    Process.Start(new ProcessStartInfo("explorer.exe", s.Target) { UseShellExecute = true });
                    break;
                }
                Process.Start(new ProcessStartInfo(s.Target)
                {
                    UseShellExecute = true,
                    Arguments = s.Args ?? "",
                });
                break;
            case "keys":
                InputSender.SendCombo(s.Target);
                break;
            default:
                throw new InvalidOperationException("Bilinmeyen kısayol türü: " + s.Kind);
        }
    }

    /// <summary>Hedef çalıştırılabilir mi (dosya, klasör, steam://, shell:AppsFolder…)?</summary>
    public static bool IsValidAppTarget(string target) =>
        File.Exists(target) || Directory.Exists(target)
        || target.StartsWith(AppsFolderPrefix, StringComparison.OrdinalIgnoreCase)
        || Regex.IsMatch(target, @"^[a-z][a-z0-9+.\-]*://", RegexOptions.IgnoreCase);

    /// <summary>Listedeki bir hedefin ikon yolu (oyunlar ve Store uygulamaları için hedeften farklıdır).</summary>
    public static string? IconFor(string target) =>
        ScanApps().FirstOrDefault(a => string.Equals(a.Target, target, StringComparison.OrdinalIgnoreCase))?.Icon;

    public static List<AppEntry> ScanApps()
    {
        lock (_scanLock)
        {
            if (_apps != null && DateTime.UtcNow - _appsAt < TimeSpan.FromMinutes(2)) return _apps;
            var sw = Stopwatch.StartNew();
            var byName = new Dictionary<string, AppEntry>(StringComparer.CurrentCultureIgnoreCase);
            var norm = new HashSet<string>();

            void Add(AppEntry e)
            {
                var n = Normalize(e.Name);
                if (n.Length == 0 || norm.Contains(n)) return;
                if (!byName.TryAdd(e.Name, e)) return;
                norm.Add(n);
            }

            // Önce oyunlar: aynı ada sahip Başlat menüsü kısayolu varsa oyun girdisi kazansın.
            Safe("Steam", () => { foreach (var e in ScanSteam()) Add(e); });
            Safe("Epic", () => { foreach (var e in ScanEpic()) Add(e); });
            Safe("Başlat menüsü", () => { foreach (var e in ScanStartMenu()) Add(e); });
            Safe("Store", () => { foreach (var e in ScanStoreApps()) Add(e); });

            _apps = byName.Values
                .OrderBy(a => a.Game ? 0 : 1)
                .ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            _appsAt = DateTime.UtcNow;
            Log.Write($"Uygulama taraması: {_apps.Count} öğe ({_apps.Count(a => a.Game)} oyun), {sw.ElapsedMilliseconds} ms");
            // Tanı için: bulunan listenin tamamı data\apps.txt'ye yazılır.
            try
            {
                File.WriteAllLines(Path.Combine(AppContext.BaseDirectory, "data", "apps.txt"),
                    _apps.Select(a => $"{a.Name}\t{a.Target}"));
            }
            catch { }
            return _apps;
        }
    }

    static void Safe(string what, Action a)
    {
        try { a(); }
        catch (Exception ex) { Log.Write($"{what} taranamadı: {ex.Message}"); }
    }

    /// <summary>"MSI Afterburner 4.6.6" ile "MSI Afterburner" aynı sayılsın.</summary>
    static string Normalize(string name)
    {
        var s = name.ToLowerInvariant();
        s = Regex.Replace(s, @"\((x64|x86|64[- ]bit|32[- ]bit)\)|\b(x64|x86|64[- ]bit|32[- ]bit)\b", " ");
        s = Regex.Replace(s, @"\bv?\d+(\.\d+)+\b", " ");
        s = Regex.Replace(s, @"[^\p{L}\p{N}]+", " ");
        return s.Trim();
    }

    // ------------------------------------------------------------------ Başlat menüsü

    static IEnumerable<AppEntry> ScanStartMenu()
    {
        // Başlat menüsü alt klasörleriyle; masaüstünde yalnızca en üst düzey
        // (masaüstündeki klasörlerin içindeki bağlantılar program değildir).
        var dirs = new (string? path, bool recurse)[]
        {
            (Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu), true),
            (Environment.GetFolderPath(Environment.SpecialFolder.StartMenu), true),
            (Environment.GetFolderPath(Environment.SpecialFolder.Desktop), false),
            (Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), false),
        };
        foreach (var (dir, recurse) in dirs)
        {
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
            List<string> files;
            try
            {
                files = Directory.EnumerateFiles(dir, "*.*", new EnumerationOptions
                {
                    RecurseSubdirectories = recurse,
                    IgnoreInaccessible = true,
                }).Where(f => f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase)
                              || f.EndsWith(".url", StringComparison.OrdinalIgnoreCase)).ToList();
            }
            catch { continue; }

            foreach (var f in files)
            {
                var name = Path.GetFileNameWithoutExtension(f);
                if (IsNoise(name)) continue;
                var folders = Path.GetRelativePath(dir, Path.GetDirectoryName(f) ?? dir)
                    .Split(Path.DirectorySeparatorChar);
                if (folders.Any(p => SkipFolders.Contains(p, StringComparer.OrdinalIgnoreCase))) continue;
                yield return new AppEntry(name, f);
            }
        }
    }

    // ------------------------------------------------------------------ Steam

    static readonly HashSet<string> SteamTools = new() { "228980" /* Steamworks Common Redistributables */ };

    static IEnumerable<AppEntry> ScanSteam()
    {
        var steam = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string
                    ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string;
        if (string.IsNullOrEmpty(steam)) yield break;
        steam = Path.GetFullPath(steam.Replace('/', '\\'));

        var libs = new List<string> { steam };
        var vdf = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
        {
            foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"(.+?)\""))
                libs.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
        }

        var seen = new HashSet<string>();
        foreach (var lib in libs.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var apps = Path.Combine(lib, "steamapps");
            if (!Directory.Exists(apps)) continue;
            foreach (var acf in Directory.EnumerateFiles(apps, "appmanifest_*.acf"))
            {
                string text;
                try { text = File.ReadAllText(acf); } catch { continue; }
                var id = Regex.Match(text, "\"appid\"\\s+\"(\\d+)\"").Groups[1].Value;
                var name = Regex.Match(text, "\"name\"\\s+\"(.+?)\"").Groups[1].Value;
                var dir = Regex.Match(text, "\"installdir\"\\s+\"(.+?)\"").Groups[1].Value;
                if (id.Length == 0 || name.Length == 0 || SteamTools.Contains(id) || !seen.Add(id)) continue;
                if (Regex.IsMatch(name, @"redistributable|proton|steam linux runtime|steamworks", RegexOptions.IgnoreCase)) continue;
                var icon = SteamIcon(id, Path.Combine(apps, "common", dir));
                yield return new AppEntry(name, "steam://rungameid/" + id, icon, Game: true);
            }
        }
    }

    static string? SteamIcon(string appId, string installDir)
    {
        // Steam her oyun için kaldırma kaydına bir .ico yazar.
        foreach (var root in new[] { @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall" })
        {
            using var k = Registry.LocalMachine.OpenSubKey($@"{root}\Steam App {appId}");
            var icon = CleanIconPath(k?.GetValue("DisplayIcon") as string);
            if (icon != null) return icon;
        }
        return LargestExe(installDir);
    }

    // ------------------------------------------------------------------ Epic

    static IEnumerable<AppEntry> ScanEpic()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "Epic", "EpicGamesLauncher", "Data", "Manifests");
        if (!Directory.Exists(dir)) yield break;
        foreach (var f in Directory.EnumerateFiles(dir, "*.item"))
        {
            AppEntry? e = null;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(f));
                var r = doc.RootElement;
                string S(string n) => r.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() ?? "" : "";
                bool incomplete = r.TryGetProperty("bIsIncompleteInstall", out var inc) && inc.ValueKind == JsonValueKind.True;
                var name = S("DisplayName");
                if (!incomplete && name.Length > 0 && S("AppName").Length > 0)
                {
                    var target = "com.epicgames.launcher://apps/" +
                                 Uri.EscapeDataString($"{S("CatalogNamespace")}:{S("CatalogItemId")}:{S("AppName")}") +
                                 "?action=launch&silent=true";
                    var exe = Path.Combine(S("InstallLocation"), S("LaunchExecutable"));
                    e = new AppEntry(name, target, File.Exists(exe) ? exe : null, Game: true);
                }
            }
            catch { }
            if (e != null) yield return e;
        }
    }

    // ------------------------------------------------------------------ yardımcılar

    static string? CleanIconPath(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        var s = raw.Trim();
        var comma = s.LastIndexOf(',');
        if (comma > 2 && int.TryParse(s[(comma + 1)..].Trim(), out _)) s = s[..comma];
        s = Environment.ExpandEnvironmentVariables(s.Trim().Trim('"'));
        return File.Exists(s) ? s : null;
    }

    /// <summary>Kurulum klasöründeki (en fazla bir alt seviye) en büyük, yükleyici olmayan exe.</summary>
    static string? LargestExe(string? dir)
    {
        if (string.IsNullOrWhiteSpace(dir)) return null;
        dir = dir.Trim().Trim('"');
        if (!Directory.Exists(dir)) return null;
        try
        {
            return Directory.EnumerateFiles(dir, "*.exe", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 1, IgnoreInaccessible = true })
                .Where(f => !InstallerExe.IsMatch(Path.GetFileName(f)))
                .OrderByDescending(f => new FileInfo(f).Length)
                .FirstOrDefault();
        }
        catch { return null; }
    }

    // ------------------------------------------------------------------ Microsoft Store uygulamaları

    static IEnumerable<AppEntry> ScanStoreApps()
    {
        var result = new List<AppEntry>();
        // Shell COM nesneleri STA iş parçacığı ister.
        var t = new Thread(() =>
        {
            try
            {
                var type = Type.GetTypeFromProgID("Shell.Application");
                if (type == null) return;
                dynamic shell = Activator.CreateInstance(type)!;
                dynamic folder = shell.NameSpace("shell:AppsFolder");
                foreach (dynamic item in folder.Items())
                {
                    string name = item.Name;
                    string id = item.Path;
                    // Store uygulamalarının kimliği "Paket_yayıncı!Uygulama" biçimindedir.
                    if (string.IsNullOrEmpty(name) || !id.Contains('!') || id.Contains('\\')) continue;
                    if (IsNoise(name)) continue;
                    var target = AppsFolderPrefix + id;
                    lock (result) result.Add(new AppEntry(name, target, target));
                }
            }
            catch (Exception ex) { Log.Write("Store uygulamaları okunamadı: " + ex.Message); }
        });
        t.SetApartmentState(ApartmentState.STA);
        t.IsBackground = true;
        t.Start();
        t.Join(TimeSpan.FromSeconds(10));
        lock (result) return result.ToList();
    }
}
