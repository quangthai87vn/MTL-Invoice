# Build a source-only package. Never include mail, output files or local secrets.
$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$files=@(
    '.dockerignore','Dockerfile','compose.yaml',
    'app/Mail.cs','app/Invoice.cs','app/InvoiceFilter.cs','app/InvoiceItems.cs',
    'app/InvoiceWorkbook.cs','app/MailboxWorkbook.cs','app/PortalBrowser.cs',
    'app/Sync.cs','app/InvoiceTemplate.xlsx',
    'web/MTLInvoice.Web.csproj','web/packages.lock.json','web/Program.cs','web/Worker.cs','web/ImapReader.cs',
    'web/wwwroot/app.js','web/wwwroot/app.css','web/wwwroot/index.html','web/wwwroot/icons.svg',
    'deploy/chromium-seccomp.json','deploy/PLAYWRIGHT-LICENSE.txt','deploy/start.sh','deploy/start.ps1',
    'deploy/backup.sh','deploy/update.sh','deploy/restore.sh','deploy/package.ps1','docs/DOCKER.md'
)
foreach ($path in $files) {
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) {throw "Missing $path"}
}
$name='MTL-Invoice-Web-Docker.tar.gz'
tar -czf $name @files
if ($LASTEXITCODE -ne 0) {throw 'Failed to create package'}
$entries=tar -tzf $name
if ($LASTEXITCODE -ne 0 -or $entries.Count -ne $files.Count -or (Compare-Object $files $entries)) {throw 'Unexpected archive contents'}
$checksum=(Get-FileHash -Algorithm SHA256 -LiteralPath $name).Hash.ToLowerInvariant()
[IO.File]::WriteAllText((Join-Path $PWD "$name.sha256"),"$checksum  $name"+[char]10,[Text.Encoding]::ASCII)
Write-Output "$name  SHA256 $checksum"
