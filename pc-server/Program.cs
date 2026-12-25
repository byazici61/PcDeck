using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace PcDeck;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // Yönetici olarak yeniden başlatılırken önceki kopyanın kapanmasını (port ve kilidin bırakılmasını) bekle.
        bool waitPrevious = args.Contains(Elevation.WaitPreviousArg);
        Mutex? mutex = null;
        bool owned;
        try
        {
            mutex = new Mutex(false, @"Local\PcDeck_SingleInstance");
            try { owned = mutex.WaitOne(waitPrevious ? 15000 : 0); }
            catch (AbandonedMutexException) { owned = true; }
        }
        catch (UnauthorizedAccessException) { owned = false; } // yönetici kopyası çalışıyor
        if (!owned)
        {
            MessageBox.Show("PcDeck zaten çalışıyor. Sistem tepsisindeki simgeye bakın.", "PcDeck");
            return;
        }
        try { Run(); }
        finally
        {
            try { mutex?.ReleaseMutex(); } catch { }
            mutex?.Dispose();
        }
    }

    static void Run()
    {
        ApplicationConfiguration.Initialize();
        Log.Write($"PcDeck başlıyor (yönetici: {Elevation.IsElevated})");

        var cfg = AppConfig.Load();
        var media = new MediaService();
        var audio = new AudioService();
        var perf = new PerfService();
        var hub = new DeckHub(cfg, media, audio, perf);

        TrayContext? tray = null;
        WebApplication web;
        try
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ContentRootPath = AppContext.BaseDirectory
            });
            builder.Logging.ClearProviders();
            builder.WebHost.UseUrls($"http://0.0.0.0:{cfg.Port}");
            web = builder.Build();
            web.UseWebSockets(new WebSocketOptions { KeepAliveInterval = TimeSpan.FromSeconds(10) });
            web.Map("/ws", (RequestDelegate)(async ctx =>
            {
                if (!ctx.WebSockets.IsWebSocketRequest)
                {
                    ctx.Response.StatusCode = 400;
                    return;
                }
                using var ws = await ctx.WebSockets.AcceptWebSocketAsync();
                await hub.HandleAsync(ws, ctx.Connection.RemoteIpAddress?.ToString() ?? "?", ctx.RequestAborted);
            }));
            web.MapGet("/", () => "PcDeck");
            // Güncelleme için kapatma: yalnızca bu bilgisayardan ve config'deki anahtarla.
            // Tanı: taranan uygulama listesi (yalnızca bu bilgisayardan, anahtarla).
            web.MapGet("/local/apps", (HttpContext ctx) =>
            {
                var ip = ctx.Connection.RemoteIpAddress;
                if (ip == null || !System.Net.IPAddress.IsLoopback(ip)) return Results.NotFound();
                if (ctx.Request.Headers["X-PcDeck-Key"] != cfg.LocalKey) return Results.Unauthorized();
                return Results.Text(string.Join("\n", ShortcutService.ScanApps().Select(a => $"{a.Name}\t{a.Target}")));
            });
            web.MapPost("/local/shutdown", (HttpContext ctx) =>
            {
                var ip = ctx.Connection.RemoteIpAddress;
                if (ip == null || !System.Net.IPAddress.IsLoopback(ip)) return Results.NotFound();
                if (ctx.Request.Headers["X-PcDeck-Key"] != cfg.LocalKey) return Results.Unauthorized();
                Log.Write("Yerel kapatma isteği alındı");
                tray?.RequestExit();
                return Results.Ok("bye");
            });
            web.StartAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            Log.Write("Sunucu başlatılamadı: " + ex);
            MessageBox.Show($"Sunucu başlatılamadı (port {cfg.Port}):\n{ex.Message}", "PcDeck",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }

        var discovery = new DiscoveryService(cfg.Port, cfg.DiscoveryPort);
        discovery.Start();
        hub.StartLoops();
        Log.Write($"Dinleniyor: tcp {cfg.Port}, udp {cfg.DiscoveryPort}");

        tray = new TrayContext(cfg, hub, perf);
        Application.Run(tray);

        hub.Stop();
        discovery.Stop();
        try { web.StopAsync().Wait(2000); } catch { }
        perf.Dispose();
        Log.Write("PcDeck kapandı");
    }
}
