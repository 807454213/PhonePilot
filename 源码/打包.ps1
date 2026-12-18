$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
& (Join-Path $PSScriptRoot '编译.ps1')
& (Join-Path $PSScriptRoot '测试.ps1') -Windows

$executable = Join-Path $root 'PhonePilot.exe'
$version = [System.Reflection.AssemblyName]::GetAssemblyName($executable).Version.ToString(3)
$artifacts = Join-Path $root 'artifacts'
$release = "PhonePilot-$version-win-x64"
$stage = Join-Path $artifacts ('package-' + [guid]::NewGuid().ToString('N'))
$package = Join-Path $stage $release
$installer = Join-Path $package '源码'
New-Item -ItemType Directory -Path $installer -Force | Out-Null
foreach ($name in @('PhonePilot.exe', 'mirror.ico', '使用说明.txt')) {
    Copy-Item -LiteralPath (Join-Path $root $name) -Destination $package
}
Copy-Item -LiteralPath (Join-Path $PSScriptRoot '安装.ps1') -Destination $installer
$zip = Join-Path $artifacts ($release + '.zip')
Compress-Archive -LiteralPath $package -DestinationPath $zip -Force
$checksum = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -LiteralPath ($zip + '.sha256') -Encoding ASCII -Value "$checksum  $release.zip"
Write-Output "Package: $zip"
Write-Output "SHA256: $checksum"
