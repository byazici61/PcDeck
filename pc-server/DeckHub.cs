using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;

namespace PcDeck;

public sealed class DeckClient
{
    public Guid Id { get; } = Guid.NewGuid();
    public required WebSocket Ws { get; init; }
    public string RemoteIp { get; init; } = "";
    public string DeviceName { get; set; } = "Telefon";
    public bool Authed { get; set; }
    public readonly SemaphoreSlim SendLock = new(1, 1);
    public readonly HashSet<string> SentIcons = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>Telefon bağlantılarını yönetir: kimlik doğrulama, komutlar ve durum yayını.</summary>
public sealed class DeckHub
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    public static readonly JsonSerializerOptions JsonIndented = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    readonly ConcurrentDictionary<Guid, DeckClient> _clients = new();
    readonly AppConfig _cfg;
    readonly MediaService _media;
    readonly AudioService _audio;
    readonly PerfService _perf;
    readonly CancellationTokenSource _cts = new();
    string? _lastMediaJson, _lastAudioJson;

    public event Action<string>? PairingRequested;
    public event Action? ClientsChanged;
    /// <summary>Çok sayıda hatalı PIN sonrası kilitlenince: (ip, kilit süresi, yeni PIN).</summary>
    public event Action<string, TimeSpan, string>? PairingLocked;
    /// <summary>Doğru PIN'den sonra bilgisayarda onay ister: (cihaz adı, ip) → izin verildi mi.</summary>
    public Func<string, string, Task<bool>>? ApprovePairing { get; set; }

    // Eşleştirme koruması: tüm bağlantılar için ortak. PIN denemeleri sırayla işlenir,
    // 5 hatalı denemede eşleştirme kilitlenir (her kilitte süre ikiye katlanır) ve PIN yenilenir.
    const int MaxPinFailures = 5;
    readonly SemaphoreSlim _pairingGate = new(1, 1);
    int _pinFailures, _lockCount;
    DateTime _lockUntil = DateTime.MinValue;

    public DeckHub(AppConfig cfg, MediaService media, AudioService audio, PerfService perf)
    {
        _cfg = cfg;
        _media = media;
        _audio = audio;
        _perf = perf;
    }

    public List<string> ConnectedDevices =>
        _clients.Values.Where(c => c.Authed).Select(c => $"{c.DeviceName} ({c.RemoteIp})").ToList();

    bool AnyAuthed => _clients.Values.Any(c => c.Authed);

    // ------------------------------------------------------------------ bağlantı

