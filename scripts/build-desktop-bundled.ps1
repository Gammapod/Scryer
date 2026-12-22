param(
    [Parameter(Mandatory = $true)] [string] $Package,
    [Parameter(Mandatory = $true)] [string] $Output,
    [ValidateSet("win-x64")] [string] $Runtime = "win-x64"
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$packagePath = (Resolve-Path -LiteralPath $Package).Path
if (-not (Test-Path -LiteralPath $packagePath -PathType Leaf)) { throw "Package must be an existing file." }
if (Test-Path -LiteralPath $Output) { throw "Output already exists; choose a new path." }
$outputPath = [System.IO.Path]::GetFullPath($Output)
& dotnet publish (Join-Path $root "src/Scryer.Desktop/Scryer.Desktop.csproj") -c Release -r $Runtime --self-contained true -t:Rebuild `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=embedded "-p:BundledKnowledgePath=$packagePath" -o $outputPath
if ($LASTEXITCODE -ne 0) { throw "Desktop publish failed." }
Write-Host "WARNING: the published application contains the complete supplied package; this is not access control."
Write-Host "Inspect and test the output before distribution: $outputPath"
