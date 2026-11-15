# Installs the limelight command for the user of this computer, thus each project can use it.
# The first argument is the folder that gets bin\limelight.cmd and share\limelight.
# The default is the folder .local in the home folder of the user.
param([string]$Prefix = (Join-Path $HOME ".local"))
$ErrorActionPreference = "Stop"
Set-Location (Join-Path $PSScriptRoot "..")
$app = Join-Path $Prefix "share\limelight"
$bin = Join-Path $Prefix "bin"

if (Test-Path $app) { Remove-Item -Recurse -Force $app }
# Only the libraries of this computer go into the folder, not the libraries of each platform.
dotnet publish src/Limelight.Cli -c Release -o $app --use-current-runtime --self-contained false --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }
New-Item -ItemType Directory -Force $bin | Out-Null
Set-Content -Path (Join-Path $bin "limelight.cmd") -Value "@echo off`r`n`"$app\Limelight.Cli.exe`" %*"

Write-Output "Installed $bin\limelight.cmd."
if (-not (($env:PATH -split ";") -contains $bin)) { Write-Output "Add $bin to your PATH." }
Write-Output ""
Write-Output "To give Limelight to Claude Code in each project of this user:"
Write-Output "  claude mcp add --scope user limelight -- `"$bin\limelight.cmd`" mcp"
Write-Output "To tell an LLM in a different project about Limelight, put this text into its CLAUDE.md or AGENTS.md:"
& (Join-Path $bin "limelight.cmd") agents
