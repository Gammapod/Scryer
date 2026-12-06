param(
    [Parameter(Mandatory = $true)]
    [ValidateSet("win-x64", "osx-x64", "osx-arm64")]
    [string] $Runtime,
    [string] $Vault = "",
    [string] $Output = ""
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if (-not $Vault) { $Vault = Join-Path $root "Contents" }
if (-not $Output) { $Output = Join-Path $root "artifacts/$Runtime" }
$vaultPath = (Resolve-Path -LiteralPath $Vault).Path
if (Test-Path -LiteralPath $Output) { throw "Output already exists; choose a new output path: $Output" }
$outputPath = [System.IO.Path]::GetFullPath($Output)
$temp = Join-Path ([System.IO.Path]::GetTempPath()) ("scryer-build-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $temp | Out-Null
try {
    $project = Join-Path $root "src/Scryer/Scryer.csproj"
    $package = Join-Path $temp "knowledge.sqlite"
    & dotnet build $project -c Release
    if ($LASTEXITCODE -ne 0) { throw "Compiler build failed." }
    $compiler = Join-Path $root "src/Scryer/bin/Release/net10.0/Scryer.dll"
    & dotnet $compiler --compile-vault $vaultPath $package
    if ($LASTEXITCODE -ne 0) { throw "Vault compilation failed." }
    & dotnet publish $project -c Release -r $Runtime --self-contained true -t:Rebuild `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=embedded "-p:BundledKnowledgePath=$package" -o $outputPath
    if ($LASTEXITCODE -ne 0) { throw "Publish failed." }
    $exeName = if ($Runtime -eq "win-x64") { "Scryer.exe" } else { "Scryer" }
    $exe = Join-Path $outputPath $exeName
    $files = @(Get-ChildItem -LiteralPath $outputPath -File)
    if ($files.Count -ne 1 -or -not (Test-Path -LiteralPath $exe)) {
        throw "Publish did not produce exactly one executable."
    }
    Write-Host "Built $exe"
    Write-Host "WARNING: this executable contains the complete vault supplied to this build."
}
finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Recurse -Force }
}
