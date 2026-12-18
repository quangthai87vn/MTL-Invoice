# Exercise the actual install, upgrade, backup, restore and rollback scripts in isolated projects.
param([switch]$P6)
$ErrorActionPreference='Stop'
$phase=if($P6){'p6'}else{'p5'}
$bash=Join-Path $env:ProgramFiles 'Git/bin/bash.exe'
if (!(Test-Path -LiteralPath $bash)){throw 'Git Bash required'}
$endpoint=docker context inspect --format '{{.Endpoints.docker.Host}}'
if ($LASTEXITCODE -ne 0 -or $endpoint -notmatch '^npipe://' -or $env:DOCKER_HOST -or $env:COMPOSE_FILE -or $env:COMPOSE_ENV_FILES) {
    throw 'Expected local Docker Desktop without overrides'
}
$project='mtl-invoice-fixture-'+[Guid]::NewGuid().ToString('N')
$vars='COMPOSE_PROJECT_NAME','MTL_TAG','MSYS_NO_PATHCONV','MTL_TRUSTED_PROXY','MTL_SECURE_COOKIE'
$prior=@{}
foreach($key in $vars){$prior[$key]=[Environment]::GetEnvironmentVariable($key)}
$env:MSYS_NO_PATHCONV='1'
$env:MTL_TRUSTED_PROXY=''
$env:MTL_SECURE_COOKIE='false'
Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$repo=$PWD.Path
$root=Join-Path $repo ".work/$project"
$projects=@{}
function Invoke-DrillCommand([string]$cmd) {
    & $cmd @args
    if ($LASTEXITCODE -ne 0){throw "Failure in $cmd $args"}
}
function Enter-Drill([string]$name,[string]$archive) {
    $env:COMPOSE_PROJECT_NAME="$project-$name"
    $env:MTL_TAG="${phase}-$name-check"
    $folder=Join-Path $root $name
    [IO.Directory]::CreateDirectory($folder) | Out-Null
    Set-Location -LiteralPath $folder
    Invoke-DrillCommand tar -xzf "$root/$archive"
    @'
services:
  web:
    ports: !reset []
    volumes:
      - ../sample:/history:ro
      - ../../../integration:/fixture:ro
      - testcerts:/fixture-certs:ro
    environment:
      MTL_TRUSTED_PROXY: ""
      MTL_IMAP_HOST: ""
      MTL_IMAP_ACCOUNTS: ""
      SSL_CERT_FILE: /fixture-certs/ca.crt
    depends_on:
      mock:
        condition: service_healthy
  mock:
    image: mtl-invoice-web:${MTL_TAG}
    pull_policy: never
    environment:
      MTL_TEST_SUITE: p2
      MTL_TEST_TRACE: "1"
    entrypoint: ["sh","/fixture/start.sh"]
    volumes:
      - ../../../integration:/fixture:ro
      - testcerts:/data
    networks:
      default:
        aliases: [imap.test]
    healthcheck:
      test: ["CMD","test","-f","/data/ready"]
      interval: 2s
      timeout: 2s
      retries: 20
volumes:
  testcerts:
networks:
  default:
    internal: true
'@ | Set-Content -Encoding utf8 -LiteralPath compose.override.yaml
    $config=docker compose config --format json | ConvertFrom-Json
    if ($LASTEXITCODE -ne 0 -or $config.name -ne "$project-$name" -or $config.services.web.ports -or
        $config.services.mock.ports -or $config.services.db.ports -or !$config.networks.default.internal -or
        !$config.networks.private.internal -or $config.services.web.image -ne "mtl-invoice-web:${phase}-$name-check" -or
        @($config.services.web.volumes|Where-Object {$_.target -eq '/history' -and $_.read_only}).Count -ne 1) {
        throw 'Unexpected Compose scope'
    }
    $projects[$name]=$folder
}
function Invoke-DrillStage([string]$stage) {
    Invoke-DrillCommand docker compose exec -T web node /fixture/p5-drill.cjs $stage $phase.ToUpperInvariant()
    if ($stage -notin 'generate','restart') {
        Invoke-DrillCommand docker compose cp web:/tmp/results "$root/evidence/$stage"
    }
}
try {
    [IO.Directory]::CreateDirectory("$root/evidence") | Out-Null
    [IO.Directory]::CreateDirectory("$root/sample") | Out-Null
    Write-Output "$phase isolated test in $root"
    $pkg="MTL-Invoice-Web-Docker.tar.gz"
    if ($P6) {
        git -c "safe.directory=$($repo.Replace('\','/'))" archive --format=tar.gz --output="$root/base.tar.gz" 250ac4a5f2ce68b8535f4c37a34c5f92bcccda62 app web compose.yaml Dockerfile deploy .dockerignore
        if($LASTEXITCODE){throw "P5 archive failed"}
    } else {
    $pin='0b53facbf2e7fb7068e1945d1a395a029bf0368f661b306098e5c2051621f925'
    Copy-Item -LiteralPath ".work/p4-release/$pkg" -Destination "$root/base.tar.gz"
    if ((Get-FileHash -LiteralPath "$root/base.tar.gz").Hash -ne $pin){throw 'Original P4 source checksum mismatch'}
    }
    & .\deploy\package.ps1 -OutputDirectory $root
    Enter-Drill 'upgrade' 'base.tar.gz'
    Invoke-DrillCommand $bash 'deploy/start.sh'
    @('root@example.org','Fixture-only-Password-321!') | docker compose exec -T web dotnet MTLInvoice.Web.dll --bootstrap
    if($LASTEXITCODE -ne 0){throw 'Synthetic bootstrap failed'}
    Invoke-DrillStage 'generate'
    Invoke-DrillCommand docker compose cp web:/tmp/source/. "$root/sample"
    Invoke-DrillStage 'before'
    function Get-ReceiptCounts {
        $sql='SELECT (SELECT count(*) FROM "AspNetUsers"),(SELECT count(*) FROM "Members"),(SELECT count(*) FROM "Companies"),(SELECT count(*) FROM "Documents"),(SELECT count(*) FROM "Mailboxes"),(SELECT count(*) FROM "Invoices"),(SELECT count(*) FROM "InvoiceItems")'
        $result=docker compose exec -T db psql -U postgres -d invoice -Atc $sql
        if ($LASTEXITCODE -ne 0){throw 'Counts failed'}
        return $result
    }
    if($P6){$initial=Get-ReceiptCounts}
    Invoke-DrillCommand tar -xzf "$root/$pkg"
    Invoke-DrillCommand $bash 'deploy/update.sh'
    if ($P6) {Invoke-DrillCommand docker compose exec -T web dotnet MTLInvoice.Web.dll --migrate}
    if ($P6) {
        if((Get-ReceiptCounts) -ne $initial){throw 'P6 migration changed row counts'}
        Write-Output "PASS P6 two migrations accounts, members, companies, documents, mailboxes, invoices, items $initial"
    }
    $pre=@(Get-ChildItem -LiteralPath backups -Directory)
    if ($pre.Count -ne 1){throw 'Missing pre-update backup'}
    Invoke-DrillCommand docker compose exec -T mock touch /data/reset /data/second
    Invoke-DrillStage 'after'
    Invoke-DrillCommand $bash 'deploy/backup.sh' '--keep-stopped'
    $post=@(Get-ChildItem -LiteralPath backups -Directory | Where-Object {$_.Name -ne $pre[0].Name})
    if ($post.Count -ne 1){throw 'Missing post-update backup'}
    foreach($snap in $pre[0],$post[0]){
        $expected=if($snap.Name -eq $post[0].Name){'mtl-invoice-p6'}else{'mtl-invoice-p3'}
        if ((Get-Content -LiteralPath "$($snap.FullName)/format") -ne $expected){throw 'Unexpected data format'}
    }
    Enter-Drill 'recovery' $pkg
    # A damaged copy must be rejected before .local or a volume is created.
    Copy-Item -LiteralPath $post[0].FullName -Destination "$root/damaged" -Recurse
    Add-Content -LiteralPath "$root/damaged/invoice.dump" -Value 'fixture-only-invalid-checksum'
    & $bash deploy/restore.sh ../damaged
    if ($LASTEXITCODE -eq 0 -or (Test-Path -LiteralPath .local) -or
       (docker volume ls -q --filter "label=com.docker.compose.project=$env:COMPOSE_PROJECT_NAME")) {
        throw 'Damaged backup was used'
    }
    Write-Output 'PASS P5 damaged backup refused before initialization'
    Invoke-DrillCommand $bash 'deploy/restore.sh' "../upgrade/backups/$($post[0].Name)"
    Invoke-DrillStage 'restore'
    Invoke-DrillCommand docker compose restart web
    Invoke-DrillCommand docker compose up -d --wait --no-build
    Invoke-DrillStage 'restart'
    Invoke-DrillCommand docker compose stop web
    Enter-Drill 'rollback' 'base.tar.gz'
    Invoke-DrillCommand $bash 'deploy/restore.sh' "../upgrade/backups/$($pre[0].Name)"
    Invoke-DrillStage 'rollback'
    Invoke-DrillCommand python -X utf8 -B "$repo/integration/p5-evidence.py" "$root/evidence"
    Write-Output "PASS $phase drill in $root/evidence"
} catch {
    if($projects.Values -contains $PWD.Path){
        docker compose logs --tail 24 mock
        docker compose logs --tail 50 db web 2>&1 | Select-String 'IMAP probe|Exception|ERROR|FATAL|fail:| at MTLInvoice'
    }
    throw
} finally {
    foreach ($key in $projects.Keys) {
        Set-Location -LiteralPath $projects[$key]
        $env:COMPOSE_PROJECT_NAME="$project-$key"
        $env:MTL_TAG="${phase}-$key-check"
        docker compose -p "$project-$key" down --volumes
        if ($LASTEXITCODE -ne 0){Write-Warning "Check cleanup of $project-$key"}
    }
    foreach($key in $vars){[Environment]::SetEnvironmentVariable($key,$prior[$key])}
    Pop-Location
}
