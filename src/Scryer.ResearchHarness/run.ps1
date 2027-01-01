param(
    [switch]$Native,
    [switch]$InteractiveNative
)
$ErrorActionPreference = 'Stop'
if ($InteractiveNative) {
    Write-Output 'SKIP: interactive pointer, drag and screenshots are not implemented; no foreground or pointer operation was attempted.'
    exit 2
}
if (!$Native) {
    Write-Output 'SKIP: pass -Native to explicitly launch the synthetic desktop probe. For portable checks see README.'
    exit 2
}
if (![System.Runtime.InteropServices.RuntimeInformation]::IsOSPlatform(
        [System.Runtime.InteropServices.OSPlatform]::Windows) -or
    ![Environment]::UserInteractive -or !$env:LOCALAPPDATA) {
    Write-Output 'SKIP: Windows with an interactive desktop session and LOCALAPPDATA is required.'
    exit 2
}
$root = Join-Path $env:LOCALAPPDATA 'Temp\opencode'
if (!(Test-Path -LiteralPath $root -PathType Container)) {
    Write-Output 'SKIP: approved temporary root does not exist.'
    exit 2
}
$out = Join-Path $root ("scryer-research-" + [guid]::NewGuid().ToString('N'))
if (Test-Path -LiteralPath $out) { throw 'Unexpected temporary directory collision' }
New-Item -ItemType Directory -Path $out -ErrorAction Stop | Out-Null
Write-Output "Synthetic probe output: $out"
$project = Join-Path $PSScriptRoot 'Scryer.ResearchHarness.csproj'
$artifacts = Join-Path $out 'artifacts'
& dotnet build $project --artifacts-path $artifacts --nologo
if ($LASTEXITCODE -ne 0) { throw "Build failed with exit code $LASTEXITCODE" }
$dlls = @(Get-ChildItem -LiteralPath $artifacts -Filter Scryer.ResearchHarness.dll -Recurse |
    Where-Object { $_.FullName -match '[\\/]bin[\\/]' })
if ($dlls.Count -ne 1) { throw "Expected one runnable harness DLL, found $($dlls.Count)" }
$result = Join-Path $out 'result.json'
$start = [System.Diagnostics.ProcessStartInfo]::new()
$start.FileName = 'dotnet'
$start.ArgumentList.Add($dlls[0].FullName)
$start.UseShellExecute = $false
$start.Environment['SCRYER_SYNTHETIC_PROBE_RESULT'] = $result
$process = [System.Diagnostics.Process]::Start($start)
if (!$process) { throw 'Failed to start synthetic host' }
try {
    if (!$process.WaitForExit(60000)) {
        $process.Kill($true)
        $process.WaitForExit()
        throw 'Native probe exceeded 60 second process timeout'
    }
    if ($process.ExitCode -ne 0) { throw "Native host exited with code $($process.ExitCode)" }
    if (!(Test-Path -LiteralPath $result -PathType Leaf)) { throw 'Native host exited without a result' }
    $report = Get-Content -LiteralPath $result -Raw | ConvertFrom-Json
    $report | ConvertTo-Json -Depth 8
    if ($report.status -ne 'PASS') { throw 'Native assertions failed; see result.json' }
} finally {
    if (!$process.HasExited) { $process.Kill($true); $process.WaitForExit() }
    $process.Dispose()
}
