# Builds dist\claude-codex-bridge-setup.exe with the C# compiler that ships with Windows.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$csc  = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
& $csc /nologo /optimize+ /target:exe `
  /out:"$dist\claude-codex-bridge-setup.exe" `
  /resource:"$root\bridge.ps1,bridge.ps1" `
  "$PSScriptRoot\Installer.cs"
if ($LASTEXITCODE -ne 0) { throw "build failed" }
Write-Host "Built $dist\claude-codex-bridge-setup.exe"
