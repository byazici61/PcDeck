using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;

namespace PcDeck;

/// <summary>Dosya / program yolundan yüksek çözünürlüklü ikon çıkarır (PNG, base64).</summary>
public static class IconHelper
{
    const int OutputSize = 96;
    static readonly ConcurrentDictionary<string, string?> Cache = new(StringComparer.OrdinalIgnoreCase);
    static readonly object ShellLock = new();

    public static string? GetPngBase64(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;
        return Cache.GetOrAdd(path, Load);
    }

    static string? Load(string path)
    {
        try
        {
            bool shellItem = path.StartsWith("shell:", StringComparison.OrdinalIgnoreCase);
            if (!shellItem && !File.Exists(path) && !Directory.Exists(path)) return null;
            Bitmap? bmp;
            lock (ShellLock) bmp = shellItem ? ShellImage(path, OutputSize) : Extract(path);
            if (bmp == null) return null;
            using (bmp)
            using (var scaled = Resize(bmp, OutputSize))
            using (var ms = new MemoryStream())
            {
                scaled.Save(ms, ImageFormat.Png);
                return Convert.ToBase64String(ms.ToArray());
            }
        }
        catch (Exception ex)
        {
            Log.Write($"ikon alınamadı {path}: {ex.Message}");
            return null;
        }
    }

    static Bitmap? Extract(string path)
    {
        var info = new Native.SHFILEINFO();
        var r = Native.SHGetFileInfo(path, 0, ref info, (uint)Marshal.SizeOf(info), Native.SHGFI_SYSICONINDEX);
        if (r == IntPtr.Zero) return null;

        var jumbo = FromImageList(Native.SHIL_JUMBO, info.iIcon);
        if (jumbo != null)
        {
            // Bazı programlar 256px ikon içermez: Windows küçük ikonu büyük tuvalin köşesine koyar.
            if (!ContentFitsIn(jumbo, 64)) return jumbo;
            jumbo.Dispose();
        }
        return FromImageList(Native.SHIL_EXTRALARGE, info.iIcon);
    }

    /// <summary>Store uygulaması gibi dosya olmayan kabuk öğelerinin ikonu (shell:AppsFolder\…).</summary>
    static Bitmap? ShellImage(string parsingName, int size)
    {
        var iid = typeof(IShellItemImageFactory).GUID;
        if (SHCreateItemFromParsingName(parsingName, IntPtr.Zero, ref iid, out var obj) != 0 || obj == null) return null;
        var f = (IShellItemImageFactory)obj;
        try
        {
            // SIIGBF_ICONONLY (0x4): küçük resim değil, uygulama ikonu
            if (f.GetImage(new SIZE { cx = size, cy = size }, 0x4, out var hbmp) != 0 || hbmp == IntPtr.Zero) return null;
            try { return BitmapWithAlpha(hbmp); }
            finally { Native.DeleteObject(hbmp); }
        }
        finally { Marshal.ReleaseComObject(obj); }
    }

    static Bitmap BitmapWithAlpha(IntPtr hbmp)
    {
        using var src = Image.FromHbitmap(hbmp);
        var rect = new Rectangle(0, 0, src.Width, src.Height);
        var data = src.LockBits(rect, ImageLockMode.ReadOnly, src.PixelFormat);
        try
        {
            using var view = new Bitmap(src.Width, src.Height, data.Stride, PixelFormat.Format32bppArgb, data.Scan0);
            var copy = new Bitmap(src.Width, src.Height, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(copy)) g.DrawImageUnscaled(view, 0, 0);
            return copy;
        }
        finally { src.UnlockBits(data); }
    }

    [StructLayout(LayoutKind.Sequential)]
    struct SIZE { public int cx, cy; }

