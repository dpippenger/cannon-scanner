<#
Builds FlatbedScan.exe as a single file that needs nothing installed to run.

  powershell -ExecutionPolicy Bypass -File build.ps1                      both PC types
  powershell -ExecutionPolicy Bypass -File build.ps1 -Runtime win-x64     Intel and AMD only
  powershell -ExecutionPolicy Bypass -File build.ps1 -Runtime win-arm64   Snapdragon only
  powershell -ExecutionPolicy Bypass -File build.ps1 -Version 0.2.0       with that version number

Output: publish\<runtime>\FlatbedScan.exe
#>
param(
    [ValidateSet('win-x64', 'win-arm64')]
    [string[]]$Runtime = @('win-x64', 'win-arm64'),
    # Without this, the version in Flatbed.App.csproj is used.
    [string]$Version
)
$ErrorActionPreference = 'Stop'
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'The .NET 10 SDK is not installed. Get it from https://dotnet.microsoft.com/download/dotnet/10.0'
}
$versionArgs = if ($Version) { , "-p:Version=$Version" } else { @() }
foreach ($rid in $Runtime) {
    $out = Join-Path (Join-Path $PSScriptRoot 'publish') $rid
    dotnet publish (Join-Path $PSScriptRoot 'src/Flatbed.App') -c Release -r $rid --self-contained -o $out `
        '-p:PublishSingleFile=true' '-p:IncludeNativeLibrariesForSelfExtract=true' '-p:EnableCompressionInSingleFile=true' @versionArgs
    if ($LASTEXITCODE -ne 0) { throw "The $rid build failed." }
    Write-Host "Built $(Join-Path $out 'FlatbedScan.exe')"
}
