using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace CursorStudio.Core;

public sealed record RoleInfo(string Key, string Label);

public sealed class CursorScheme
{
    public required string Name { get; set; }
    public string SourceDir { get; set; } = "";
    public string Method { get; set; } = "";
    public bool IsSystemDefault { get; init; }
    public Dictionary<string, string> Files { get; private set; } = new(StringComparer.OrdinalIgnoreCase);

    public CursorScheme Clone()
    {
        var c = (CursorScheme)MemberwiseClone();
        c.Files = new Dictionary<string, string>(Files, StringComparer.OrdinalIgnoreCase);
        return c;
    }
}

/// <summary>指针方案的识别、应用、备份与恢复（与 SetCursor.bat 逻辑一致）。</summary>
public static partial class CursorEngine
{
    /// <summary>顺序即注册表 Schemes 方案字符串的顺序。</summary>
    public static readonly RoleInfo[] Roles =
    [
        new("Arrow", "正常选择"), new("Help", "帮助选择"), new("AppStarting", "后台运行"), new("Wait", "忙"),
        new("Crosshair", "精确选择"), new("IBeam", "文本选择"), new("NWPen", "手写"), new("No", "不可用"),
        new("SizeNS", "垂直调整大小"), new("SizeWE", "水平调整大小"), new("SizeNWSE", "对角线调整 1"),
        new("SizeNESW", "对角线调整 2"), new("SizeAll", "移动"), new("UpArrow", "候选"),
        new("Hand", "链接选择"), new("Pin", "位置选择"), new("Person", "个人选择"),
    ];

    static readonly Dictionary<string, string[]> Keywords = new()
    {
        ["Arrow"] = ["arrow", "pointer", "normal", "default", "正常"],
        ["Help"] = ["help", "帮助"],
        ["AppStarting"] = ["appstarting", "working", "work", "background", "后台"],
        ["Wait"] = ["wait", "busy", "忙"],
        ["Crosshair"] = ["crosshair", "cross", "precision", "精确"],
        ["IBeam"] = ["ibeam", "beam", "text", "文本"],
        ["NWPen"] = ["nwpen", "handwriting", "pen", "手写"],
        ["No"] = ["unavailable", "unavailiable", "unavail", "no", "不可用"],
        ["SizeNS"] = ["sizens", "vertical", "vert", "垂直"],
        ["SizeWE"] = ["sizewe", "horizontal", "horz", "水平"],
        ["SizeNWSE"] = ["sizenwse", "diagonal1", "dgn1", "对角线1"],
        ["SizeNESW"] = ["sizenesw", "diagonal2", "dgn2", "对角线2"],
        ["SizeAll"] = ["sizeall", "move", "移动"],
        ["UpArrow"] = ["uparrow", "alternate", "alt", "候选"],
        ["Hand"] = ["link", "hand", "链接"],
        ["Pin"] = ["pin", "location", "位置"],
        ["Person"] = ["person", "个人"],
    };

    static readonly Dictionary<string, string> AeroFiles = new()
    {
        ["Arrow"] = "aero_arrow.cur", ["Help"] = "aero_helpsel.cur", ["AppStarting"] = "aero_working.ani",
        ["Wait"] = "aero_busy.ani", ["NWPen"] = "aero_pen.cur", ["No"] = "aero_unavail.cur",
        ["SizeNS"] = "aero_ns.cur", ["SizeWE"] = "aero_ew.cur", ["SizeNWSE"] = "aero_nwse.cur",
        ["SizeNESW"] = "aero_nesw.cur", ["SizeAll"] = "aero_move.cur", ["UpArrow"] = "aero_up.cur",
        ["Hand"] = "aero_link.cur", ["Pin"] = "aero_pin.cur", ["Person"] = "aero_person.cur",
    };

    const string RegPath = @"Control Panel\Cursors";
    public const string SystemDefaultName = "Windows 默认";

    static readonly string SystemCursorDir =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Cursors");

