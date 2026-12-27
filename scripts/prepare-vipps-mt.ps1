# PowerShell 7. Only -Review can submit test payments. No provider keys on the command line.
param([switch]$Review, [switch]$Expiry)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot)
$private = $null
$rsa = $null
try {
    $deps = Join-Path (Get-Location) 'artifacts/liga6b1-browser-deps'
    if (!(Test-Path -LiteralPath "$deps/playwright-1.66.1.dist-info") -or
        !(Test-Path -LiteralPath "$deps/pillow-13.0.0.dist-info")) {
        python -m pip --isolated install --index-url https://pypi.org/simple --only-binary=:all: --upgrade --target $deps playwright==1.66.1 Pillow==13.0.0
        if ($LASTEXITCODE) { throw 'Browser dependencies unavailable.' }
    }
    dotnet build -m:1 -c Release LigaCup.API
    if ($LASTEXITCODE) { throw 'API build failed.' }
    if (!(Test-Path -LiteralPath 'ligacup-web/node_modules/.bin/ng.cmd')) {
        npm.cmd --prefix ligacup-web ci
        if ($LASTEXITCODE) { throw 'Angular dependencies unavailable.' }
    }
    npm.cmd --prefix ligacup-web run build -- --configuration development --output-path ../artifacts/liga6a/web
    if ($LASTEXITCODE) { throw 'Angular build failed.' }

    # Short-lived loopback certificate pinned only by this isolated browser.
    $private = New-TemporaryFile
    $rsa = [System.Security.Cryptography.RSA]::Create(2048)
    $req = [System.Security.Cryptography.X509Certificates.CertificateRequest]::new(
        'CN=127.0.0.1', $rsa, [System.Security.Cryptography.HashAlgorithmName]::SHA256,
        [System.Security.Cryptography.RSASignaturePadding]::Pkcs1)
    $san = [System.Security.Cryptography.X509Certificates.SubjectAlternativeNameBuilder]::new()
    $san.AddIpAddress([Net.IPAddress]::Loopback)
    $req.CertificateExtensions.Add($san.Build())
    $cert = $req.CreateSelfSigned([DateTimeOffset]::UtcNow.AddMinutes(-1), [DateTimeOffset]::UtcNow.AddHours(1))
    [IO.File]::WriteAllLines($private.FullName, @($cert.ExportCertificatePem(),$rsa.ExportPkcs8PrivateKeyPem()))
    $pin = [Convert]::ToBase64String([Security.Cryptography.SHA256]::HashData($rsa.ExportSubjectPublicKeyInfo()))
    $options = @()
    if ($Review) { $options += '--review' }
    if ($Expiry) { $options += '--expiry' }
    python scripts/review-vipps-mt.py $private.FullName $pin @options
    if ($LASTEXITCODE) { throw 'Local review did not complete.' }
} finally {
    if ($private -and (Test-Path -LiteralPath $private.FullName)) { Remove-Item -LiteralPath $private.FullName }
    if ($rsa) { $rsa.Dispose() }
    Pop-Location
}
