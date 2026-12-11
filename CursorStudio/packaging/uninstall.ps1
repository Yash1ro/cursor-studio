# Cursor Studio 卸载脚本
# 只删除程序本身、快捷方式和卸载登记；不会改动当前的鼠标指针设置，
# 也不会删除方案库与备份（%LOCALAPPDATA%\CursorSchemes），以免正在使用的指针失效。
param([switch]$Quiet)
$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch {}

$AppName   = 'Cursor Studio'
$UninstKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\CursorStudio'
$InstallDir = $PSScriptRoot
if (Test-Path $UninstKey) {
    $loc = (Get-ItemProperty $UninstKey -ErrorAction SilentlyContinue).InstallLocation
    if ($loc) { $InstallDir = $loc }
}

function Say($msg, $color = 'Gray') { if (-not $Quiet) { Write-Host $msg -ForegroundColor $color } }

try {
    if (-not (Test-Path (Join-Path $InstallDir 'CursorStudio.exe'))) { throw "在 $InstallDir 没有找到 Cursor Studio，可能已经卸载。" }
    Say "正在卸载 $AppName（$InstallDir）"

    Get-Process CursorStudio -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -and $_.Path.StartsWith($InstallDir, [StringComparison]::OrdinalIgnoreCase) } |
        ForEach-Object { $_.CloseMainWindow() | Out-Null; if (-not $_.WaitForExit(3000)) { $_.Kill() } }

    Remove-Item -Recurse -Force (Join-Path ([Environment]::GetFolderPath('Programs')) $AppName) -ErrorAction SilentlyContinue
    Remove-Item -Force (Join-Path ([Environment]::GetFolderPath('Desktop')) "$AppName.lnk") -ErrorAction SilentlyContinue
    Remove-Item -Recurse -Force $UninstKey -ErrorAction SilentlyContinue

    Set-Location $env:TEMP
    Remove-Item -Recurse -Force $InstallDir

    Say "卸载完成。方案库和备份仍保留在 $env:LOCALAPPDATA\CursorSchemes，不需要可手动删除。" Green
    if (-not $Quiet) { Start-Sleep -Seconds 3 }
    exit 0
} catch {
    Say ('卸载失败: ' + $_.Exception.Message) Red
    if (-not $Quiet) { Start-Sleep -Seconds 5 }
    exit 1
}
