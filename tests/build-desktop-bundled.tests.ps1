# Run offline with: pwsh -NoProfile -NonInteractive -File tests/build-desktop-bundled.tests.ps1
$ErrorActionPreference = "Stop"
$scriptUnderTest = Join-Path $PSScriptRoot "../scripts/build-desktop-bundled.ps1"
$sandbox = Join-Path ([IO.Path]::GetTempPath()) ("scryer-desktop-test-" + [guid]::NewGuid().ToString("N"))
New-Item -ItemType Directory -Path $sandbox | Out-Null
$package = Join-Path $sandbox "input.sqlite"
$vault = Join-Path $sandbox "vault"
Set-Content -LiteralPath $package -Value "synthetic package"
New-Item -ItemType Directory -Path $vault | Out-Null
Set-Content -LiteralPath (Join-Path $vault "synthetic.md") -Value "# Synthetic"

# A PowerShell function takes precedence over dotnet on PATH and never runs a real build.
function global:dotnet {
    $arguments = @($args | ForEach-Object { [string] $_ })
    $global:desktopTestCalls += ,$arguments
    $global:LASTEXITCODE = 0
    if ($arguments[0] -eq "build" -and $global:desktopTestBuildFails) { $global:LASTEXITCODE = 1 }
    $compileIndex = [Array]::IndexOf($arguments, "--compile-vault")
    if ($compileIndex -ge 0) {
        $global:desktopTestCompiledVault = $arguments[$compileIndex + 1]
        $global:desktopTestTempPackage = $arguments[$compileIndex + 2]
        # Leave a partial artifact even on failure to exercise finally cleanup.
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $global:desktopTestTempPackage) | Out-Null
        Set-Content -LiteralPath $global:desktopTestTempPackage -Value "synthetic compiled package"
        if ($global:desktopTestCompileFails) { $global:LASTEXITCODE = 1 }
    }
    if ($arguments.Count -gt 0 -and $arguments[0] -eq "publish") {
        $property = @($arguments | Where-Object { $_ -like "-p:BundledKnowledgePath=*" })
        if ($property.Count -eq 1) {
            $global:desktopTestPublishedPackage = $property[0].Substring("-p:BundledKnowledgePath=".Length)
            $global:desktopTestPackageExistedAtPublish = Test-Path -LiteralPath $global:desktopTestPublishedPackage -PathType Leaf
        }
        if ($global:desktopTestPublishFails) { $global:LASTEXITCODE = 1 }
    }
}

function Assert-That([bool] $condition, [string] $message) {
    if (-not $condition) { throw $message }
}
function Reset-Mock {
    $global:desktopTestCalls = @()
    $global:desktopTestTempPackage = $null
    $global:desktopTestCompiledVault = $null
    $global:desktopTestPublishedPackage = $null
    $global:desktopTestPackageExistedAtPublish = $false
    $global:desktopTestCompileFails = $false
    $global:desktopTestBuildFails = $false
    $global:desktopTestPublishFails = $false
    $global:LASTEXITCODE = 0
}
function Assert-Rejected([hashtable] $parameters) {
    $rejected = $false
    try { & $scriptUnderTest @parameters | Out-Null }
    catch { $rejected = $true }
    Assert-That $rejected "Expected invocation to be rejected."
    Assert-That ($global:desktopTestCalls.Count -eq 0) "Rejected invocation called dotnet."
}

$failures = 0
function Test-Case([string] $name, [scriptblock] $body) {
    Reset-Mock
    try {
        & $body
        Write-Host "PASS $name"
    } catch {
        $script:failures++
        Write-Host "FAIL $name`: $_"
    }
}

