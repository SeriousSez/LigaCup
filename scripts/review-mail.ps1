# Manually authorize a fresh private browser for the staging mail review.
[CmdletBinding()]
param([switch]$ApproveExternalMail)

$ErrorActionPreference = 'Stop'
if (!$ApproveExternalMail) { throw 'Real staging email requires explicit approval.' }
$record = (Get-Content -Raw -LiteralPath (Join-Path $env:LOCALAPPDATA 'LigaCup/Staging/auth.dpapi')).Trim() | ConvertTo-SecureString
$operator = [Net.NetworkCredential]::new('', $record).Password | ConvertFrom-Json
$utf8 = [Text.Encoding]::UTF8
$key = [Security.Cryptography.HMACSHA256]::HashData($utf8.GetBytes($operator.JWT_KEY_STAGING), $utf8.GetBytes('LigaCup/Staging/mail-approval/v1'))
@{gate=$operator.STAGING_GATE_KEY; approval=[Convert]::ToHexString($key)} |
    ConvertTo-Json -Compress | python -X utf8 (Join-Path $PSScriptRoot 'review-mail.py')
exit $LASTEXITCODE
