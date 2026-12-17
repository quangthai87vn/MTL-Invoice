$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
if (!(Test-Path -LiteralPath '.local')) {New-Item -ItemType Directory -Path '.local' | Out-Null}
$file=Join-Path $PWD '.local\web_password'
if (!(Test-Path -LiteralPath $file)) {
    $bytes=New-Object byte[] 30
    $rng=[System.Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    [IO.File]::WriteAllText($file,[Convert]::ToBase64String($bytes))
}
if (!(Test-Path -LiteralPath $file -PathType Leaf)) {throw 'Check .local/web_password'}
docker compose up -d --build --wait
if ($LASTEXITCODE -ne 0) {throw 'Docker Compose failed'}
Write-Output 'MTL Invoice Web - password in .local\web_password'
