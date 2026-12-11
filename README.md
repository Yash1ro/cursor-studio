<p align="center">
  <img src="CursorStudio/Assets/icon-256.png" width="128" alt="Cursor Studio 图标">
</p>

<h1 align="center">Cursor Studio</h1>

<p align="center">Windows 10 / 11 鼠标指针方案一键切换工具</p>

---

Windows 自带的"鼠标属性"里更换指针，要 17 种状态一个一个选文件，非常麻烦。
这个项目提供两种一键切换的方式：

| | 说明 |
|---|---|
| **Cursor Studio**（图形界面） | 导入指针文件夹 → 预览所有指针（含动画）→ 一键应用；支持单独替换某个指针、鼠标悬停试用、备份还原 |
| **SetCursor.bat**（命令行） | 单个脚本，一条命令应用整个指针文件夹，适合批量或自动化 |

两者都**不需要管理员权限**，只修改当前用户的设置，应用前会自动备份原有设置。

## 下载

到 [Releases](../../releases/latest) 下载 `CursorStudio-<版本>-win-x64.zip`，解压后：

- **免安装**：双击 `app\CursorStudio.exe`
- **安装**：双击 `Install.bat`（创建开始菜单/桌面快捷方式，可在"设置 > 应用"中卸载）

已自带 .NET 运行时，目标电脑无需安装任何依赖。

## 指针文件夹如何识别

指针包只要是一个装有 `.cur` / `.ani` 文件的文件夹即可（也可以选它的上一级目录），按以下顺序识别每个文件对应的指针角色：

1. **INF 安装文件**：读取指针包自带的 `.inf`（最准确）
2. **文件名关键字**：如 `Normal`、`Busy`、`Link`、`Handwriting`、`正常`、`忙` 等
3. **编号顺序**：`01`~`17` 按 Windows 方案顺序对应

## 命令行脚本 SetCursor.bat

```bat
SetCursor.bat "D:\Cursors\MyTheme"            应用该文件夹中的指针方案
SetCursor.bat "D:\Cursors\MyTheme" /dry       只预览识别结果，不修改系统
SetCursor.bat "D:\Cursors\MyTheme" /name 名称  指定方案名
SetCursor.bat "D:\Cursors\MyTheme" /nocopy    直接引用原文件夹，不复制
SetCursor.bat /reset                          恢复 Windows 默认指针
SetCursor.bat /?                              查看帮助
```

也可以把指针文件夹直接拖到 `SetCursor.bat` 图标上。

## 从源码构建

需要 [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)。

```powershell
cd CursorStudio
dotnet run                                                  # 调试运行
powershell -ExecutionPolicy Bypass -File tools\package.ps1  # 打包发布用的 zip
```

项目结构、图标生成等细节见 [CursorStudio/README.md](CursorStudio/README.md)。

## 数据位置

- 已应用的方案文件：`%LOCALAPPDATA%\CursorSchemes\<方案名>\`
- 设置备份：`%LOCALAPPDATA%\CursorSchemes\backup_*.reg`（双击即可还原）

## 许可证

本项目以 [MIT 许可证](LICENSE) 发布。指针素材不包含在本仓库中，其版权归原作者所有。
