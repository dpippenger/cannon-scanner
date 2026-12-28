# Starts a simulated scanner on this PC, for trying the app without the printer.
# In the app, open "Enter address", type 127.0.0.1:8085 and choose Connect.
#   powershell -ExecutionPolicy Bypass -File fake-scanner.ps1
param([int]$Port = 8085)
$ErrorActionPreference = 'Stop'
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'The .NET 10 SDK is not installed. Get it from https://dotnet.microsoft.com/download/dotnet/10.0'
}
$fixtures = Join-Path $PSScriptRoot 'tests/Flatbed.Tests/fixtures'
dotnet run --project (Join-Path $PSScriptRoot 'tools/FakeScanner') -- $Port (Join-Path $fixtures 'color.jpg') (Join-Path $fixtures 'gray.jpg')
exit $LASTEXITCODE
