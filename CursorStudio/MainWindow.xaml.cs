using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CursorStudio.Core;
using Microsoft.Win32;

namespace CursorStudio;

public partial class MainWindow : Window
{
    const int TickMs = 30;
    const int PreviewDip = 48;

    readonly ObservableCollection<SchemeItem> _schemes = [];
    readonly List<TileViewModel> _tiles = [.. CursorEngine.Roles.Select(r => new TileViewModel(r))];
    readonly List<CursorScheme> _imported = [];
    CursorScheme? _current;
    bool _modified, _suppressSelection;
    int _renderPx = PreviewDip;

    public MainWindow()
    {
        InitializeComponent();
        SchemeList.ItemsSource = _schemes;
        TileList.ItemsSource = _tiles;

        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(TickMs) };
        timer.Tick += (_, _) => _tiles.ForEach(t => t.Tick(TickMs));
        timer.Start();

        Loaded += (_, _) =>
        {
            _renderPx = PixelSize(VisualTreeHelper.GetDpi(this));
            ReloadLibrary();
        };
    }

    static int PixelSize(DpiScale dpi) => (int)Math.Round(PreviewDip * dpi.DpiScaleX);

    // 拖到不同缩放比例的显示器上时，按新 DPI 重新渲染预览，保持清晰
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        _renderPx = PixelSize(newDpi);
        RefreshTiles();
    }

    // ================================================================ 方案库

    /// <summary>重新载入方案列表。select 为 null 时选中当前系统正在使用的方案。</summary>
    void ReloadLibrary(CursorScheme? select = null, string? selectName = null)
    {
        var active = CursorEngine.CurrentSchemeName();
        var all = new List<CursorScheme>(_imported);
        all.AddRange(CursorEngine.LoadRegisteredSchemes().Where(r => !_imported.Any(i => i.Name == r.Name)));
        all.Add(CursorEngine.SystemDefaultScheme());

        _suppressSelection = true;
        _schemes.Clear();
        foreach (var s in all) _schemes.Add(new SchemeItem(s, s.Name.Equals(active, StringComparison.OrdinalIgnoreCase)));
        _suppressSelection = false;

        SchemeList.SelectedItem =
            _schemes.FirstOrDefault(i => select is not null ? i.Scheme == select
                                       : selectName is not null ? i.Name == selectName
                                       : i.IsActive)
            ?? _schemes.FirstOrDefault();
    }

    void SchemeList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_suppressSelection && SchemeList.SelectedItem is SchemeItem item) ShowScheme(item.Scheme.Clone());
    }

    void ShowScheme(CursorScheme s)
    {
        _current = s;
        NameBox.Text = s.Name;
        NameBox.IsEnabled = !s.IsSystemDefault;
        _modified = false;
        UpdateInfo();
        RefreshTiles();
    }

    void UpdateInfo()
    {
        if (_current is null) return;
        InfoText.Text = $"来源：{_current.SourceDir}    识别方式：{_current.Method}" + (_modified ? "    （已修改，未应用）" : "");
    }

    void MarkModified()
    {
        if (_modified) return;
        _modified = true;
        UpdateInfo();
    }

    void NameBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_current is not null && NameBox.Text != _current.Name) MarkModified();
    }

    // ================================================================ 指针格子

    void RefreshTiles()
    {
        if (_current is null) return;
        foreach (var t in _tiles) UpdateTile(t);
    }

    void UpdateTile(TileViewModel t)
    {
        bool own = _current!.Files.TryGetValue(t.Key, out var path);
        if (!own) path = CursorEngine.DefaultFile(t.Key);

        t.PreviewOpacity = own ? 1 : 0.35;
        t.FileName = own ? Path.GetFileName(path!) : "（系统默认）";
        t.ToolTip = own ? path! : "未提供，使用系统默认指针";
        t.TrialCursor = null;
        t.SetFrames(null);
        if (path is null) return;

        try
        {
            t.SetFrames(CursorRenderer.Render(path, _renderPx));
        }
        catch (Exception ex)
        {
            t.FileName = "无法读取";
            t.ToolTip = ex.Message;
            return;
        }
        try { t.TrialCursor = new Cursor(path); } catch (Exception) { /* 个别文件 WPF 无法当指针用，只影响试用 */ }
    }

    static TileViewModel? TileOf(object sender) => (sender as FrameworkElement)?.DataContext as TileViewModel;

    void Tile_Click(object sender, MouseButtonEventArgs e) { if (TileOf(sender) is { } t) PickFileFor(t); }
    void TileChange_Click(object sender, RoutedEventArgs e) { if (TileOf(sender) is { } t) PickFileFor(t); }
    void TileClear_Click(object sender, RoutedEventArgs e) { if (TileOf(sender) is { } t) SetRoleFile(t, null); }

    void Tile_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = DroppedCursorFile(e) is not null ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    void Tile_Drop(object sender, DragEventArgs e)
    {
        if (DroppedCursorFile(e) is not { } f || TileOf(sender) is not { } t) return;
        e.Handled = true;
        SetRoleFile(t, f);
    }

    bool EnsureEditable()
    {
        if (_current is { IsSystemDefault: false }) return true;
        Status("系统默认方案不可修改，请先导入或选择其他方案。");
        return false;
    }

    void PickFileFor(TileViewModel t)
    {
        if (!EnsureEditable()) return;
        var dlg = new OpenFileDialog
        {
            Title = $"为「{t.Label}」选择指针文件",
            Filter = "指针文件 (*.cur;*.ani)|*.cur;*.ani",
            InitialDirectory = _current!.Files.TryGetValue(t.Key, out var cur) ? Path.GetDirectoryName(cur)
                             : Directory.Exists(_current.SourceDir) ? _current.SourceDir : null,
        };
        if (dlg.ShowDialog(this) == true) SetRoleFile(t, dlg.FileName);
    }

    void SetRoleFile(TileViewModel t, string? file)
    {
        if (!EnsureEditable()) return;
        if (file is null) _current!.Files.Remove(t.Key);
        else _current!.Files[t.Key] = file;
        UpdateTile(t);
        MarkModified();
        Status($"「{t.Label}」" + (file is null ? "已清除" : $"已更换为 {Path.GetFileName(file)}") + "，点击“应用此方案”生效。");
    }

    static string? DroppedCursorFile(DragEventArgs e) =>
        e.Data.GetData(DataFormats.FileDrop) is string[] { Length: 1 } files && File.Exists(files[0]) && CursorEngine.IsCursorFile(files[0])
            ? files[0] : null;

    // ================================================================ 操作

    public void ImportFolder(string path)
    {
        try
        {
            var s = CursorEngine.ParseFolder(path);
            _imported.RemoveAll(x => x.SourceDir.Equals(s.SourceDir, StringComparison.OrdinalIgnoreCase));
            _imported.Insert(0, s);
            ReloadLibrary(select: s);
            Status($"已导入「{s.Name}」（{s.Method}，{s.Files.Count} 个指针）。检查无误后点击“应用此方案”。");
        }
        catch (Exception ex) { ShowError(ex); }
    }

    void Import_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFolderDialog { Title = "选择鼠标指针样式文件夹（也可以选上一级目录）" };
        if (dlg.ShowDialog(this) == true) ImportFolder(dlg.FolderName);
    }

    void Window_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    void Window_Drop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] { Length: > 0 } files) return;
        var p = files[0];
        if (Directory.Exists(p)) ImportFolder(p);
        else if (File.Exists(p) && Path.GetDirectoryName(p) is { } dir) ImportFolder(dir);
    }

    void Apply_Click(object sender, RoutedEventArgs e)
    {
        if (_current is null) return;
        if (!_current.IsSystemDefault)
        {
            var name = NameBox.Text.Trim();
            if (name.Length == 0) { MessageBox.Show(this, "请填写方案名称。", Title); return; }
            if (_current.Files.Count == 0) { MessageBox.Show(this, "这个方案没有任何指针文件。", Title); return; }
            _current.Name = name;
        }
        try
        {
            var applied = _current;
            var backup = CursorEngine.Apply(applied);
            _imported.RemoveAll(x => x.SourceDir.Equals(applied.SourceDir, StringComparison.OrdinalIgnoreCase));
            ReloadLibrary(selectName: applied.Name);
            Status($"已应用「{applied.Name}」。原设置已备份到 {Path.GetFileName(backup)}。");
        }
        catch (Exception ex) { ShowError(ex); }
    }

    void Reset_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var backup = CursorEngine.ResetToDefault();
            ReloadLibrary();
            Status($"已恢复 Windows 默认指针。原设置已备份到 {Path.GetFileName(backup)}。");
        }
        catch (Exception ex) { ShowError(ex); }
    }

    void Restore_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(CursorEngine.LibraryDir);
        var dlg = new OpenFileDialog
        {
            Title = "选择要还原的指针设置备份",
            Filter = "注册表备份 (*.reg)|*.reg",
            InitialDirectory = CursorEngine.LibraryDir,
        };
        if (dlg.ShowDialog(this) != true) return;
        try
        {
            CursorEngine.RestoreBackup(dlg.FileName);
            ReloadLibrary();
            Status($"已从 {Path.GetFileName(dlg.FileName)} 还原指针设置。");
        }
        catch (Exception ex) { ShowError(ex); }
    }

    void OpenLibrary_Click(object sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(CursorEngine.LibraryDir);
        Process.Start(new ProcessStartInfo("explorer.exe") { ArgumentList = { CursorEngine.LibraryDir } });
    }

    // ================================================================ 工具

    void Status(string text) => StatusText.Text = text;

    void ShowError(Exception ex)
    {
        Status("出错：" + ex.Message.Split('\n')[0]);
        MessageBox.Show(this, ex.Message, Title, MessageBoxButton.OK, MessageBoxImage.Warning);
    }
}
