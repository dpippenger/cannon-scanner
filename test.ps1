# Runs the automated tests. They use a simulated scanner, so the printer is not needed.
#   powershell -ExecutionPolicy Bypass -File test.ps1
$ErrorActionPreference = 'Stop'
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'The .NET 10 SDK is not installed. Get it from https://dotnet.microsoft.com/download/dotnet/10.0'
}
dotnet test (Join-Path $PSScriptRoot 'tests/Flatbed.Tests')
exit $LASTEXITCODE
