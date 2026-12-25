using System.Security.Cryptography;
using System.Text.Json;

namespace PcDeck;

public sealed class Shortcut
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "";
    /// <summary>app | url | keys</summary>
    public string Kind { get; set; } = "app";
    public string Target { get; set; } = "";
    public string Args { get; set; } = "";
    /// <summary>İkon yolu; boşsa Target kullanılır (oyunlar ve Store uygulamaları için farklıdır).</summary>
    public string? Icon { get; set; }
}

public sealed class AppConfig
{
    public int Port { get; set; } = 8765;
    public int DiscoveryPort { get; set; } = 8766;
    public string Pin { get; set; } = "";
    /// <summary>Yerel yönetim (güncelleme için kapatma) isteklerini doğrulayan anahtar.</summary>
    public string LocalKey { get; set; } = "";
    public List<string> Tokens { get; set; } = new();
    public List<Shortcut> Shortcuts { get; set; } = new();

    public static string DataDir { get; } = Path.Combine(AppContext.BaseDirectory, "data");
    static string FilePath => Path.Combine(DataDir, "config.json");

    readonly object _lock = new();

    public static AppConfig Load()
    {
        AppConfig cfg;
        try
        {
            cfg = File.Exists(FilePath)
                ? JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath), DeckHub.Json) ?? new()
                : new();
        }
        catch (Exception ex)
        {
            Log.Write("config okunamadı: " + ex.Message);
            cfg = new();
        }
        if (string.IsNullOrEmpty(cfg.Pin)) cfg.Pin = NewPin();
        if (string.IsNullOrEmpty(cfg.LocalKey)) cfg.LocalKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        cfg.Save();
        return cfg;
    }

    static string NewPin() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

    public void Save()
    {
        lock (_lock)
        {
            Directory.CreateDirectory(DataDir);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, DeckHub.JsonIndented));
            File.Move(tmp, FilePath, true);
        }
    }

    public bool HasToken(string token)
    {
        lock (_lock) return Tokens.Contains(token);
    }

    public string AddToken()
    {
        var t = Convert.ToHexString(RandomNumberGenerator.GetBytes(24));
        lock (_lock) Tokens.Add(t);
        Save();
        return t;
    }

    /// <summary>Girilen PIN'i sabit sürede karşılaştırır.</summary>
    public bool PinMatches(string pin)
    {
        string current;
        lock (_lock) current = Pin;
        var a = System.Text.Encoding.UTF8.GetBytes(pin.Trim());
        var b = System.Text.Encoding.UTF8.GetBytes(current);
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }

    /// <summary>Eşleşmiş cihazlara dokunmadan yeni bir PIN üretir.</summary>
    public string RotatePin()
    {
        string p;
        lock (_lock) Pin = p = NewPin();
        Save();
        return p;
    }

    public void ResetPairing()
    {
        lock (_lock)
        {
            Tokens.Clear();
            Pin = NewPin();
        }
        Save();
    }

    public List<Shortcut> GetShortcuts()
    {
        lock (_lock) return Shortcuts.ToList();
    }

    public Shortcut? FindShortcut(string id)
    {
        lock (_lock) return Shortcuts.FirstOrDefault(s => s.Id == id);
    }

    public void AddShortcut(Shortcut s)
    {
        lock (_lock) Shortcuts.Add(s);
        Save();
    }

    public void RemoveShortcut(string id)
    {
        lock (_lock) Shortcuts.RemoveAll(s => s.Id == id);
        Save();
    }

    /// <summary>Kısayolları verilen kimlik sırasına dizer; listede olmayanlar sona kalır.</summary>
    public void ReorderShortcuts(IReadOnlyList<string> ids)
    {
        lock (_lock)
        {
            var rank = ids.Select((id, i) => (id, i)).GroupBy(x => x.id).ToDictionary(g => g.Key, g => g.First().i);
            var sorted = Shortcuts
                .Select((s, i) => (s, i))
                .OrderBy(x => rank.TryGetValue(x.s.Id, out var r) ? r : int.MaxValue)
                .ThenBy(x => x.i)
                .Select(x => x.s)
                .ToList();
            Shortcuts.Clear();
            Shortcuts.AddRange(sorted);
        }
        Save();
    }

    public void MoveShortcut(string id, int delta)
    {
        lock (_lock)
        {
            int i = Shortcuts.FindIndex(s => s.Id == id);
            if (i < 0) return;
            int j = Math.Clamp(i + delta, 0, Shortcuts.Count - 1);
            if (i == j) return;
            var s = Shortcuts[i];
            Shortcuts.RemoveAt(i);
            Shortcuts.Insert(j, s);
        }
        Save();
    }
}

public static class Log
{
    static readonly object L = new();

    public static void Write(string message)
    {
        try
        {
            lock (L)
            {
                Directory.CreateDirectory(AppConfig.DataDir);
                var p = Path.Combine(AppConfig.DataDir, "log.txt");
                if (File.Exists(p) && new FileInfo(p).Length > 1_000_000) File.Delete(p);
                File.AppendAllText(p, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}\n");
            }
        }
        catch { }
    }
}