    public static string LibraryDir { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CursorSchemes");

    public static bool IsCursorFile(string path) =>
        Path.GetExtension(path).ToLowerInvariant() is ".cur" or ".ani";

    // ================================================================ 识别

    public static CursorScheme ParseFolder(string dir)
    {
        dir = FindCursorDir(Path.GetFullPath(dir));
        var files = Directory.GetFiles(dir).Where(IsCursorFile).ToArray();
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string? infName = null, method = null;

        if (Directory.GetFiles(dir, "*.inf").FirstOrDefault() is { } inf)
        {
            infName = ReadInf(inf, dir, map);
            if (map.Count > 0) method = $"INF ({Path.GetFileName(inf)})";
        }
        if (map.Count == 0) { KeywordMap(files, map); if (map.Count > 0) method = "文件名关键字"; }
        if (map.Count == 0) { NumberMap(files, map); if (map.Count > 0) method = "编号顺序"; }
        if (map.Count == 0 || method is null)
            throw new InvalidOperationException("无法识别各指针文件对应的角色（没有 INF，文件名也无法识别）。");

        var scheme = new CursorScheme
        {
            Name = string.IsNullOrEmpty(infName) ? Path.GetFileName(dir) : infName,
            SourceDir = dir,
            Method = method,
        };
        foreach (var (k, v) in map) scheme.Files[k] = v;
        return scheme;
    }

    static string FindCursorDir(string dir)
    {
        if (!Directory.Exists(dir)) throw new DirectoryNotFoundException($"文件夹不存在：{dir}");
        if (Directory.GetFiles(dir).Any(IsCursorFile)) return dir;

        var hits = EnumDirs(dir, 3).Where(d => Directory.GetFiles(d).Any(IsCursorFile)).ToList();
        return hits.Count switch
        {
            0 => throw new InvalidOperationException("在该文件夹中没有找到 .cur / .ani 指针文件。"),
            1 => hits[0],
            _ => throw new InvalidOperationException("找到多个指针文件夹，请选择其中一个：\n" + string.Join("\n", hits)),
        };
    }

    static IEnumerable<string> EnumDirs(string dir, int depth)
    {
        if (depth <= 0) yield break;
        string[] subs;
        try { subs = Directory.GetDirectories(dir); } catch (IOException) { yield break; } catch (UnauthorizedAccessException) { yield break; }
        foreach (var s in subs)
        {
            yield return s;
            foreach (var x in EnumDirs(s, depth - 1)) yield return x;
        }
    }

    [GeneratedRegex(@"^\[(.+)\]$")] private static partial Regex SectionRx();
    [GeneratedRegex(@"^([^=]+?)\s*=\s*(.*)$")] private static partial Regex StringRx();
    [GeneratedRegex(@"^HKCU\s*,\s*""?Control Panel\\Cursors""?\s*,\s*""?([A-Za-z]+)""?\s*,[^,]*,\s*""?([^""]*)""?", RegexOptions.IgnoreCase)]
    private static partial Regex RegLineRx();
    [GeneratedRegex("%([^%]+)%")] private static partial Regex VarRx();

    /// <summary>读取 INF，填充映射，返回 INF 中的方案名（SCHEME_NAME）。</summary>
    static string? ReadInf(string infPath, string folder, Dictionary<string, string> map)
    {
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); // 让旧式 ANSI/GBK 编码的 INF 也能读
        var ansi = Encoding.GetEncoding(0);
        var strings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var regs = new List<(string Role, string Value)>();
        var section = "";

        foreach (var raw in File.ReadAllLines(infPath, ansi))
        {
            var l = raw.Trim();
            if (l.Length == 0 || l.StartsWith(';')) continue;
            if (SectionRx().Match(l) is { Success: true } sm) { section = sm.Groups[1].Value.Trim().ToLowerInvariant(); continue; }
            if (section == "strings")
            {
                if (StringRx().Match(l) is { Success: true } m) strings[m.Groups[1].Value.Trim()] = m.Groups[2].Value.Trim().Trim('"');
                continue;
            }
            if (RegLineRx().Match(l) is { Success: true } rm) regs.Add((rm.Groups[1].Value, rm.Groups[2].Value));
        }

        foreach (var (roleName, value) in regs)
        {
            var role = Roles.FirstOrDefault(r => r.Key.Equals(roleName, StringComparison.OrdinalIgnoreCase));
            if (role is null) continue;
            var leaf = VarRx().Replace(value.Split('\\')[^1],
                m => strings.TryGetValue(m.Groups[1].Value, out var v) ? v : m.Value);
            if (leaf.Length == 0 || leaf.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) continue;
            var f = Path.Combine(folder, leaf);
            if (File.Exists(f)) map[role.Key] = f;
        }

        return strings.GetValueOrDefault("SCHEME_NAME");
    }

    static void KeywordMap(string[] files, Dictionary<string, string> map)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static string BaseName(string f) => Path.GetFileNameWithoutExtension(f).ToLowerInvariant();

        // 第一轮：文件名完全等于关键字
        foreach (var r in Roles)
            foreach (var k in Keywords[r.Key])
            {
                if (map.ContainsKey(r.Key)) break;
                if (files.FirstOrDefault(f => !used.Contains(f) && BaseName(f) == k) is { } hit)
                {
                    map[r.Key] = hit;
                    used.Add(hit);
                }
            }

