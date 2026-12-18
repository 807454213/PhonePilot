$ErrorActionPreference = 'Stop'
$phonePackage = Split-Path $PSScriptRoot -Parent
foreach ($name in @('PhonePilot.exe', 'mirror.ico', '使用说明.txt')) {
    if (-not (Test-Path -LiteralPath (Join-Path $phonePackage $name) -PathType Leaf)) {
        throw "缺少 $name。请先运行 编译.ps1，或完整解压发布包。"
    }
}
$phoneInstall = Join-Path $env:LOCALAPPDATA 'XiaomiMirror'
$phoneExecutable = Join-Path $phoneInstall 'PhonePilot.exe'
$phoneLegacyExecutable = Join-Path $phoneInstall 'XiaomiMirror.exe'
$phoneRunning = Get-CimInstance Win32_Process -Filter "Name='PhonePilot.exe' OR Name='XiaomiMirror.exe'" | Where-Object { $_.ExecutablePath -in @($phoneExecutable,$phoneLegacyExecutable) }
if ($phoneRunning) { throw '请先关闭手机智控的聊天窗口和投屏窗口，再运行安装。手机连接和设置会保留。' }
New-Item -ItemType Directory -Path $phoneInstall -Force | Out-Null
if ((Test-Path -LiteralPath $phoneExecutable) -or (Test-Path -LiteralPath $phoneLegacyExecutable)) {
    $phoneBackup = Join-Path $phoneInstall ('backups\' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
    New-Item -ItemType Directory -Path $phoneBackup -Force | Out-Null
    foreach ($phonePrevious in @($phoneExecutable, $phoneLegacyExecutable, (Join-Path $phoneInstall '使用说明.txt'), (Join-Path $phoneInstall 'mirror.ico'))) {
        if (Test-Path -LiteralPath $phonePrevious) { Copy-Item -LiteralPath $phonePrevious -Destination $phoneBackup }
    }
}
foreach ($phoneName in @('PhonePilot.exe','mirror.ico','使用说明.txt')) {
    Copy-Item -LiteralPath (Join-Path $phonePackage $phoneName) -Destination (Join-Path $phoneInstall $phoneName) -Force
}
$phoneDesktop = [Environment]::GetFolderPath('Desktop')
$phoneShell = New-Object -ComObject WScript.Shell
$phoneShortcut = $phoneShell.CreateShortcut((Join-Path $phoneDesktop '手机智控.lnk'))
$phoneShortcut.TargetPath = $phoneExecutable
$phoneShortcut.Arguments = ''
$phoneShortcut.WorkingDirectory = $phoneInstall
$phoneShortcut.IconLocation = (Join-Path $phoneInstall 'mirror.ico') + ',0'
$phoneShortcut.Description = '用聊天指令操控手机，支持 AI 控制与投屏'
$phoneShortcut.Hotkey = 'CTRL+ALT+M'
$phoneShortcut.Save()
$phoneLegacyShortcutPath = Join-Path $phoneDesktop '小米投屏.lnk'
if (Test-Path -LiteralPath $phoneLegacyShortcutPath) {
    $phoneLegacyShortcut = $phoneShell.CreateShortcut($phoneLegacyShortcutPath)
    if ($phoneLegacyShortcut.TargetPath -in @($phoneLegacyExecutable,$phoneExecutable)) {
        Remove-Item -LiteralPath $phoneLegacyShortcutPath
        $phoneShortcut.Hotkey = 'CTRL+ALT+M'
        $phoneShortcut.Save()
    }
}
if (Test-Path -LiteralPath $phoneLegacyExecutable) { Remove-Item -LiteralPath $phoneLegacyExecutable }
Write-Output "Installed: $phoneExecutable"
