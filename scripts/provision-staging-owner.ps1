# Run interactively with PowerShell 7. Secrets exist only in this process.
#Requires -Version 7.0
param([switch]$ApproveMissingMembership)
$ErrorActionPreference = 'Stop'
$VerbosePreference = $DebugPreference = 'SilentlyContinue'
$base = 'https://staging.api.ligacupfodbold.dk'
$web = 'https://staging.ligacupfodbold.dk'
$session = [Microsoft.PowerShell.Commands.WebRequestSession]::new()
$evidence = Join-Path $PSScriptRoot '../artifacts/liga2-host/owner-status.txt'
function Masked($label) {
    [Net.NetworkCredential]::new('', (Read-Host $label -AsSecureString)).Password
}
. (Join-Path $PSScriptRoot 'owner-api.ps1')
try {
    $username = (Masked 'Desired owner username (masked)').Trim()
    $email = (Masked 'Owner email address (masked)').Trim()
    Require ($username -and $email -and ([Net.Mail.MailAddress]::new($email).Address -ceq $email)) 'Invalid identity fields.'
    $password = Masked 'Independent staging password'
    Require ($password -and ($password -ceq (Masked 'Confirm staging password'))) 'Password confirmation failed.'
    Write-Host 'Waiting for verified successful LIGA2 release.'
    $receipt = Join-Path $PSScriptRoot '../artifacts/liga2-host/run.json'
    while (!(Test-Path -LiteralPath $receipt)) { Start-Sleep 5 }
    $run = Get-Content -Raw $receipt | ConvertFrom-Json
    Require ($run.production -eq 'false' -and $run.id -eq 48931887077 -and @($run.jobs | Where-Object { $_[0] -eq 'staging' -and $_[1] -eq 'success' }).Count -eq 1) 'Staging release gate failed.'
    $protected = Get-Content -Raw "$env:LOCALAPPDATA/LigaCup/Staging/auth.dpapi" | ConvertTo-SecureString
    $admin = [Net.NetworkCredential]::new('', $protected).Password | ConvertFrom-Json
    $null = Invoke-WebRequest "$base/staging-access" -Method Post -Body @{password=$admin.STAGING_GATE_KEY} -Headers @{Origin=$web} -MaximumRedirection 0 -WebSession $session
    $ready = Api GET '/api/ready'
    Require ($ready.environment -ceq 'Staging' -and $ready.release -ceq $run.release) 'Unexpected staging release.'
    $created = Set-LigaCupOwner $base $web $session $admin.ADMIN_USERNAME_STAGING $admin.ADMIN_PASSWORD_STAGING $username $email $password -ApproveMissingMembership:$ApproveMissingMembership
    "Verified owner authentication, active ownership, tournament access, settings revision protection, member directory and platform denials. Account newly created: $created." | Set-Content $evidence
    Write-Host 'Owner access verified.'
} catch {
    # Never print exception bodies, form values or request headers.
    $safe = if ($_.Exception.Message -like 'HTTP * during *' -or $_.Exception.Message -like 'Existing *') { $_.Exception.Message } else { 'Stopped before verification completed.' }
    "Provisioning stopped at script line $($_.InvocationInfo.ScriptLineNumber). $safe" | Set-Content $evidence
    Write-Host $safe
    exit 1
}
