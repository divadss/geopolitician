param(
    [ValidateSet('Run', 'Check')][string]$Mode = 'Run',
    [switch]$SkipRestore,
    [switch]$Browser,
    [int]$Port = 5066
)

$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $root = (Get-Location).Path
    $local = Join-Path $root '.local'
    $localNode = Join-Path $local 'node'
    if (Test-Path -LiteralPath $localNode) {
        $env:PATH = $localNode + [IO.Path]::PathSeparator + $env:PATH
    }
    $env:DOTNET_CLI_HOME = Join-Path $local 'dotnet'
    $env:NUGET_PACKAGES = Join-Path $local 'nuget'
    $env:npm_config_cache = Join-Path $local 'npm'
    $env:DOTNET_NOLOGO = '1'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $npm = if ($env:OS -eq 'Windows_NT') { 'npm.cmd' } else { 'npm' }

    function Invoke-Checked {
        param([string]$Program, [string[]]$Arguments)
        & $Program @Arguments
        if ($LASTEXITCODE -ne 0) { throw "$Program exited with code $LASTEXITCODE." }
    }

    if (!$SkipRestore) {
        Invoke-Checked 'dotnet' @('restore')
        Invoke-Checked $npm @('--prefix', 'web', 'ci')
    }

    if ($Mode -eq 'Check') {
        Invoke-Checked 'dotnet' @('build', '-c', 'Release', '--no-restore')
        Invoke-Checked 'dotnet' @('format', '--verify-no-changes', '--no-restore')
        Invoke-Checked 'dotnet' @('test', '-c', 'Release', '--no-build')
        Invoke-Checked $npm @('--prefix', 'web', 'run', 'typecheck')
        Invoke-Checked $npm @('--prefix', 'web', 'run', 'lint')
    }

    Invoke-Checked $npm @('--prefix', 'web', 'run', 'build')
    if ($Mode -eq 'Check' -and $Browser) {
        Invoke-Checked $npm @('--prefix', 'web', 'run', 'test:ci')
    }

    if ($Mode -eq 'Run') {
        $run = @('run', '--project', 'src/WorldSim.Server', '-c', 'Release', '--no-restore', '--no-launch-profile')
        # Local HTTP sign-in and user secrets require Development. Respect an explicit environment.
        if (!$env:DOTNET_ENVIRONMENT -and !$env:ASPNETCORE_ENVIRONMENT) {
            $run += @('--environment', 'ASPNETCORE_ENVIRONMENT=Development')
        }
        Invoke-Checked 'dotnet' ($run + @('--', '--ProjectRoot', $root, '--urls', "http://127.0.0.1:$Port"))
    }
}
finally {
    Pop-Location
}
