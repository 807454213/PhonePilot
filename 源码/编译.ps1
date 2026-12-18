$ErrorActionPreference = 'Stop'
$phoneOutputDir = Split-Path $PSScriptRoot -Parent
$phoneCompilerPath = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$phoneSources = Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' | Where-Object Name -ne 'Tests.cs' | ForEach-Object FullName
$phoneReferences = @('/reference:System.dll', '/reference:System.Core.dll', '/reference:System.Drawing.dll', '/reference:System.Windows.Forms.dll', '/reference:System.Web.Extensions.dll', '/reference:System.Security.dll', '/reference:System.Net.Http.dll')
& $phoneCompilerPath /nologo /target:winexe /platform:anycpu /optimize+ /warnaserror+ /utf8output /codepage:65001 "/out:$phoneOutputDir\PhonePilot.exe" "/win32icon:$phoneOutputDir\mirror.ico" "/win32manifest:$PSScriptRoot\app.manifest" $phoneReferences $phoneSources
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed.' }
Write-Output "Built: $phoneOutputDir\PhonePilot.exe"
