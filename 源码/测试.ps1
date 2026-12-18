param([switch]$DeviceReadOnly, [switch]$Windows, [switch]$CalculatorSmoke, [switch]$ControlsProbe, [switch]$ProtectionProbe)
$ErrorActionPreference = 'Stop'
$phoneCompilerPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$phoneTestDir = Join-Path ([IO.Path]::GetTempPath()) ('XiaomiMirrorTests-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $phoneTestDir | Out-Null
try {
    $phoneSources = Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' | ForEach-Object FullName
    $phoneReferences = @('/reference:System.dll', '/reference:System.Core.dll', '/reference:System.Drawing.dll', '/reference:System.Windows.Forms.dll', '/reference:System.Web.Extensions.dll', '/reference:System.Security.dll', '/reference:System.Net.Http.dll')
    & $phoneCompilerPath /nologo /target:exe /main:Tests /platform:anycpu /warnaserror+ /utf8output /codepage:65001 "/out:$phoneTestDir\Tests.exe" "/win32manifest:$PSScriptRoot\app.manifest" $phoneReferences $phoneSources
    if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
    $phoneTestArgs = @()
    if ($DeviceReadOnly) { $phoneTestArgs += '--device-readonly' }
    if ($Windows) { $phoneTestArgs += '--windows' }
    if ($CalculatorSmoke) { $phoneTestArgs += '--calculator-smoke' }
    if ($ControlsProbe) { $phoneTestArgs += '--controls-probe' }
    if ($ProtectionProbe) { $phoneTestArgs += '--protection-probe' }
    & "$phoneTestDir\Tests.exe" @phoneTestArgs
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
} finally {
    $testExecutable = Join-Path $phoneTestDir 'Tests.exe'
    if (Test-Path -LiteralPath $testExecutable) { Remove-Item -LiteralPath $testExecutable -Force }
    [IO.Directory]::Delete($phoneTestDir, $false)
}
