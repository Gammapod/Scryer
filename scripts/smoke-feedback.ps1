param(
    [Parameter(Mandatory = $true)]
    [string] $Executable
)

$ErrorActionPreference = "Stop"
$exe = (Resolve-Path -LiteralPath $Executable).Path
$temp = Join-Path ([System.IO.Path]::GetTempPath()) ("scryer-smoke-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $temp | Out-Null
Push-Location $temp
try {
    $result = @("help", "scry zzqvnonexistentword987654321", "exit") | & $exe 2>&1
    if ($LASTEXITCODE -ne 0) { throw "Packaged executable exited with code $LASTEXITCODE." }
    $text = $result | Out-String
    if ($text -notmatch "Using bundled knowledge package" -or $text -notmatch "Commands:" -or
        $text -notmatch "state=search" -or $text -notmatch "no match") {
        throw "Packaged smoke test failed: $text"
    }
    Write-Host "Packaged startup, embedded SQLite search, help and exit passed."
}
finally {
    Pop-Location
    Remove-Item -LiteralPath $temp -Recurse -Force
}