        // 第二轮：文件名包含关键字，长关键字优先（避免 hand / handwriting 混淆）
        var pairs = Roles
            .SelectMany(r => Keywords[r.Key]
                .Where(k => k.Length >= 3 || k.Any(c => c > 127))
                .Select(k => (Role: r.Key, Word: k)))
            .OrderByDescending(p => p.Word.Length);
        foreach (var (role, word) in pairs)
        {
            if (map.ContainsKey(role)) continue;
            if (files.FirstOrDefault(f => !used.Contains(f) && BaseName(f).Contains(word)) is { } hit)
            {
                map[role] = hit;
                used.Add(hit);
            }
        }
    }

    static void NumberMap(string[] files, Dictionary<string, string> map)
    {
        foreach (var f in files)
            if (int.TryParse(Path.GetFileNameWithoutExtension(f), out var i) && i >= 1 && i <= Roles.Length)
                map[Roles[i - 1].Key] = f;
    }

    // ================================================================ 读取系统

    public static string? DefaultFile(string role) =>
        AeroFiles.TryGetValue(role, out var leaf) && Path.Combine(SystemCursorDir, leaf) is var p && File.Exists(p) ? p : null;

    public static CursorScheme SystemDefaultScheme()
    {
        var s = new CursorScheme { Name = SystemDefaultName, Method = "系统自带", IsSystemDefault = true, SourceDir = SystemCursorDir };
        foreach (var r in Roles)
            if (DefaultFile(r.Key) is { } p) s.Files[r.Key] = p;
        return s;
    }

    public static List<CursorScheme> LoadRegisteredSchemes()
    {
        var list = new List<CursorScheme>();
        using var k = Registry.CurrentUser.OpenSubKey(RegPath + @"\Schemes");
        if (k is null) return list;

        foreach (var name in k.GetValueNames())
        {
            if (string.IsNullOrEmpty(name) || k.GetValue(name) is not string { Length: > 0 } v) continue;
            var s = new CursorScheme { Name = name, Method = "已注册方案" };
            var parts = v.Split(',');
            for (int i = 0; i < parts.Length && i < Roles.Length; i++)
            {
                var p = Environment.ExpandEnvironmentVariables(parts[i].Trim());
                if (p.Length > 0 && File.Exists(p)) s.Files[Roles[i].Key] = p;
            }
            if (s.Files.Count == 0) continue;
            s.SourceDir = Path.GetDirectoryName(s.Files.Values.First()) ?? "";
            list.Add(s);
        }
        return [.. list.OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    public static string CurrentSchemeName()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RegPath);
        if (k is null || k.GetValue("Scheme Source") is 2) return SystemDefaultName;
        return k.GetValue("") is string { Length: > 0 } v ? v : SystemDefaultName;
    }

    // ================================================================ 写入系统

    /// <summary>应用方案：复制文件到方案库、写注册表、注册到方案列表、立即刷新。返回备份文件路径。</summary>
    public static string Apply(CursorScheme scheme)
    {
        if (scheme.IsSystemDefault) return ResetToDefault();

        var name = scheme.Name.Trim();
        var target = Path.Combine(LibraryDir, SafeName(name));
        Directory.CreateDirectory(target);

        // 先全部读入内存再写，避免同一目录内互换文件时相互覆盖
        var data = scheme.Files
            .Select(kv => (Role: kv.Key, Bytes: File.ReadAllBytes(kv.Value), Ext: Path.GetExtension(kv.Value).ToLowerInvariant()))
            .ToList();
        var full = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (role, bytes, ext) in data)
        {
            var dest = Path.Combine(target, role + ext);
            File.WriteAllBytes(dest, bytes);
            full[role] = dest;
        }

        var backup = Backup();
        WriteCursorValues(full, name, source: 1);
        using (var k = Registry.CurrentUser.CreateSubKey(RegPath + @"\Schemes"))
            k.SetValue(name, string.Join(",", Roles.Select(r => full.GetValueOrDefault(r.Key, ""))), RegistryValueKind.ExpandString);
        Refresh();
        return backup;
    }

    public static string ResetToDefault()
    {
        var map = AeroFiles
            .Where(kv => DefaultFile(kv.Key) is not null)
            .ToDictionary(kv => kv.Key, kv => @"%SystemRoot%\cursors\" + kv.Value, StringComparer.OrdinalIgnoreCase);
        var backup = Backup();
        WriteCursorValues(map, "Windows Default", source: 2);
        Refresh();
        return backup;
    }

    public static void RestoreBackup(string regFile)
    {
        RunReg("import", regFile);
        Refresh();
    }

    public static string Backup()
    {
        Directory.CreateDirectory(LibraryDir);
        var file = Path.Combine(LibraryDir, $"backup_{DateTime.Now:yyyyMMdd_HHmmss}.reg");
        RunReg("export", @"HKCU\" + RegPath, file, "/y");
        return file;
    }

    static void WriteCursorValues(Dictionary<string, string> files, string name, int source)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RegPath);
        foreach (var r in Roles)
            k.SetValue(r.Key, files.GetValueOrDefault(r.Key, ""), RegistryValueKind.ExpandString);
        k.SetValue("", name);
        k.SetValue("Scheme Source", source, RegistryValueKind.DWord);
    }

    static void RunReg(params string[] args)
    {
        var psi = new ProcessStartInfo("reg.exe") { CreateNoWindow = true, UseShellExecute = false };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("无法启动 reg.exe");
        p.WaitForExit();
        if (p.ExitCode != 0) throw new InvalidOperationException($"reg.exe {string.Join(' ', args)} 执行失败（代码 {p.ExitCode}）");
    }

    public static string SafeName(string name) =>
        string.Concat(name.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c)).Trim();

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool SystemParametersInfo(uint action, uint param, IntPtr vparam, uint winIni);

    const uint SPI_SETCURSORS = 0x57, SPIF_UPDATEINIFILE = 1, SPIF_SENDCHANGE = 2;

    static void Refresh() => SystemParametersInfo(SPI_SETCURSORS, 0, IntPtr.Zero, SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);
}
