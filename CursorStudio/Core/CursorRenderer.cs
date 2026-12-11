using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace CursorStudio.Core;

public sealed record CursorFrames(IReadOnlyList<BitmapSource> Frames, IReadOnlyList<int> DelaysMs);

/// <summary>
/// 用 Windows 自带的 LoadImage + DrawIconEx 把 .cur / .ani 画成 WPF 位图。
/// 分别在黑底和白底上各画一次，由两者差值求出透明度，因此新旧格式（含单色掩码）的指针都能正确显示。
/// </summary>
public static class CursorRenderer
{
    const int MaxFrames = 120;

    public static CursorFrames Render(string path, int size)
    {
        var (steps, delays) = Path.GetExtension(path).Equals(".ani", StringComparison.OrdinalIgnoreCase)
            ? ParseAni(File.ReadAllBytes(path))
            : (1, new List<int> { 0 });

        var h = LoadImage(IntPtr.Zero, path, IMAGE_CURSOR, size, size, LR_LOADFROMFILE);
        if (h == IntPtr.Zero) throw new InvalidOperationException($"无法加载指针文件：{path}");
        try
        {
            var frames = new List<BitmapSource>(steps);
            for (int i = 0; i < steps; i++) frames.Add(RenderFrame(h, i, size));
            return new CursorFrames(frames, delays);
        }
        finally { DestroyCursor(h); }
    }

    /// <summary>ANI 是 RIFF 容器：anih 头里有帧数/步数/默认速率，rate 块里有逐步速率（单位 1/60 秒）。</summary>
    static (int Steps, List<int> Delays) ParseAni(byte[] b)
    {
        if (b.Length < 12 || Encoding.ASCII.GetString(b, 0, 4) != "RIFF" || Encoding.ASCII.GetString(b, 8, 4) != "ACON")
            return (1, [100]);

        int nFrames = 1, nSteps = 0, jif = 6;
        List<int>? rates = null;
        for (int pos = 12; pos + 8 <= b.Length;)
        {
            var id = Encoding.ASCII.GetString(b, pos, 4);
            int sz = BitConverter.ToInt32(b, pos + 4), data = pos + 8;
            if (sz < 0 || data + sz > b.Length) break;
            switch (id)
            {
                case "anih" when sz >= 36:
                    nFrames = BitConverter.ToInt32(b, data + 4);
                    nSteps = BitConverter.ToInt32(b, data + 8);
                    jif = BitConverter.ToInt32(b, data + 28);
                    break;
                case "rate":
                    rates = [.. Enumerable.Range(0, sz / 4).Select(i => BitConverter.ToInt32(b, data + i * 4))];
                    break;
            }
            pos = data + sz + (sz & 1);
        }

        int steps = Math.Clamp(nSteps > 0 ? nSteps : nFrames, 1, MaxFrames);
        var delays = Enumerable.Range(0, steps)
            .Select(i => Math.Max(16, (rates is not null && i < rates.Count ? rates[i] : jif) * 1000 / 60))
            .ToList();
        return (steps, delays);
    }

    static BitmapSource RenderFrame(IntPtr hcur, int step, int size)
    {
        var black = Draw(hcur, step, size, 0x00000000);
        var white = Draw(hcur, step, size, unchecked((int)0xFFFFFFFF));
        var px = new byte[size * size * 4];
        for (int i = 0; i < px.Length; i += 4)
        {
            int diff = (white[i] - black[i] + white[i + 1] - black[i + 1] + white[i + 2] - black[i + 2]) / 3;
            int a = Math.Clamp(255 - diff, 0, 255);
            px[i + 3] = (byte)a;
            if (a == 0) continue;
            for (int c = 0; c < 3; c++) px[i + c] = (byte)Math.Clamp(black[i + c] * 255 / a, 0, 255);
        }
        var bmp = BitmapSource.Create(size, size, 96, 96, PixelFormats.Bgra32, null, px, size * 4);
        bmp.Freeze();
        return bmp;
    }

    static byte[] Draw(IntPtr hcur, int step, int size, int fill)
    {
        var screen = GetDC(IntPtr.Zero);
        var dc = CreateCompatibleDC(screen);
        ReleaseDC(IntPtr.Zero, screen);
        var bi = new BITMAPINFOHEADER { biSize = 40, biWidth = size, biHeight = -size, biPlanes = 1, biBitCount = 32 };
        var dib = CreateDIBSection(dc, ref bi, 0, out var bits, IntPtr.Zero, 0);
        var old = SelectObject(dc, dib);
        try
        {
            int n = size * size;
            Marshal.Copy(Enumerable.Repeat(fill, n).ToArray(), 0, bits, n);
            DrawIconEx(dc, 0, 0, hcur, size, size, (uint)step, IntPtr.Zero, DI_NORMAL);
            GdiFlush();
            var res = new byte[n * 4];
            Marshal.Copy(bits, res, 0, res.Length);
            return res;
        }
        finally
        {
            SelectObject(dc, old);
            DeleteObject(dib);
            DeleteDC(dc);
        }
    }

    const uint IMAGE_CURSOR = 2, LR_LOADFROMFILE = 0x10, DI_NORMAL = 3;

    [StructLayout(LayoutKind.Sequential)]
    struct BITMAPINFOHEADER
    {
        public int biSize, biWidth, biHeight;
        public short biPlanes, biBitCount;
        public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr LoadImage(IntPtr hinst, string name, uint type, int cx, int cy, uint load);
    [DllImport("user32.dll")] static extern bool DestroyCursor(IntPtr h);
    [DllImport("user32.dll")] static extern bool DrawIconEx(IntPtr hdc, int x, int y, IntPtr hIcon, int cx, int cy, uint step, IntPtr brush, uint flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr hdc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr hdc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr hdc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
    [DllImport("gdi32.dll")]
    static extern IntPtr CreateDIBSection(IntPtr hdc, ref BITMAPINFOHEADER bmi, uint usage, out IntPtr bits, IntPtr section, uint offset);
}
