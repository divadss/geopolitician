param(
    [string]$ClientFile,
    [uri]$Origin = 'http://127.0.0.1:5066'
)

$ErrorActionPreference = 'Stop'
if (!$Origin.IsAbsoluteUri -or !$Origin.IsLoopback -or $Origin.Scheme -notin 'http','https' -or
    $Origin.UserInfo -or $Origin.PathAndQuery -ne '/' -or $Origin.Fragment) {
    throw 'Use the local server origin, for example http://127.0.0.1:5066'
}
$callback = [uri]::new($Origin, '/signin-google').AbsoluteUri
Write-Host "Google OAuth web client for World 2000"
Write-Host "Authorized redirect URI: $callback"

if (!$ClientFile -and $env:OS -eq 'Windows_NT') {
    Add-Type -AssemblyName System.Windows.Forms
    $picker = New-Object System.Windows.Forms.OpenFileDialog
    try {
        $picker.Title = 'World 2000 - Google OAuth client JSON'
        $picker.Filter = 'Google OAuth client (*.json)|*.json'
        $picker.InitialDirectory = Join-Path $HOME 'Downloads'
        if ($picker.ShowDialog() -ne 'OK') { return }
        $ClientFile = $picker.FileName
    }
    finally {
        $picker.Dispose()
    }
}
if (!$ClientFile) { $ClientFile = Read-Host 'Path to the Google OAuth client JSON file' }

try {
    $client = (Get-Content -LiteralPath $ClientFile -Raw -Encoding UTF8 | ConvertFrom-Json).web
}
catch {
    # JSON parser errors can include the secret itself.
    throw 'Cannot read the Google OAuth client JSON file.'
}
if ($client.client_id -isnot [string] -or [string]::IsNullOrWhiteSpace($client.client_id) -or
    $client.client_secret -isnot [string] -or [string]::IsNullOrWhiteSpace($client.client_secret)) {
    throw 'Download the JSON for a Google OAuth Web application with a client ID and a client secret.'
}
if ($client.redirect_uris -cnotcontains $callback) {
    throw "Add $callback to Authorized redirect URIs in Google Cloud, then download the updated JSON."
}

# Keep both values out of the command line, terminal history and repository.
$project = Join-Path $PSScriptRoot '../src/WorldSim.Server'
@{
    'Accounts:Providers:Google:ClientId' = $client.client_id
    'Accounts:Providers:Google:ClientSecret' = $client.client_secret
} | ConvertTo-Json -Compress | dotnet user-secrets set --project $project
if ($LASTEXITCODE -ne 0) { throw 'Could not save the Google credentials to .NET user secrets.' }
Write-Host "Restart the local server and sign in at $Origin"
