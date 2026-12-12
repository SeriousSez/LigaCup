#Requires -Version 7.0
# Invoke only from a separately approved one-time GitHub production environment job.
$ErrorActionPreference = 'Stop'
$DebugPreference = $VerbosePreference = 'SilentlyContinue'
. (Join-Path $PSScriptRoot 'owner-api.ps1')
try {
    Require ($env:GITHUB_ACTIONS -ceq 'true' -and $env:PRODUCTION_ENABLED -ceq 'true') 'Production launch approval required.'
    foreach ($key in 'OWNER_USERNAME','OWNER_EMAIL','OWNER_PASSWORD','OPERATOR_USERNAME','OPERATOR_PASSWORD','APPROVED_RELEASE') {
        Require (![string]::IsNullOrWhiteSpace([Environment]::GetEnvironmentVariable($key))) 'Missing protected launch inputs.'
    }
    $base = 'https://api.ligacupfodbold.dk'
    $web = 'https://ligacupfodbold.dk'
    $session = [Microsoft.PowerShell.Commands.WebRequestSession]::new()
    $ready = Api GET '/api/ready'
    Require ($ready.environment -ceq 'Production' -and $ready.release -ceq $env:APPROVED_RELEASE) 'Unexpected deployment.'
    $null = Set-LigaCupOwner $base $web $session $env:OPERATOR_USERNAME $env:OPERATOR_PASSWORD $env:OWNER_USERNAME $env:OWNER_EMAIL $env:OWNER_PASSWORD
    Write-Output 'Production owner verification passed.'
} catch { Write-Output 'Production owner verification incomplete. Review existing identity and membership before retry.'; exit 1 }
