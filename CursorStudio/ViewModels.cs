using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using CursorStudio.Core;

namespace CursorStudio;

public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

/// <summary>左侧方案库中的一项。</summary>
public sealed class SchemeItem(CursorScheme scheme, bool isActive)
{
    public CursorScheme Scheme { get; } = scheme;
    public bool IsActive { get; } = isActive;
    public string Name => Scheme.Name;
    public string Summary => $"{Scheme.Method} · {Scheme.Files.Count} 个指针";
}

/// <summary>右侧 17 个指针格子之一。</summary>
public sealed class TileViewModel(RoleInfo role) : Observable
{
    public RoleInfo Role { get; } = role;
    public string Label => Role.Label;
    public string Key => Role.Key;

    string _fileName = "";
    public string FileName { get => _fileName; set => Set(ref _fileName, value); }

    ImageSource? _preview;
    public ImageSource? Preview { get => _preview; set => Set(ref _preview, value); }

    double _previewOpacity = 1;
    public double PreviewOpacity { get => _previewOpacity; set => Set(ref _previewOpacity, value); }

    string _toolTip = "";
    public string ToolTip { get => _toolTip; set => Set(ref _toolTip, value); }

    Cursor? _trialCursor;
    /// <summary>鼠标停在格子上时显示的指针（试用）。</summary>
    public Cursor? TrialCursor { get => _trialCursor; set => Set(ref _trialCursor, value); }

    // ---- 动画状态
    IReadOnlyList<BitmapSource>? _frames;
    IReadOnlyList<int> _delays = [];
    int _index, _elapsed;

    public void SetFrames(CursorFrames? f)
    {
        _frames = f?.Frames;
        _delays = f?.DelaysMs ?? [];
        _index = _elapsed = 0;
        Preview = _frames is { Count: > 0 } ? _frames[0] : null;
    }

    /// <summary>推进动画；返回是否换帧。</summary>
    public void Tick(int ms)
    {
        if (_frames is not { Count: > 1 }) return;
        _elapsed += ms;
        for (int guard = 0; _elapsed >= _delays[_index] && guard < _frames.Count; guard++)
        {
            _elapsed -= _delays[_index];
            _index = (_index + 1) % _frames.Count;
        }
        Preview = _frames[_index];
    }
}