    [ComImport, Guid("bcc18b79-ba16-442f-80c4-8a59c30c463b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShellItemImageFactory
    {
        [PreserveSig] int GetImage(SIZE size, int flags, out IntPtr phbm);
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
    static extern int SHCreateItemFromParsingName(string path, IntPtr pbc, ref Guid riid,
        [MarshalAs(UnmanagedType.IUnknown)] out object ppv);

    static Bitmap? FromImageList(int list, int index)
    {
        var iid = typeof(Native.IImageList).GUID;
        if (Native.SHGetImageList(list, ref iid, out var il) != 0 || il == null) return null;
        IntPtr h = IntPtr.Zero;
        il.GetIcon(index, Native.ILD_TRANSPARENT, ref h);
        if (h == IntPtr.Zero) return null;
        try { return IconToBitmap(h); }
        finally { Native.DestroyIcon(h); }
    }

    /// <summary>HICON'u alfa kanalını koruyarak Bitmap'e çevirir.</summary>
    static Bitmap IconToBitmap(IntPtr hIcon)
    {
        if (!Native.GetIconInfo(hIcon, out var ii) || ii.hbmColor == IntPtr.Zero)
        {
            using var ico = Icon.FromHandle(hIcon);
            return ico.ToBitmap();
        }
        try
        {
            using var color = Image.FromHbitmap(ii.hbmColor);
            var rect = new Rectangle(0, 0, color.Width, color.Height);
            var data = color.LockBits(rect, ImageLockMode.ReadOnly, color.PixelFormat);
            try
            {
                if (color.PixelFormat == PixelFormat.Format32bppRgb || color.PixelFormat == PixelFormat.Format32bppArgb)
                {
                    using var view = new Bitmap(color.Width, color.Height, data.Stride, PixelFormat.Format32bppArgb, data.Scan0);
                    if (HasAlpha(view))
                    {
                        var copy = new Bitmap(color.Width, color.Height, PixelFormat.Format32bppArgb);
                        using (var g = Graphics.FromImage(copy)) g.DrawImageUnscaled(view, 0, 0);
                        return copy;
                    }
                }
            }
            finally { color.UnlockBits(data); }

            using var ico = Icon.FromHandle(hIcon);
            return ico.ToBitmap();
        }
        finally
        {
            if (ii.hbmColor != IntPtr.Zero) Native.DeleteObject(ii.hbmColor);
            if (ii.hbmMask != IntPtr.Zero) Native.DeleteObject(ii.hbmMask);
        }
    }

    static bool HasAlpha(Bitmap b)
    {
        for (int y = 0; y < b.Height; y += 2)
            for (int x = 0; x < b.Width; x += 2)
                if (b.GetPixel(x, y).A != 0) return true;
        return false;
    }

    static bool ContentFitsIn(Bitmap b, int size)
    {
        for (int y = 0; y < b.Height; y += 2)
            for (int x = 0; x < b.Width; x += 2)
                if ((x >= size || y >= size) && b.GetPixel(x, y).A > 8) return false;
        return true;
    }

    static Bitmap Resize(Bitmap src, int size)
    {
        var dst = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(dst);
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.SmoothingMode = SmoothingMode.HighQuality;
        g.DrawImage(src, new Rectangle(0, 0, size, size));
        return dst;
    }
}

/// <summary>PID'den program yolu ve görünen ad bilgisi.</summary>
public static class ProcInfo
{
    public sealed record Info(string? Path, string Exe, string Display);

    static readonly ConcurrentDictionary<int, (Info? info, DateTime at)> Cache = new();

    public static Info? Get(int pid)
    {
        if (pid <= 0) return null;
        if (Cache.TryGetValue(pid, out var c) && DateTime.UtcNow - c.at < TimeSpan.FromSeconds(30)) return c.info;
        Info? info = null;
        try
        {
            var path = QueryPath(pid);
            if (path != null)
            {
                var exe = System.IO.Path.GetFileNameWithoutExtension(path);
                string display = exe;
                try
                {
                    var desc = FileVersionInfo.GetVersionInfo(path).FileDescription;
                    if (!string.IsNullOrWhiteSpace(desc) && desc.Length <= 40) display = desc.Trim();
                }
                catch { }
                info = new Info(path, exe.ToLowerInvariant(), display);
            }
            else
            {
                var name = Process.GetProcessById(pid).ProcessName;
                info = new Info(null, name.ToLowerInvariant(), name);
            }
        }
        catch { }
        if (Cache.Count > 300) Cache.Clear();
        Cache[pid] = (info, DateTime.UtcNow);
        return info;
    }

    static string? QueryPath(int pid)
    {
        var h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return null;
        try
        {
            var sb = new StringBuilder(1024);
            int size = sb.Capacity;
            return Native.QueryFullProcessImageName(h, 0, sb, ref size) ? sb.ToString() : null;
        }
        finally { Native.CloseHandle(h); }
    }
}