try {
    Test-Case "existing package route" {
        & $scriptUnderTest -Package $package -Output (Join-Path $sandbox "package-output") | Out-Null
        Assert-That ($global:desktopTestCalls.Count -eq 1) "Expected exactly one dotnet call."
        Assert-That ($global:desktopTestCalls[0][0] -eq "publish") "Expected dotnet publish."
        Assert-That ($global:desktopTestPublishedPackage -eq (Resolve-Path -LiteralPath $package).Path) "Publish did not receive the supplied package."
        Assert-That $global:desktopTestPackageExistedAtPublish "Package did not exist at publish time."
        Assert-That (Test-Path -LiteralPath $package) "The supplied package was removed."
    }
    Test-Case "existing positional package route" {
        & $scriptUnderTest $package (Join-Path $sandbox "positional-output") "win-x64" | Out-Null
        Assert-That ($global:desktopTestPublishedPackage -eq (Resolve-Path -LiteralPath $package).Path) "Positional package changed."
    }
    Test-Case "vault compilation and cleanup" {
        & $scriptUnderTest -Vault $vault -Output (Join-Path $sandbox "vault-output") | Out-Null
        Assert-That ($global:desktopTestCompiledVault -eq (Resolve-Path -LiteralPath $vault).Path) "Compiler did not receive the vault."
        Assert-That (-not [string]::IsNullOrEmpty($global:desktopTestTempPackage)) "Compiler was not called."
        Assert-That ($global:desktopTestPublishedPackage -eq $global:desktopTestTempPackage) "Publish did not receive the compiled package."
        Assert-That $global:desktopTestPackageExistedAtPublish "Compiled package was missing during publish."
        Assert-That (-not (Test-Path -LiteralPath $global:desktopTestTempPackage)) "Temporary package was not cleaned up."
        Assert-That (-not (Test-Path -LiteralPath (Split-Path -Parent $global:desktopTestTempPackage))) "Temporary directory was not cleaned up."
    }
    Test-Case "compile failure stops publish and cleans up" {
        $global:desktopTestCompileFails = $true
        $rejected = $false
        try { & $scriptUnderTest -Vault $vault -Output (Join-Path $sandbox "failure-output") | Out-Null }
        catch { $rejected = $true }
        Assert-That $rejected "Expected compilation failure."
        Assert-That (-not [string]::IsNullOrEmpty($global:desktopTestTempPackage)) "Compiler was not called."
        Assert-That (@($global:desktopTestCalls | Where-Object { $_[0] -eq "publish" }).Count -eq 0) "Published after compilation failed."
        Assert-That (-not (Test-Path -LiteralPath $global:desktopTestTempPackage)) "Partial package was not cleaned up."
        Assert-That (-not (Test-Path -LiteralPath (Split-Path -Parent $global:desktopTestTempPackage))) "Temporary directory was not cleaned up."
    }
    Test-Case "compiler build failure stops compilation" {
        $global:desktopTestBuildFails = $true
        $rejected = $false
        try { & $scriptUnderTest -Vault $vault -Output (Join-Path $sandbox "build-failure") | Out-Null }
        catch { $rejected = $true }
        Assert-That $rejected "Expected compiler build failure."
        Assert-That ($global:desktopTestCalls.Count -eq 1) "Called dotnet after compiler build failed."
    }
    Test-Case "publish failure cleans temporary package" {
        $global:desktopTestPublishFails = $true
        $rejected = $false
        try { & $scriptUnderTest -Vault $vault -Output (Join-Path $sandbox "publish-failure") | Out-Null }
        catch { $rejected = $true }
        Assert-That $rejected "Expected publish failure."
        Assert-That (-not [string]::IsNullOrEmpty($global:desktopTestTempPackage)) "Compiler was not called."
        Assert-That (-not (Test-Path -LiteralPath (Split-Path -Parent $global:desktopTestTempPackage))) "Temporary directory was not cleaned up."
    }
    Test-Case "vault must be directory" {
        Assert-Rejected @{ Vault = $package; Output = (Join-Path $sandbox "file-as-vault") }
    }
    Test-Case "both inputs rejected" {
        Assert-Rejected @{ Package = $package; Vault = $vault; Output = (Join-Path $sandbox "both-output") }
    }
    Test-Case "neither input rejected" {
        Assert-Rejected @{ Output = (Join-Path $sandbox "neither-output") }
    }
    Test-Case "existing output rejected for package" {
        Assert-Rejected @{ Package = $package; Output = $sandbox }
    }
    Test-Case "existing output rejected for vault" {
        Assert-Rejected @{ Vault = $vault; Output = $sandbox }
    }
} finally {
    Remove-Item Function:\dotnet -ErrorAction SilentlyContinue
    Remove-Item -LiteralPath $sandbox -Recurse -Force
}
if ($failures -gt 0) { throw "$failures desktop bundled test(s) failed." }
