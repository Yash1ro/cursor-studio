# 打包 Cursor Studio：多文件自包含发布 + 安装脚本 -> dist\CursorStudio-<版本>-win-x64.zip
# 用法: powershell -ExecutionPolicy Bypass -File tools\package.ps1
param([string]$Runtime = 'win-x64')
$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch {}

$root    = Resolve-Path (Join-Path $PSScriptRoot '..')
$csproj  = Join-Path $root 'CursorStudio.csproj'
$version = ([xml](Get-Content $csproj -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1
$name    = "CursorStudio-$version-$Runtime"
$dist    = Join-Path $root 'dist'
$stage   = Join-Path $dist $name
$zip     = Join-Path $dist "$name.zip"

$dotnet = (Get-Command dotnet -ErrorAction SilentlyContinue).Source
if (-not $dotnet) { $dotnet = Join-Path $env:ProgramFiles 'dotnet\dotnet.exe' }
if (-not (Test-Path $dotnet)) { throw '找不到 dotnet，请先安装 .NET 8 SDK。' }

Write-Host "== 打包 $name"
if (Test-Path $stage) { Remove-Item -Recurse -Force $stage }
if (Test-Path $zip)   { Remove-Item -Force $zip }

# 1. 多文件、自包含发布（自带 .NET 运行时，目标电脑无需安装）
$env:DOTNET_NOLOGO = 1; $env:DOTNET_CLI_TELEMETRY_OPTOUT = 1
& $dotnet publish $csproj -c Release -r $Runtime --self-contained true `
    -p:PublishSingleFile=false -p:DebugType=none -o (Join-Path $stage 'app')
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish 失败' }

# 2. 安装脚本、说明、命令行工具
$utf8Bom = New-Object Text.UTF8Encoding $true
foreach ($f in 'install.ps1', 'uninstall.ps1', '使用说明.txt') {
    # .ps1 / .txt 含中文，统一存为带 BOM 的 UTF-8，Windows PowerShell 5.1 和记事本才能正确识别
    $text = [IO.File]::ReadAllText((Join-Path $root "packaging\$f"))
    [IO.File]::WriteAllText((Join-Path $stage $f), $text, $utf8Bom)
}
# .bat 必须是 CRLF 换行
$bat = [IO.File]::ReadAllText((Join-Path $root 'packaging\Install.bat')) -replace "`r?`n", "`r`n"
[IO.File]::WriteAllText((Join-Path $stage 'Install.bat'), $bat, (New-Object Text.ASCIIEncoding))
$setCursor = Join-Path $root '..\SetCursor.bat'
if (Test-Path $setCursor) { Copy-Item $setCursor $stage }

# 3. 压缩
Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -CompressionLevel Optimal

$appMB = [math]::Round((Get-ChildItem -Recurse -File (Join-Path $stage 'app') | Measure-Object Length -Sum).Sum / 1MB, 1)
$zipMB = [math]::Round((Get-Item $zip).Length / 1MB, 1)
Write-Host "== 完成"
Write-Host "   目录: $stage （程序 $appMB MB）"
Write-Host "   压缩包: $zip （$zipMB MB）"
