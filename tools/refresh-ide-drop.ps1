# Refresh the IDE/ xcopy drop from the Shell build output.
# CLAUDE.md rules: robocopy <Shell bin> IDE /E — NEVER /MIR — and NEVER from a
# Linux build (that would swap the Windows executables for ELF apphosts).
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$src = "$root\VisualGameStudio.Shell\bin\$Configuration\net8.0"
$dst = "$root\IDE"

if (-not (Test-Path $src)) {
    throw "Shell build output not found at $src — run tools\build.ps1 first."
}
if ($IsLinux -or $env:OS -eq "Linux") {
    throw "Refusing to refresh the IDE drop from a Linux build (CLAUDE.md: Windows-only drop)."
}

robocopy $src $dst /E /NFL /NDL /NJH /NJS /NP
if ($LASTEXITCODE -ge 8) { throw "robocopy failed with exit code $LASTEXITCODE" }
Write-Host "IDE drop refreshed: $dst"
