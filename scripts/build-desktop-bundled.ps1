param(
    [string] $Package,
    [Parameter(Mandatory = $true)] [string] $Output,
    [ValidateSet("win-x64")] [string] $Runtime = "win-x64",
    [string] $Vault
)

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
if ([string]::IsNullOrWhiteSpace($Package) -eq [string]::IsNullOrWhiteSpace($Vault)) {
    throw "Specify exactly one of -Package or -Vault."
}
if (Test-Path -LiteralPath $Output) { throw "Output already exists; choose a new path." }
$outputPath = [System.IO.Path]::GetFullPath($Output)
$temp = $null
try {
    if (-not [string]::IsNullOrWhiteSpace($Vault)) {
        $vaultPath = (Resolve-Path -LiteralPath $Vault).Path
        if (-not (Test-Path -LiteralPath $vaultPath -PathType Container)) { throw "Vault must be an existing directory." }
        $temp = Join-Path ([System.IO.Path]::GetTempPath()) ("scryer-desktop-build-" + [guid]::NewGuid().ToString("N"))
        New-Item -ItemType Directory -Path $temp | Out-Null
        $packagePath = Join-Path $temp "knowledge.sqlite"
        & dotnet build (Join-Path $root "src/Scryer/Scryer.csproj") -c Release
        if ($LASTEXITCODE -ne 0) { throw "Compiler build failed." }
        & dotnet (Join-Path $root "src/Scryer/bin/Release/net10.0/Scryer.dll") --compile-vault $vaultPath $packagePath
        if ($LASTEXITCODE -ne 0) { throw "Vault compilation failed." }
    } else {
        $packagePath = (Resolve-Path -LiteralPath $Package).Path
        if (-not (Test-Path -LiteralPath $packagePath -PathType Leaf)) { throw "Package must be an existing file." }
    }
    & dotnet publish (Join-Path $root "src/Scryer.Desktop/Scryer.Desktop.csproj") -c Release -r $Runtime --self-contained true -t:Rebuild `
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
        -p:DebugType=embedded "-p:BundledKnowledgePath=$packagePath" -o $outputPath
    if ($LASTEXITCODE -ne 0) { throw "Desktop publish failed." }
    Write-Host "WARNING: the published application contains the complete supplied package; this is not access control."
    Write-Host "Inspect and test the output before distribution: $outputPath"
} finally {
    if ($temp -and (Test-Path -LiteralPath $temp)) { Remove-Item -LiteralPath $temp -Recurse -Force }
}
