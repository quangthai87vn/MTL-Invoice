# Build a source-only package. Never include mail, output files or local secrets.
param([string]$OutputDirectory='.')
$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$files=@(
    '.dockerignore','Dockerfile','compose.yaml',
    'app/Mail.cs','app/Invoice.cs','app/InvoiceFilter.cs','app/InvoiceItems.cs',
    'app/InvoiceWorkbook.cs','app/MailboxWorkbook.cs','app/PortalBrowser.cs',
    'app/Sync.cs','app/InvoiceTemplate.xlsx',
    'web/MTLInvoice.Web.csproj','web/packages.lock.json','web/Program.cs','web/Worker.cs','web/ImapReader.cs',
    'web/wwwroot/app.js','web/wwwroot/app.css','web/wwwroot/index.html','web/wwwroot/icons.svg',
    'web/wwwroot/legacy.html','web/wwwroot/access.css','web/wwwroot/intake.js','web/wwwroot/access.js',
    'deploy/init-db.sh','deploy/fresh.sh','docs/P1.md','docs/P2.md','docs/P3.md',
    'web/wwwroot/workspace.js','web/wwwroot/workspace.css','docs/P4.md','docs/P5.md',
    'web/wwwroot/books.js','web/wwwroot/books.css',
    'deploy/chromium-seccomp.json','deploy/PLAYWRIGHT-LICENSE.txt','deploy/start.sh','deploy/start.ps1',
    'deploy/backup.sh','deploy/update.sh','deploy/restore.sh','deploy/package.ps1','docs/DOCKER.md','docs/UBUNTU.md'
)
foreach ($dir in 'web/Access','web/Intake','web/Books','web/Migrations') {
    $files+=@(Get-ChildItem -LiteralPath $dir -File -Filter '*.cs' | Sort-Object Name | ForEach-Object {"$dir/$($_.Name)"})
}
foreach ($path in $files) {
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) {throw "Missing $path"}
}
$name='MTL-Invoice-Web-Docker.tar.gz'
$out=Join-Path (Resolve-Path -LiteralPath $OutputDirectory).Path $name
tar -czf $out @files
if ($LASTEXITCODE -ne 0) {throw 'Failed to create package'}
$entries=tar -tzf $out
if ($LASTEXITCODE -ne 0 -or $entries.Count -ne $files.Count -or (Compare-Object $files $entries)) {throw 'Unexpected archive contents'}
$checksum=(Get-FileHash -Algorithm SHA256 -LiteralPath $out).Hash.ToLowerInvariant()
[IO.File]::WriteAllText("$out.sha256","$checksum  $name"+[char]10,[Text.Encoding]::ASCII)
Write-Output "$name  SHA256 $checksum"
