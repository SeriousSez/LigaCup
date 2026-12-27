# Windows x64, with Python, Edge, Node.js and the .NET SDK installed.
# By default, prepare local tools and builds only. -Review also runs test payments.
param([switch]$Review)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $cli = 'artifacts/liga6b1-cli'
    $zipHash = '53B6DEC33C71FAD6C7E436B82C0E4B44D74D4B520897F608CA13B7357049A905'
    $exeHash = 'DCA96B8885298468F6F6C75513A7E5D59FEF01856D70D43FE4CE0B376621BD19'
    if (-not (Test-Path -LiteralPath "$cli/stripe.exe" -PathType Leaf)) {
        New-Item -Path $cli -ItemType Directory -Force | Out-Null
        $zip = Join-Path $cli ([IO.Path]::GetRandomFileName() + '.zip')
        try {
            Invoke-WebRequest -Uri 'https://github.com/stripe/stripe-cli/releases/download/v1.57.0/stripe_1.57.0_windows_x86_64.zip' -OutFile $zip
            if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne $zipHash) { throw 'Stripe CLI archive checksum mismatch.' }
            Expand-Archive -LiteralPath $zip -DestinationPath $cli
        } finally {
            if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip }
        }
    }
    if ((Get-FileHash -LiteralPath "$cli/stripe.exe" -Algorithm SHA256).Hash -ne $exeHash) { throw 'Stripe CLI executable checksum mismatch.' }

    $deps = 'artifacts/liga6b1-browser-deps'
    if (-not (Test-Path -LiteralPath "$deps/playwright-1.66.1.dist-info") -or
        -not (Test-Path -LiteralPath "$deps/pillow-13.0.0.dist-info")) {
        python -m pip --isolated install --index-url https://pypi.org/simple --only-binary=:all: --upgrade --target $deps playwright==1.66.1 Pillow==13.0.0
        if ($LASTEXITCODE) { throw 'Python dependency installation failed.' }
    }

    dotnet build -m:1 -c Release LigaCup.API
    if ($LASTEXITCODE) { throw 'API build failed.' }
    if (-not (Test-Path -LiteralPath 'ligacup-web/node_modules/.bin/ng.cmd')) {
        npm.cmd --prefix ligacup-web ci
        if ($LASTEXITCODE) { throw 'Web dependency installation failed.' }
    }
    npm.cmd --prefix ligacup-web run build -- --configuration development --output-path ../artifacts/liga6a/web
    if ($LASTEXITCODE) { throw 'Development web build failed.' }
    if ($Review) {
        powershell.exe -NoProfile -STA -File "$PSScriptRoot/stripe-sandbox-key.ps1"
        if ($LASTEXITCODE) { throw 'Sandbox credential entry cancelled.' }
        try {
            python scripts/review-stripe-sandbox.py
            if ($LASTEXITCODE) { throw 'Stripe sandbox review did not complete.' }
        } finally {
            & "$PSScriptRoot/stripe-sandbox-key.ps1" -Forget
        }
    }
} finally {
    Pop-Location
}
