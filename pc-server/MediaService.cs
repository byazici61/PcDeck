using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Windows.Media.Control;

namespace PcDeck;

public sealed record MediaSourceDto(string Id, string App);

public sealed record MediaState(
    string T, bool HasSession, string Title, string Artist, string Album, string App,
    bool Playing, double Position, double Duration, bool CanNext, bool CanPrev,
    bool CanSeek = false, bool? Shuffle = null, string? Repeat = null,
    string? SourceId = null, List<MediaSourceDto>? Sources = null);

/// <summary>Windows medya oturumu (Spotify, tarayıcı, vb.) bilgisi ve kontrolü.</summary>
public sealed class MediaService
{
    GlobalSystemMediaTransportControlsSessionManager? _mgr;
    readonly SemaphoreSlim _lock = new(1, 1);
    string? _artKey;
    int _artAttempts;

    public string? ArtBase64 { get; private set; }

    static readonly MediaState Empty = new("media_state", false, "", "", "", "", false, 0, 0, false, false);

    async Task<GlobalSystemMediaTransportControlsSessionManager?> Mgr()
    {
        if (_mgr != null) return _mgr;
        try { _mgr = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); }
        catch (Exception ex) { Log.Write("SMTC alınamadı: " + ex.Message); }
        return _mgr;
    }

    /// <summary>Telefondan seçilen kaynak (SourceAppUserModelId); yoksa Windows'un geçerli oturumu.</summary>
    string? _preferred;

    GlobalSystemMediaTransportControlsSession? Pick(GlobalSystemMediaTransportControlsSessionManager? mgr)
    {
        if (mgr == null) return null;
        if (_preferred != null)
        {
            var s = mgr.GetSessions().FirstOrDefault(x => x.SourceAppUserModelId == _preferred);
            if (s != null) return s;
            _preferred = null; // seçilen uygulama kapandı
        }
        return mgr.GetCurrentSession();
    }

    public void Select(string? id) => _preferred = string.IsNullOrEmpty(id) ? null : id;

    /// <summary>Durumu okur. artChanged: kapak görseli değiştiyse true.</summary>
    public async Task<(MediaState state, bool artChanged)> PollAsync()
    {
        await _lock.WaitAsync();
        try
        {
            var mgr = await Mgr();
            var s = Pick(mgr);
            if (s == null) return (Empty, SetArt(null, null));
            var sources = mgr!.GetSessions()
                .Select(x => new MediaSourceDto(x.SourceAppUserModelId, CleanAppName(x.SourceAppUserModelId)))
                .DistinctBy(x => x.Id)
                .ToList();

            var props = await s.TryGetMediaPropertiesAsync();
            var pb = s.GetPlaybackInfo();
            var tl = s.GetTimelineProperties();
            bool playing = pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

            double duration = (tl.EndTime - tl.StartTime).TotalSeconds;
            double pos = (tl.Position - tl.StartTime).TotalSeconds;
            if (playing && tl.LastUpdatedTime.Year > 2000)
                pos += (DateTimeOffset.Now - tl.LastUpdatedTime).TotalSeconds;
            if (duration <= 0) { duration = 0; pos = 0; }
            pos = Math.Clamp(pos, 0, Math.Max(duration, 0));

            var title = props?.Title ?? "";
            var artist = props?.Artist ?? "";
            if (string.IsNullOrEmpty(artist)) artist = props?.AlbumArtist ?? "";
            var album = props?.AlbumTitle ?? "";
            var app = CleanAppName(s.SourceAppUserModelId);

            var state = new MediaState("media_state", true, title, artist, album, app, playing,
                Math.Round(pos, 1), Math.Round(duration, 1),
                pb.Controls.IsNextEnabled, pb.Controls.IsPreviousEnabled,
                CanSeek: pb.Controls.IsPlaybackPositionEnabled && duration > 0,
                Shuffle: pb.Controls.IsShuffleEnabled ? pb.IsShuffleActive ?? false : null,
                Repeat: pb.Controls.IsRepeatEnabled ? RepeatName(pb.AutoRepeatMode) : null,
                SourceId: s.SourceAppUserModelId,
                Sources: sources);

            var key = $"{app}|{title}|{artist}|{album}";
            bool changed = false;
            if (key != _artKey)
            {
                _artAttempts = 0;
                changed = SetArt(key, null);
            }
            // Bazı uygulamalar kapak görselini birkaç saniye geç verir: birkaç kez dene.
            if (ArtBase64 == null && _artAttempts < 6 && props?.Thumbnail != null)
            {
                _artAttempts++;
                var art = await ReadArtAsync(props.Thumbnail);
                if (art != null) changed = SetArt(key, art) || changed;
            }
            return (state, changed);
        }
        catch (Exception ex)
        {
            Log.Write("medya okunamadı: " + ex.Message);
            return (Empty, false);
        }
        finally { _lock.Release(); }
    }

    bool SetArt(string? key, string? art)
    {
        bool changed = _artKey != key || ArtBase64 != art;
        _artKey = key;
        ArtBase64 = art;
        return changed;
    }

    static string CleanAppName(string? id)
    {
        if (string.IsNullOrEmpty(id)) return "";
        var s = id;
        int bang = s.LastIndexOf('!');
        if (bang >= 0) s = s[(bang + 1)..];
        if (s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) s = s[..^4];
        int us = s.IndexOf('_');
        if (us > 0 && s.Contains('.')) s = s[..us];
        int dot = s.LastIndexOf('.');
        if (dot >= 0 && dot < s.Length - 1) s = s[(dot + 1)..];
        return s.Length > 0 ? char.ToUpper(s[0]) + s[1..] : s;
    }

    static async Task<string?> ReadArtAsync(Windows.Storage.Streams.IRandomAccessStreamReference thumb)
    {
        try
        {
            using var ras = await thumb.OpenReadAsync();
            using var src = ras.AsStreamForRead();
            using var ms = new MemoryStream();
            await src.CopyToAsync(ms);
            if (ms.Length == 0) return null;
            ms.Position = 0;
            using var img = Image.FromStream(ms);
            const int max = 400;
            double scale = Math.Min(1.0, (double)max / Math.Max(img.Width, img.Height));
            int w = Math.Max(1, (int)(img.Width * scale)), h = Math.Max(1, (int)(img.Height * scale));
            using var bmp = new Bitmap(w, h);
            using (var g = Graphics.FromImage(bmp))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(img, 0, 0, w, h);
            }
            using var outMs = new MemoryStream();
            var enc = ImageCodecInfo.GetImageEncoders().First(e => e.FormatID == ImageFormat.Jpeg.Guid);
            var ep = new EncoderParameters(1);
            ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 85L);
            bmp.Save(outMs, enc, ep);
            return Convert.ToBase64String(outMs.ToArray());
        }
        catch (Exception ex)
        {
            Log.Write("kapak okunamadı: " + ex.Message);
            return null;
        }
    }

    static string RepeatName(Windows.Media.MediaPlaybackAutoRepeatMode? m) => m switch
    {
        Windows.Media.MediaPlaybackAutoRepeatMode.Track => "track",
        Windows.Media.MediaPlaybackAutoRepeatMode.List => "list",
        _ => "none",
    };

    public async Task CommandAsync(string? action, double? value = null)
    {
        bool ok = false;
        try
        {
            var s = Pick(await Mgr());
            if (s != null)
            {
                var pb = s.GetPlaybackInfo();
                ok = action switch
                {
                    "playpause" => await s.TryTogglePlayPauseAsync(),
                    "next" => await s.TrySkipNextAsync(),
                    "prev" => await s.TrySkipPreviousAsync(),
                    "seek" when value != null => await SeekAsync(s, value.Value, relative: false),
                    "back10" => await SeekAsync(s, -10, relative: true),
                    "fwd10" => await SeekAsync(s, 10, relative: true),
                    "shuffle" => await s.TryChangeShuffleActiveAsync(!(pb.IsShuffleActive ?? false)),
                    "repeat" => await s.TryChangeAutoRepeatModeAsync(pb.AutoRepeatMode switch
                    {
                        Windows.Media.MediaPlaybackAutoRepeatMode.None => Windows.Media.MediaPlaybackAutoRepeatMode.List,
                        Windows.Media.MediaPlaybackAutoRepeatMode.List => Windows.Media.MediaPlaybackAutoRepeatMode.Track,
                        _ => Windows.Media.MediaPlaybackAutoRepeatMode.None,
                    }),
                    _ => false,
                };
            }
        }
        catch (Exception ex) { Log.Write("medya komutu: " + ex.Message); }
        // Yalnızca temel komutlar için klavye medya tuşlarına geri dön.
        if (!ok && action is "playpause" or "next" or "prev") InputSender.SendMediaKey(action);
    }

    static async Task<bool> SeekAsync(GlobalSystemMediaTransportControlsSession s, double seconds, bool relative)
    {
        var tl = s.GetTimelineProperties();
        var pb = s.GetPlaybackInfo();
        var dur = tl.EndTime - tl.StartTime;
        var pos = tl.Position - tl.StartTime;
        if (pb.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing && tl.LastUpdatedTime.Year > 2000)
            pos += DateTimeOffset.Now - tl.LastUpdatedTime;
        var target = relative ? pos + TimeSpan.FromSeconds(seconds) : TimeSpan.FromSeconds(seconds);
        if (target < TimeSpan.Zero) target = TimeSpan.Zero;
        if (dur > TimeSpan.Zero && target > dur) target = dur - TimeSpan.FromSeconds(1);
        return await s.TryChangePlaybackPositionAsync((tl.StartTime + target).Ticks);
    }
}
