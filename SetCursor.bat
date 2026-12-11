<# : ---- 批处理部分（PowerShell 会把这一段当作注释）----
@echo off
setlocal
set "CUR_SELF=%~f0"
set "CUR_DIR="
set "CUR_NAME="
set "CUR_MODE=apply"
set "CUR_COPY=1"

:parse
if "%~1"=="" goto run
if /i "%~1"=="/?"      (set "CUR_MODE=help"  & shift & goto parse)
if /i "%~1"=="-h"      (set "CUR_MODE=help"  & shift & goto parse)
if /i "%~1"=="/help"   (set "CUR_MODE=help"  & shift & goto parse)
if /i "%~1"=="/dry"    (set "CUR_MODE=dry"   & shift & goto parse)
if /i "%~1"=="/reset"  (set "CUR_MODE=reset" & shift & goto parse)
if /i "%~1"=="/nocopy" (set "CUR_COPY=0"     & shift & goto parse)
if /i "%~1"=="/name"   (set "CUR_NAME=%~2"   & shift & shift & goto parse)
set "CUR_DIR=%~1"
shift
goto parse

:run
if not defined CUR_DIR set "CUR_DIR=%CD%"
powershell -NoProfile -ExecutionPolicy Bypass -Command "iex ([IO.File]::ReadAllText($env:CUR_SELF, [Text.Encoding]::UTF8))"
set "RC=%errorlevel%"
exit /b %RC%
#>

# ================= PowerShell 部分 =================
$ErrorActionPreference = 'Stop'
try { [Console]::OutputEncoding = [Text.Encoding]::UTF8 } catch {}

# 注册表中的指针角色（顺序即 Schemes 方案字符串的顺序）
$Roles = 'Arrow','Help','AppStarting','Wait','Crosshair','IBeam','NWPen','No',
         'SizeNS','SizeWE','SizeNWSE','SizeNESW','SizeAll','UpArrow','Hand','Pin','Person'
$RoleDesc = @{
  Arrow='正常选择'; Help='帮助选择'; AppStarting='后台运行'; Wait='忙'; Crosshair='精确选择'
  IBeam='文本选择'; NWPen='手写'; No='不可用'; SizeNS='垂直调整大小'; SizeWE='水平调整大小'
  SizeNWSE='对角线调整1'; SizeNESW='对角线调整2'; SizeAll='移动'; UpArrow='候选'
  Hand='链接选择'; Pin='位置选择'; Person='个人选择'
}
# 文件名关键字（无 INF 时使用）
$Keywords = @{
  Arrow=@('arrow','pointer','normal','default','正常'); Help=@('help','帮助')
  AppStarting=@('appstarting','working','work','background','后台'); Wait=@('wait','busy','忙')
  Crosshair=@('crosshair','cross','precision','精确'); IBeam=@('ibeam','beam','text','文本')
  NWPen=@('nwpen','handwriting','pen','手写'); No=@('unavailable','unavailiable','unavail','no','不可用')
  SizeNS=@('sizens','vertical','vert','垂直'); SizeWE=@('sizewe','horizontal','horz','水平')
  SizeNWSE=@('sizenwse','diagonal1','dgn1','对角线1'); SizeNESW=@('sizenesw','diagonal2','dgn2','对角线2')
  SizeAll=@('sizeall','move','移动'); UpArrow=@('uparrow','alternate','alt','候选')
  Hand=@('link','hand','链接'); Pin=@('pin','location','位置'); Person=@('person','个人')
}
$RegKey = 'HKCU:\Control Panel\Cursors'

# 由资源管理器双击/拖放启动时，结束前暂停，方便查看结果
function Exit-Script([int]$code) {
  try {
    $cmdPid = (Get-CimInstance Win32_Process -Filter "ProcessId=$PID").ParentProcessId
    $ppid   = (Get-CimInstance Win32_Process -Filter "ProcessId=$cmdPid").ParentProcessId
    if ((Get-Process -Id $ppid -ErrorAction SilentlyContinue).Name -eq 'explorer') { Read-Host '按回车键退出' | Out-Null }
  } catch {}
  exit $code
}

function Show-Help {
@'
用法: SetCursor.bat [文件夹] [/name 方案名] [/nocopy] [/dry]
      SetCursor.bat /reset

  文件夹      鼠标指针样式文件夹（含 .cur/.ani，可带 .inf）。
              也可以给上一级目录，脚本会自动查找唯一的指针子文件夹。
              省略时使用当前目录。可直接把文件夹拖到本脚本图标上。
  /name 名称  指定方案名（默认取 INF 中的 SCHEME_NAME，否则取文件夹名）
  /nocopy     不复制文件，直接引用原文件夹（之后不要移动/删除该文件夹）
  /dry        只显示识别出的映射，不修改系统
  /reset      恢复 Windows 默认指针
  /?          显示本帮助

识别顺序: INF 安装文件 -> 文件名关键字 -> 编号顺序(01~17)
'@ | Write-Host
}

