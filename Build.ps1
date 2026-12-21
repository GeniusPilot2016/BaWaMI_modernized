param([switch]$SelfContained)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
if (!(Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'Install the .NET 11 SDK (x64) from https://dotnet.microsoft.com/download/dotnet/11.0'
}
$sc = if ($SelfContained) {'true'} else {'false'}
dotnet publish .\BaWaMI.csproj -c Release -r win-x64 --self-contained $sc -o .\publish
if ($LASTEXITCODE -ne 0) { throw 'Build failed. See the .NET output above.' }
Write-Host "Built: $PSScriptRoot\publish\BaWaMI.exe"
