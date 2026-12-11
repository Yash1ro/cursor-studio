using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using CursorStudio.Core;

namespace CursorStudio;

/// <summary>
/// CursorStudio.exe [文件夹]                       启动界面（可选：启动时导入该文件夹，也支持把文件夹拖到 exe 上）
/// CursorStudio.exe --render 文件夹 输出目录        自检：识别并把每个指针渲染成 PNG，结果写入 report.txt
/// CursorStudio.exe --screenshot 输出.png [文件夹]  自检：启动界面后截图并退出
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args is ["--render", var renderFolder, var outDir, ..])
        {
            Shutdown(RenderTest(renderFolder, outDir));
            return;
        }

        string? shot = null, folder = null;
        for (int i = 0; i < e.Args.Length; i++)
        {
            if (e.Args[i] == "--screenshot" && i + 1 < e.Args.Length) shot = e.Args[++i];
            else folder = e.Args[i];
        }

        var w = new MainWindow();
        MainWindow = w;
        if (folder is not null) w.Loaded += (_, _) => w.ImportFolder(folder);
        if (shot is not null)
        {
            w.ContentRendered += (_, _) =>
            {
                var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1200) };
                t.Tick += (_, _) => { t.Stop(); SaveVisual((FrameworkElement)w.Content, shot); w.Close(); };
                t.Start();
            };
        }
        w.Show();
    }

    static int RenderTest(string folder, string outDir)
    {
        Directory.CreateDirectory(outDir);
        var sb = new StringBuilder();
        try
        {
            var s = CursorEngine.ParseFolder(folder);
            sb.AppendLine($"name={s.Name} method={s.Method} dir={s.SourceDir}");
            foreach (var r in CursorEngine.Roles)
            {
                if (!s.Files.TryGetValue(r.Key, out var p)) { sb.AppendLine($"{r.Key} -> (none)"); continue; }
                var f = CursorRenderer.Render(p, 64);
                SavePng(f.Frames[0], Path.Combine(outDir, r.Key + ".png"));
                sb.AppendLine($"{r.Key} -> {Path.GetFileName(p)} frames={f.Frames.Count} delays={string.Join(",", f.DelaysMs.Take(5))}");
            }
            return 0;
        }
        catch (Exception ex)
        {
            sb.AppendLine("ERROR: " + ex);
            return 1;
        }
        finally
        {
            File.WriteAllText(Path.Combine(outDir, "report.txt"), sb.ToString(), Encoding.UTF8);
        }
    }

    static void SaveVisual(FrameworkElement el, string file)
    {
        var dpi = VisualTreeHelper.GetDpi(el);
        var rtb = new RenderTargetBitmap(
            (int)Math.Ceiling(el.ActualWidth * dpi.DpiScaleX), (int)Math.Ceiling(el.ActualHeight * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        var bg = new DrawingVisual();
        using (var dc = bg.RenderOpen()) dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, el.ActualWidth, el.ActualHeight));
        rtb.Render(bg);
        rtb.Render(el);
        SavePng(rtb, file);
    }

    static void SavePng(BitmapSource bmp, string file)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(bmp));
        using var fs = File.Create(file);
        enc.Save(fs);
    }
}
