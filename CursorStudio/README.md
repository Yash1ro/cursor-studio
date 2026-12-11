# Cursor Studio

Windows 10/11 鼠标指针方案管理工具（.NET 8 WPF）。

## 目录结构

| 路径 | 作用 |
|---|---|
| `Core/CursorEngine.cs` | 识别指针文件夹（INF → 文件名关键字 → 编号），应用/备份/还原方案 |
| `Core/CursorRenderer.cs` | 把 .cur / .ani 渲染成预览图，解析 .ani 动画帧与速率 |
| `ViewModels.cs` | 方案列表项、指针格子的数据绑定模型 |
| `MainWindow.xaml(.cs)` | 主界面 |
| `App.xaml(.cs)` | 样式资源、启动参数、自检模式 |

## 开发

```powershell
dotnet run                      # 调试运行
dotnet build -c Release         # 编译
```

## 发布

```powershell
# 单个 exe（约 200 KB），目标电脑需安装 .NET 8 桌面运行时
dotnet publish -c Release -r win-x64 --self-contained false -o publish

# 单个 exe（约 60–70 MB），目标电脑无需安装任何运行时（首次会从 nuget.org 下载运行时包）
dotnet publish -c Release -r win-x64 --self-contained true -o publish-standalone
```

## 打包分发（推荐）

```powershell
powershell -ExecutionPolicy Bypass -File tools\package.ps1
```

生成 `dist\CursorStudio-<版本>-win-x64.zip`（约 60 MB），解压后：

| 文件 | 作用 |
|---|---|
| `app\` | 多文件、自带 .NET 运行时的程序，双击 `CursorStudio.exe` 即可免安装使用 |
| `Install.bat` / `install.ps1` | 按当前用户安装到 `%LOCALAPPDATA%\Programs\CursorStudio`，创建开始菜单和桌面快捷方式，登记到"设置 > 应用"（无需管理员） |
| `uninstall.ps1` | 卸载（也可从"设置 > 应用"或开始菜单卸载），保留方案库和备份 |
| `SetCursor.bat` | 不带界面的命令行切换脚本 |
| `使用说明.txt` | 给最终用户看的说明 |

安装脚本参数：`-InstallDir 目录`、`-NoDesktopShortcut`、`-Quiet`。安装/卸载脚本源文件在 `packaging\`。

## 应用图标

图标由 `tools/make-icon.ps1` 用矢量绘制生成，输出到 `Assets/`：

- `app.ico`：16 个尺寸（16–256 px），覆盖 Windows 100%–350% 缩放下的标题栏、任务栏、资源管理器各视图
- `icon-256.png` / `icon-1024.png`：大图，可用于商店页、文档等

图案是三个风格不同、边线互相平行的指针（纸飞机 / Mac 箭头 / 经典箭头），表示"多套指针样式一键切换"。16–28 px 使用简化的双指针版本（纸飞机 + 经典箭头），保证小尺寸清晰。修改颜色或形状后重新运行：

```powershell
powershell -ExecutionPolicy Bypass -File tools\make-icon.ps1
```

## 命令行参数

```text
CursorStudio.exe [文件夹]                       启动时导入该文件夹（也可把文件夹拖到 exe 上）
CursorStudio.exe --render 文件夹 输出目录        自检：识别并渲染每个指针为 PNG，结果写入 report.txt
CursorStudio.exe --screenshot 输出.png [文件夹]  自检：启动界面、截图后退出
```
