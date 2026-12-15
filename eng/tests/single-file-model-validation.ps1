# Exercise the actual MSBuild packaging guard, without compiling or loading a model.
param([string] $ModelPath = '')

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 3.0
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$project = Join-Path $repoRoot 'TensorSharp.Cli\TensorSharp.Cli.csproj'
$fixture = Join-Path $repoRoot 'InferenceWeb.Tests\Fixtures\SingleFileModel\packaging-only.txt'

function Assert-Validation {
    param([string] $Path, [bool] $Accepted, [string] $Diagnostic)
    $output = & dotnet msbuild $project -t:ValidateBundledModel "-p:BundledModelPath=$Path" -nologo 2>&1
    $code = $LASTEXITCODE
    if (($code -eq 0) -ne $Accepted) {
        throw "Unexpected validation result for '$Path' (exit $code): $($output -join [Environment]::NewLine)"
    }
    if ($Diagnostic -and ($output -join [Environment]::NewLine) -notmatch [regex]::Escape($Diagnostic)) {
        throw "Missing diagnostic '$Diagnostic': $($output -join [Environment]::NewLine)"
    }
}

Assert-Validation -Path $fixture -Accepted $false -Diagnostic 'invalid GGUF header'
Write-Host 'PASS: synthetic GGUF-magic fixture cannot be packaged as a model.'
Assert-Validation -Path (Join-Path $repoRoot 'LICENSE') -Accepted $false -Diagnostic 'missing GGUF header'
Write-Host 'PASS: non-GGUF input is rejected.'
Assert-Validation -Path ($fixture + '.missing') -Accepted $false -Diagnostic 'must name an existing GGUF'
Write-Host 'PASS: missing model is rejected.'
if ($ModelPath) {
    Assert-Validation -Path (Resolve-Path -LiteralPath $ModelPath).Path -Accepted $true -Diagnostic ''
    Write-Host 'PASS: supplied real GGUF passes header validation (not an inference check).'
}