function Update-Cursors {
  if (-not ('W32.Cur' -as [type])) {
    Add-Type -Namespace W32 -Name Cur -MemberDefinition '[DllImport("user32.dll")] public static extern bool SystemParametersInfo(uint a, uint b, System.IntPtr c, uint d);'
  }
  [W32.Cur]::SystemParametersInfo(0x57, 0, [IntPtr]::Zero, 3) | Out-Null   # SPI_SETCURSORS
}

function Backup-Cursors {
  $dir = Join-Path $env:LOCALAPPDATA 'CursorSchemes'
  New-Item -ItemType Directory -Force -Path $dir | Out-Null
  $file = Join-Path $dir ('backup_' + (Get-Date -Format 'yyyyMMdd_HHmmss') + '.reg')
  & reg.exe export 'HKCU\Control Panel\Cursors' $file /y | Out-Null
  Write-Host "已备份当前指针设置: $file （双击可还原）"
}

function Set-CursorValues($map, $name, $source) {
  foreach ($r in $Roles) {
    $v = if ($map.ContainsKey($r)) { $map[$r] } else { '' }
    New-ItemProperty -Path $RegKey -Name $r -Value $v -PropertyType ExpandString -Force | Out-Null
  }
  Set-ItemProperty -Path $RegKey -Name '(default)' -Value $name
  New-ItemProperty -Path $RegKey -Name 'Scheme Source' -Value $source -PropertyType DWord -Force | Out-Null
}

function Get-CursorFiles($d) {
  @(Get-ChildItem -LiteralPath $d -File | Where-Object { $_.Extension -in '.cur', '.ani' })
}

function Read-InfMap($infPath, $folder) {
  $strings = @{}; $regs = @(); $section = ''
  foreach ($raw in Get-Content -LiteralPath $infPath) {
    $l = $raw.Trim()
    if (-not $l -or $l.StartsWith(';')) { continue }
    if ($l -match '^\[(.+)\]$') { $section = $Matches[1].Trim().ToLower(); continue }
    if ($section -eq 'strings' -and $l -match '^([^=]+?)\s*=\s*(.*)$') {
      $strings[$Matches[1].Trim().ToLower()] = $Matches[2].Trim().Trim('"')
    } elseif ($l -match '^HKCU\s*,\s*"?Control Panel\\Cursors"?\s*,\s*"?([A-Za-z]+)"?\s*,[^,]*,\s*"?([^"]*)"?') {
      $regs += ,@($Matches[1], $Matches[2])
    }
  }
  $map = @{}
  foreach ($pair in $regs) {
    $role = $Roles | Where-Object { $_ -eq $pair[0] } | Select-Object -First 1
    if (-not $role) { continue }
    $leaf = ($pair[1] -split '\\')[-1]
    $leaf = [regex]::Replace($leaf, '%([^%]+)%', { param($m)
      $k = $m.Groups[1].Value.ToLower(); if ($strings.ContainsKey($k)) { $strings[$k] } else { $m.Value } })
    $f = Join-Path $folder $leaf
    if ($leaf -and (Test-Path -LiteralPath $f -PathType Leaf)) { $map[$role] = (Get-Item -LiteralPath $f).Name }
  }
  [pscustomobject]@{ Map = $map; Name = $strings['scheme_name'] }
}

function Get-KeywordMap($files) {
  $map = @{}; $used = @{}
  # 第一轮：文件名完全等于关键字
  foreach ($r in $Roles) { foreach ($k in $Keywords[$r]) {
    $hit = $files | Where-Object { -not $used[$_.Name] -and $_.BaseName.ToLower() -eq $k } | Select-Object -First 1
    if ($hit -and -not $map[$r]) { $map[$r] = $hit.Name; $used[$hit.Name] = 1 }
  } }
  # 第二轮：文件名包含关键字（长关键字优先，避免 hand / handwriting 混淆）
  $pairs = foreach ($r in $Roles) { foreach ($k in $Keywords[$r]) { if ($k.Length -ge 3 -or $k -match '[^\x00-\x7f]') { [pscustomobject]@{ R = $r; K = $k } } } }
  foreach ($p in ($pairs | Sort-Object { $_.K.Length } -Descending)) {
    if ($map[$p.R]) { continue }
    $hit = $files | Where-Object { -not $used[$_.Name] -and $_.BaseName.ToLower().Contains($p.K) } | Select-Object -First 1
    if ($hit) { $map[$p.R] = $hit.Name; $used[$hit.Name] = 1 }
  }
  $map
}

function Get-NumberMap($files) {
  $map = @{}
  foreach ($f in $files) {
    if ($f.BaseName -match '^\d+$') {
      $i = [int]$f.BaseName
      if ($i -ge 1 -and $i -le $Roles.Count) { $map[$Roles[$i - 1]] = $f.Name }
    }
  }
  $map
}

