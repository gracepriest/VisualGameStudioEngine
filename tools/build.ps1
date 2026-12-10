# Canonical IDE build. Equivalent to:
#   dotnet build VisualGameStudio.Shell/VisualGameStudio.Shell.csproj -c Release
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot

# After AXAML changes a stale build cache causes crashes — always clean first
# (CLAUDE.md "After AXAML changes, dotnet clean before building").
dotnet clean "$root\VisualGameStudio.Shell\VisualGameStudio.Shell.csproj" -c $Configuration -v q
dotnet build "$root\VisualGameStudio.Shell\VisualGameStudio.Shell.csproj" -c $Configuration