    public async Task HandleAsync(WebSocket ws, string ip, CancellationToken ct)
    {
        var c = new DeckClient { Ws = ws, RemoteIp = ip };
        _clients[c.Id] = c;
        Log.Write($"Bağlantı: {ip}");
        var buf = new byte[16 * 1024];
        using var ms = new MemoryStream();
        try
        {
            while (ws.State == WebSocketState.Open && !ct.IsCancellationRequested)
            {
                var r = await ws.ReceiveAsync(buf, ct);
                if (r.MessageType == WebSocketMessageType.Close) break;
                ms.Write(buf, 0, r.Count);
                if (ms.Length > 1_000_000) break;
                if (!r.EndOfMessage) continue;
                var text = Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
                ms.SetLength(0);
                try { await OnMessageAsync(c, text); }
                catch (Exception ex) { Log.Write("Mesaj işlenemedi: " + ex); }
            }
        }
        catch (Exception) { /* bağlantı koptu */ }
        finally
        {
            _clients.TryRemove(c.Id, out _);
            Log.Write($"Bağlantı kapandı: {ip}");
            ClientsChanged?.Invoke();
            try
            {
                if (ws.State == WebSocketState.Open)
                    await ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "bye", CancellationToken.None);
            }
            catch { }
        }
    }

    public void DisconnectAll()
    {
        foreach (var c in _clients.Values)
        {
            try { c.Ws.Abort(); } catch { }
        }
    }

    async Task OnMessageAsync(DeckClient c, string text)
    {
        using var doc = JsonDocument.Parse(text);
        var m = doc.RootElement;
        var t = Str(m, "t");

        if (t == "hello")
        {
            await HelloAsync(c, m);
            return;
        }
        if (!c.Authed)
        {
            await SendAsync(c, new { t = "auth_required", reason = "" });
            return;
        }

        switch (t)
        {
            case "ping":
                await SendAsync(c, new { t = "pong" });
                break;
            case "media":
                await _media.CommandAsync(Str(m, "action"),
                    m.TryGetProperty("value", out var mv) && mv.ValueKind == JsonValueKind.Number ? mv.GetDouble() : null);
                _ = Task.Delay(250).ContinueWith(_ => PushMediaAsync(force: false));
                break;
            case "media_source":
                _media.Select(Str(m, "id"));
                await PushMediaAsync(force: true);
                break;
            case "mic_volume":
                _audio.SetMic(Int(m, "level"), null);
                break;
            case "mic_mute":
                _audio.SetMic(null, Bool(m, "value"));
                break;
            case "audio_device":
                if (!_audio.SetDefaultDevice(Str(m, "id") ?? ""))
                    await SendAsync(c, new { t = "toast", text = "Ses aygıtı değiştirilemedi" });
                break;
            case "volume":
                _audio.SetMaster(Int(m, "level") ?? 0);
                break;
            case "mute":
                _audio.SetMasterMute(Bool(m, "value") ?? false);
                break;
            case "app_volume":
                _audio.SetApp(Str(m, "key") ?? "", Int(m, "level"), null);
                break;
            case "app_mute":
                _audio.SetApp(Str(m, "key") ?? "", null, Bool(m, "value"));
                break;
            case "run":
                await RunAsync(c, Str(m, "id") ?? "");
                break;
            case "apps":
                await SendAppsAsync(c);
                break;
            case "shortcut_add":
                await AddShortcutAsync(c, m);
                break;
            case "shortcut_remove":
                _cfg.RemoveShortcut(Str(m, "id") ?? "");
                await BroadcastShortcutsAsync();
                break;
            case "shortcut_order":
                if (m.TryGetProperty("ids", out var idsEl) && idsEl.ValueKind == JsonValueKind.Array)
                {
                    _cfg.ReorderShortcuts(idsEl.EnumerateArray()
                        .Where(e => e.ValueKind == JsonValueKind.String)
                        .Select(e => e.GetString()!)
                        .ToList());
                }
                await BroadcastShortcutsAsync();
                break;
            case "shortcut_move":
                _cfg.MoveShortcut(Str(m, "id") ?? "", Int(m, "delta") ?? 0);
                await BroadcastShortcutsAsync();
                break;
        }
    }

    async Task HelloAsync(DeckClient c, JsonElement m)
    {
        c.DeviceName = Str(m, "device") is { Length: > 0 } d ? d[..Math.Min(d.Length, 40)] : "Telefon";
        var token = Str(m, "token");
        var pin = Str(m, "pin");

        if (!string.IsNullOrEmpty(token) && _cfg.HasToken(token))
        {
            await AuthOkAsync(c, token);
            return;
        }
        if (!string.IsNullOrEmpty(pin))
        {
            await PairWithPinAsync(c, pin);
            return;
        }
        PairingRequested?.Invoke(c.DeviceName);
        await SendAsync(c, new { t = "auth_required", reason = string.IsNullOrEmpty(token) ? "" : "Eşleşme geçersiz, PIN girin" });
    }

    async Task PairWithPinAsync(DeckClient c, string pin)
    {
        // Aynı anda yalnızca bir PIN denemesi (paralel bağlantılarla tahmin hızlandırılamaz).
        if (!await _pairingGate.WaitAsync(TimeSpan.FromSeconds(90)))
        {
            await SendAsync(c, new { t = "auth_fail", reason = "Bilgisayar meşgul, biraz sonra tekrar deneyin." });
            return;
        }
        try
        {
            var wait = _lockUntil - DateTime.UtcNow;
            if (wait > TimeSpan.Zero)
            {
                await SendAsync(c, new { t = "auth_fail", reason = $"Çok fazla hatalı deneme. Eşleştirme {Minutes(wait)} dakika kilitli." });
                c.Ws.Abort();
                return;
            }

            await Task.Delay(1000); // her deneme en az 1 sn

            if (!_cfg.PinMatches(pin))
            {
                _pinFailures++;
                Log.Write($"Hatalı PIN: {c.DeviceName} ({c.RemoteIp}), {_pinFailures}/{MaxPinFailures}");
                if (_pinFailures >= MaxPinFailures)
                {
                    _pinFailures = 0;
                    var lockFor = TimeSpan.FromMinutes(Math.Min(5 * Math.Pow(2, _lockCount), 60));
                    _lockCount++;
                    _lockUntil = DateTime.UtcNow + lockFor;
                    var newPin = _cfg.RotatePin();
                    Log.Write($"Eşleştirme {lockFor.TotalMinutes} dk kilitlendi, PIN yenilendi (son deneme: {c.RemoteIp})");
                    PairingLocked?.Invoke(c.RemoteIp, lockFor, newPin);
                    await SendAsync(c, new { t = "auth_fail", reason = $"Çok fazla hatalı deneme. Eşleştirme {Minutes(lockFor)} dakika kilitlendi." });
                    c.Ws.Abort();
                    return;
                }
                await SendAsync(c, new { t = "auth_fail", reason = $"PIN hatalı ({MaxPinFailures - _pinFailures} deneme hakkı kaldı)" });
                return;
            }

            // PIN doğru: bilgisayardaki kullanıcı da onaylamalı.
            if (ApprovePairing is { } approve)
            {
                await SendAsync(c, new { t = "auth_pending", reason = "Bilgisayardaki onay penceresinde \"İzin ver\"e basın…" });
                bool ok;
                try { ok = await approve(c.DeviceName, c.RemoteIp); }
                catch (Exception ex) { Log.Write("Onay penceresi açılamadı: " + ex.Message); ok = false; }
                if (!ok)
                {
                    Log.Write($"Eşleşme reddedildi: {c.DeviceName} ({c.RemoteIp})");
                    await SendAsync(c, new { t = "auth_fail", reason = "Eşleşme bilgisayarda reddedildi ya da onaylanmadı." });
                    return;
                }
            }

            _pinFailures = 0;
            _lockCount = 0;
            if (c.Ws.State != System.Net.WebSockets.WebSocketState.Open) return; // onay beklerken telefon koptu
            var newToken = _cfg.AddToken();
            Log.Write($"Yeni cihaz eşleşti: {c.DeviceName} ({c.RemoteIp})");
            await AuthOkAsync(c, newToken);
        }
        finally { _pairingGate.Release(); }
    }

    static int Minutes(TimeSpan t) => Math.Max(1, (int)Math.Ceiling(t.TotalMinutes));

    async Task AuthOkAsync(DeckClient c, string token)
    {
        c.Authed = true;
        ClientsChanged?.Invoke();
        await SendAsync(c, new { t = "auth_ok", token, pcName = Environment.MachineName });
        await SendShortcutsAsync(c);

        var (media, _) = await _media.PollAsync();
        await SendRawAsync(c, JsonSerializer.Serialize(media, Json));
        await SendAsync(c, new { t = "media_art", data = _media.ArtBase64 });

        try
        {
            var audio = _audio.GetState();
            await SendIconsAsync(c, audio.Sessions.Select(s => s.Icon));
            await SendRawAsync(c, JsonSerializer.Serialize(audio, Json));
        }
        catch (Exception ex) { Log.Write("ses durumu: " + ex.Message); }
    }

    // ------------------------------------------------------------------ kısayollar

    static object Dto(Shortcut s) => new
    {
        s.Id, s.Name, s.Kind, s.Target, s.Args,
        icon = s.Kind == "app" ? s.Icon ?? s.Target : null,
    };

    async Task SendShortcutsAsync(DeckClient c)
    {
        var list = _cfg.GetShortcuts();
        await SendIconsAsync(c, list.Where(s => s.Kind == "app").Select(s => s.Icon ?? s.Target));
        await SendAsync(c, new { t = "shortcuts", items = list.Select(Dto) });
    }

    async Task BroadcastShortcutsAsync()
    {
        await Task.WhenAll(_clients.Values.Where(x => x.Authed).Select(SendShortcutsAsync));
    }

    async Task SendAppsAsync(DeckClient c)
    {
        var apps = await Task.Run(ShortcutService.ScanApps);
        // Önce listeyi gönder (hemen görünsün), ikonlar ardından gelsin.
        await SendAsync(c, new { t = "apps", items = apps.Select(a => new { a.Name, a.Target, icon = a.Icon ?? a.Target, a.Game }) });
        await SendIconsAsync(c, apps.Select(a => a.Icon ?? a.Target));
    }

    async Task AddShortcutAsync(DeckClient c, JsonElement m)
    {
        if (!m.TryGetProperty("item", out var it)) return;
        var s = new Shortcut
        {
            Name = (Str(it, "name") ?? "").Trim(),
            Kind = Str(it, "kind") ?? "app",
            Target = (Str(it, "target") ?? "").Trim(),
            Args = Str(it, "args") ?? "",
        };
        string? error = null;
        if (s.Name.Length == 0) error = "İsim boş olamaz";
        else if (s.Target.Length == 0) error = "Hedef boş olamaz";
        else if (s.Kind == "keys") error = InputSender.Validate(s.Target);
        else if (s.Kind == "url")
        {
            if (!s.Target.Contains("://")) s.Target = "https://" + s.Target;
            if (!Uri.TryCreate(s.Target, UriKind.Absolute, out _)) error = "Geçersiz adres";
        }
        else if (s.Kind == "app")
        {
            if (!ShortcutService.IsValidAppTarget(s.Target)) error = "Program bulunamadı";
            else s.Icon = ShortcutService.IconFor(s.Target);
        }
        else error = "Bilinmeyen tür";

        if (error != null)
        {
            await SendAsync(c, new { t = "toast", text = error });
            return;
        }
        _cfg.AddShortcut(s);
        await BroadcastShortcutsAsync();
        await SendAsync(c, new { t = "toast", text = $"\"{s.Name}\" eklendi" });
    }

    async Task RunAsync(DeckClient c, string id)
    {
        var s = _cfg.FindShortcut(id);
        if (s == null) return;
        try
        {
            await Task.Run(() => ShortcutService.Run(s));
        }
        catch (Exception ex)
        {
            Log.Write($"Kısayol çalıştırılamadı ({s.Name}): {ex.Message}");
            await SendAsync(c, new { t = "toast", text = $"{s.Name}: {ex.Message}" });
        }
    }

    // ------------------------------------------------------------------ periyodik yayın

    public void StartLoops()
    {
        var ct = _cts.Token;
        _ = Task.Run(() => LoopAsync(700, () => PushMediaAsync(false), ct));
        _ = Task.Run(() => LoopAsync(500, PushAudioAsync, ct));
        _ = Task.Run(() => LoopAsync(1000, PushPerfAsync, ct));
    }

    public void Stop() => _cts.Cancel();

    async Task LoopAsync(int intervalMs, Func<Task> work, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            if (AnyAuthed)
            {
                try { await work(); }
                catch (Exception ex) { Log.Write("Döngü hatası: " + ex.Message); }
            }
            else
            {
                _lastMediaJson = null;
                _lastAudioJson = null;
            }
            try { await Task.Delay(intervalMs, ct); }
            catch (OperationCanceledException) { break; }
        }
    }

    async Task PushMediaAsync(bool force)
    {
        var (state, artChanged) = await _media.PollAsync();
        var json = JsonSerializer.Serialize(state, Json);
        if (force || json != _lastMediaJson)
        {
            _lastMediaJson = json;
            await BroadcastRawAsync(json);
        }
        if (artChanged)
            await BroadcastAsync(new { t = "media_art", data = _media.ArtBase64 });
    }

    async Task PushAudioAsync()
    {
        var state = _audio.GetState();
        var json = JsonSerializer.Serialize(state, Json);
        if (json == _lastAudioJson) return;
        _lastAudioJson = json;
        var icons = state.Sessions.Select(s => s.Icon).ToList();
        await Task.WhenAll(_clients.Values.Where(c => c.Authed).Select(async c =>
        {
            await SendIconsAsync(c, icons);
            await SendRawAsync(c, json);
        }));
    }

    Task PushPerfAsync()
    {
        var sample = _perf.Sample();
        return BroadcastRawAsync(JsonSerializer.Serialize(sample, Json));
    }

    // ------------------------------------------------------------------ gönderim

    async Task SendIconsAsync(DeckClient c, IEnumerable<string?> keys)
    {
        foreach (var key in keys)
        {
            if (string.IsNullOrEmpty(key)) continue;
            lock (c.SentIcons)
            {
                if (!c.SentIcons.Add(key)) continue;
            }
            var data = await Task.Run(() => IconHelper.GetPngBase64(key));
            if (data != null) await SendAsync(c, new { t = "icon", key, data });
        }
    }

    Task BroadcastAsync(object msg) => BroadcastRawAsync(JsonSerializer.Serialize(msg, Json));

    Task BroadcastRawAsync(string json) =>
        Task.WhenAll(_clients.Values.Where(c => c.Authed).Select(c => SendRawAsync(c, json)));

    Task SendAsync(DeckClient c, object msg) => SendRawAsync(c, JsonSerializer.Serialize(msg, Json));

    static async Task SendRawAsync(DeckClient c, string json)
    {
        if (c.Ws.State != WebSocketState.Open) return;
        var bytes = Encoding.UTF8.GetBytes(json);
        await c.SendLock.WaitAsync();
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            await c.Ws.SendAsync(bytes, WebSocketMessageType.Text, true, cts.Token);
        }
        catch { /* kopan bağlantı okuma döngüsünde temizlenir */ }
        finally { c.SendLock.Release(); }
    }

    // ------------------------------------------------------------------ JSON yardımcıları

    static string? Str(JsonElement e, string n) =>
        e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static int? Int(JsonElement e, string n) =>
        e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.Number ? (int)Math.Round(v.GetDouble()) : null;

    static bool? Bool(JsonElement e, string n) =>
        e.TryGetProperty(n, out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;
}