# ------------------------- 主流程 -------------------------
try {
  switch ($env:CUR_MODE) {
    'help'  { Show-Help; Exit-Script 0 }
    'reset' {
      $base = Join-Path $env:SystemRoot 'Cursors'
      $aero = @{ Arrow='aero_arrow.cur'; Help='aero_helpsel.cur'; AppStarting='aero_working.ani'; Wait='aero_busy.ani'
                 NWPen='aero_pen.cur'; No='aero_unavail.cur'; SizeNS='aero_ns.cur'; SizeWE='aero_ew.cur'
                 SizeNWSE='aero_nwse.cur'; SizeNESW='aero_nesw.cur'; SizeAll='aero_move.cur'; UpArrow='aero_up.cur'
                 Hand='aero_link.cur'; Pin='aero_pin.cur'; Person='aero_person.cur' }
      $map = @{}
      foreach ($r in $aero.Keys) { if (Test-Path (Join-Path $base $aero[$r])) { $map[$r] = '%SystemRoot%\cursors\' + $aero[$r] } }
      Backup-Cursors
      Set-CursorValues $map 'Windows Default' 2
      Update-Cursors
      Write-Host '已恢复 Windows 默认指针。' -ForegroundColor Green
      Exit-Script 0
    }
  }

  # 1. 定位指针文件夹
  $dir = $env:CUR_DIR.Trim().TrimEnd('\')
  if ($dir -match '^[A-Za-z]:$') { $dir += '\' }
  if (-not (Test-Path -LiteralPath $dir -PathType Container)) { throw "文件夹不存在: $dir" }
  $dir = (Resolve-Path -LiteralPath $dir).ProviderPath
  if ((Get-CursorFiles $dir).Count -eq 0) {
    $subs = @(Get-ChildItem -LiteralPath $dir -Directory -Recurse -Depth 2 | Where-Object { (Get-CursorFiles $_.FullName).Count -gt 0 })
    if ($subs.Count -eq 0) { throw "在 $dir 中没有找到 .cur / .ani 指针文件" }
    if ($subs.Count -gt 1) { throw ("找到多个指针文件夹，请指定其中一个:`n  " + (($subs | ForEach-Object FullName) -join "`n  ")) }
    $dir = $subs[0].FullName
  }
  $files = Get-CursorFiles $dir
  Write-Host "指针文件夹: $dir"

  # 2. 识别映射
  $map = @{}; $infName = $null; $method = ''
  $inf = Get-ChildItem -LiteralPath $dir -Filter *.inf -File | Select-Object -First 1
  if ($inf) {
    $r = Read-InfMap $inf.FullName $dir
    $map = $r.Map; $infName = $r.Name; $method = "INF ($($inf.Name))"
  }
  if ($map.Count -eq 0) { $map = Get-KeywordMap $files; $method = '文件名关键字' }
  if ($map.Count -eq 0) { $map = Get-NumberMap $files;  $method = '编号顺序' }
  if ($map.Count -eq 0) { throw '无法识别各指针文件对应的角色（没有 INF，文件名也无法识别）' }

  $name = if ($env:CUR_NAME) { $env:CUR_NAME } elseif ($infName) { $infName } else { Split-Path $dir -Leaf }
  $safe = ($name -replace '[\\/:*?"<>|]', '_').Trim()
  Write-Host "方案名称:   $name"
  Write-Host "识别方式:   $method`n"
  foreach ($r in $Roles) {
    $f = if ($map[$r]) { $map[$r] } else { '(未提供，使用系统默认)' }
    Write-Host ('  {0,-12} {1,-10} {2}' -f $r, $RoleDesc[$r], $f)
  }
  Write-Host ''
  if ($env:CUR_MODE -eq 'dry') { Write-Host '[/dry] 仅预览，未修改系统。' -ForegroundColor Yellow; Exit-Script 0 }

  # 3. 复制文件
  $target = $dir
  if ($env:CUR_COPY -eq '1') {
    $target = Join-Path (Join-Path $env:LOCALAPPDATA 'CursorSchemes') $safe
    if ($target -ne $dir) {
      New-Item -ItemType Directory -Force -Path $target | Out-Null
      $files | Copy-Item -Destination $target -Force
      Write-Host "已复制指针文件到: $target"
    }
  }

  # 4. 写注册表并刷新
  Backup-Cursors
  $full = @{}
  foreach ($r in $map.Keys) { $full[$r] = Join-Path $target $map[$r] }
  Set-CursorValues $full $name 1
  $schemes = Join-Path $RegKey 'Schemes'
  if (-not (Test-Path $schemes)) { New-Item -Path $schemes -Force | Out-Null }
  $schemeStr = ($Roles | ForEach-Object { if ($full[$_]) { $full[$_] } else { '' } }) -join ','
  New-ItemProperty -Path $schemes -Name $name -Value $schemeStr -PropertyType ExpandString -Force | Out-Null
  Update-Cursors
  Write-Host "鼠标指针已切换为 [$name]，并已保存到 [鼠标属性 - 指针] 方案列表。" -ForegroundColor Green
  Exit-Script 0
} catch {
  Write-Host ('错误: ' + $_.Exception.Message) -ForegroundColor Red
  Exit-Script 1
}
