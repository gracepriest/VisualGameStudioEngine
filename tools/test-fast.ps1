# Fast test subset (~2 min): skips the [Category("Integration")] compile/run/spawn tests.
# This is the gate every agent session should run before calling work done.
param(
    [string]$Filter = "TestCategory!=Integration"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
dotnet test "$root\VisualGameStudio.Tests\VisualGameStudio.Tests.csproj" -c Release --filter $Filter --nologo
