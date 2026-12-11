# Cursor Studio 安装脚本（按当前用户安装，不需要管理员权限）
# 用法: 双击 Install.bat，或
#       powershell -ExecutionPolicy Bypass -File install.ps1 [-InstallDir 目录] [-NoDesktopShortcut] [-Quiet]
param(
    [string]$InstallDir = (Join-Path $env:LOCALAPPDATA 'Programs\CursorStudio'),
    [switch]$NoDesktopShortcut,
    [switch]$Quiet
)
$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch {}

$AppName   = 'Cursor Studio'
$ExeName   = 'CursorStudio.exe'
$UninstKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\CursorStudio'
$SourceApp = Join-Path $PSScriptRoot 'app'
$StartDir  = Join-Path ([Environment]::GetFolderPath('Programs')) $AppName

function Say($msg, $color = 'Gray') { if (-not $Quiet) { Write-Host $msg -ForegroundColor $color } }

function New-Shortcut([string]$path, [string]$target, [string]$arguments = '', [string]$icon = $target, [string]$desc = '') {
    $sh = New-Object -ComObject WScript.Shell
    $lnk = $sh.CreateShortcut($path)
    $lnk.TargetPath = $target
    $lnk.Arguments = $arguments
    $lnk.WorkingDirectory = Split-Path $target
    $lnk.IconLocation = "$icon,0"
    $lnk.Description = $desc
    $lnk.Save()
}

try {
    if (-not (Test-Path (Join-Path $SourceApp $ExeName))) { throw "找不到程序文件：$SourceApp\$ExeName（请先完整解压压缩包）" }
    $version = (Get-Item (Join-Path $SourceApp $ExeName)).VersionInfo.ProductVersion -replace '\+.*$', ''
    Say "正在安装 $AppName $version"
    Say "安装位置: $InstallDir"

    # 1. 关闭正在运行的旧版本
    Get-Process CursorStudio -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -and $_.Path.StartsWith($InstallDir, [StringComparison]::OrdinalIgnoreCase) } |
        ForEach-Object { Say '正在关闭运行中的旧版本...'; $_.CloseMainWindow() | Out-Null; if (-not $_.WaitForExit(3000)) { $_.Kill() } }

    # 2. 复制文件（先清空旧版本，避免残留）
    if (Test-Path $InstallDir) { Remove-Item -Recurse -Force (Join-Path $InstallDir '*') }
    New-Item -ItemType Directory -Force -Path $InstallDir | Out-Null
    Copy-Item -Recurse -Force (Join-Path $SourceApp '*') $InstallDir
    Copy-Item -Force (Join-Path $PSScriptRoot 'uninstall.ps1') $InstallDir
    $exe = Join-Path $InstallDir $ExeName

    # 3. 快捷方式
    New-Item -ItemType Directory -Force -Path $StartDir | Out-Null
    New-Shortcut (Join-Path $StartDir "$AppName.lnk") $exe '' $exe '鼠标指针方案管理'
    New-Shortcut (Join-Path $StartDir "卸载 $AppName.lnk") "$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe" `
        "-NoProfile -ExecutionPolicy Bypass -File `"$InstallDir\uninstall.ps1`"" $exe "卸载 $AppName"
    if (-not $NoDesktopShortcut) {
        New-Shortcut (Join-Path ([Environment]::GetFolderPath('Desktop')) "$AppName.lnk") $exe '' $exe '鼠标指针方案管理'
    }

    # 4. 注册到"设置 > 应用"列表，方便从系统里卸载
    $sizeKB = [int]((Get-ChildItem -Recurse -File $InstallDir | Measure-Object Length -Sum).Sum / 1KB)
    New-Item -Path $UninstKey -Force | Out-Null
    $vals = @{
        DisplayName     = $AppName
        DisplayVersion  = $version
        Publisher       = 'Cursor Studio'
        DisplayIcon     = $exe
        InstallLocation = $InstallDir
        InstallDate     = (Get-Date -Format 'yyyyMMdd')
        UninstallString = "`"$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe`" -NoProfile -ExecutionPolicy Bypass -File `"$InstallDir\uninstall.ps1`""
        QuietUninstallString = "`"$env:SystemRoot\System32\WindowsPowerShell\v1.0\powershell.exe`" -NoProfile -ExecutionPolicy Bypass -File `"$InstallDir\uninstall.ps1`" -Quiet"
    }
    foreach ($k in $vals.Keys) { New-ItemProperty -Path $UninstKey -Name $k -Value $vals[$k] -PropertyType String -Force | Out-Null }
    New-ItemProperty -Path $UninstKey -Name EstimatedSize -Value $sizeKB -PropertyType DWord -Force | Out-Null
    New-ItemProperty -Path $UninstKey -Name NoModify -Value 1 -PropertyType DWord -Force | Out-Null
    New-ItemProperty -Path $UninstKey -Name NoRepair -Value 1 -PropertyType DWord -Force | Out-Null

    $where = if ($NoDesktopShortcut) { '开始菜单' } else { '开始菜单或桌面' }
    Say "安装完成。可以从$where打开 $AppName。" Green
    exit 0
} catch {
    Say ('安装失败: ' + $_.Exception.Message) Red
    exit 1
}
