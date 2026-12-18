$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
if (Test-Path -LiteralPath '.local\web_password') {throw 'Pre-P1 install. Use a separate project and folder.'}
$files=@('.local\db_owner','.local\db_password')
if (!(Test-Path -LiteralPath '.local')) {New-Item -ItemType Directory -Path '.local' | Out-Null}
if (!(Test-Path -LiteralPath $files[0]) -and !(Test-Path -LiteralPath $files[1])) {
    $config=docker compose config
    if ($LASTEXITCODE -ne 0 -or !(($config -join [Environment]::NewLine) -match '(?m)^name: ([a-z0-9_-]+)\s*$')) {throw 'Invalid project'}
    $existing=docker volume ls -q --filter "label=com.docker.compose.project=$($Matches[1])"
    if ($LASTEXITCODE -ne 0 -or $existing) {throw 'Use a fresh project name or recover the original database secrets.'}
    $rng=[System.Security.Cryptography.RandomNumberGenerator]::Create()
    try {
        foreach($file in $files){
            $bytes=New-Object byte[] 32
            $rng.GetBytes($bytes)
            $stream=[IO.File]::Open((Join-Path $PWD $file),[IO.FileMode]::CreateNew)
            try {$stream.Write([Text.Encoding]::ASCII.GetBytes([Convert]::ToBase64String($bytes)),0,44)} finally {$stream.Dispose()}
        }
    } finally {$rng.Dispose()}
}
foreach ($file in $files) {
    if (!(Test-Path -LiteralPath $file -PathType Leaf) -or (Get-Item -LiteralPath $file).Length -lt 24) {throw "Check $file"}
}
docker compose up -d --build --wait
if ($LASTEXITCODE -ne 0) {throw 'Docker Compose failed'}
Write-Output 'First Super Admin only: docker compose exec web dotnet MTLInvoice.Web.dll --bootstrap'
