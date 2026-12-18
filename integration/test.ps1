# Disposable Compose projects only. Keep workstation settings and secrets out of Compose.
param([switch]$P0, [switch]$Demo, [switch]$P1, [switch]$P2, [switch]$P3, [switch]$P4, [switch]$P5, [switch]$P6, [switch]$ApiOnly, [switch]$Xml)
$ErrorActionPreference='Stop'
if ($Xml) {
    if ($PSBoundParameters.Count -ne 1) {throw 'Run XML checks separately.'}
    $P2=$true
}
if ($P5) {
    if ($P0 -or $Demo -or $P1 -or $P2 -or $P3 -or $P4 -or $ApiOnly) {throw 'Run the P5 drill separately.'}
    & "$PSScriptRoot/p5.ps1"
    return
}
Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$project='mtl-invoice-fixture-'+[Guid]::NewGuid().ToString('N')
if($P6){
    if($P0 -or $P1 -or $P2 -or $P3 -or $P4 -or $Demo -or $ApiOnly){throw 'Run P6 separately'}
    $P2=$true
    $project='mtl-invoice-fixture-p6-'+[Guid]::NewGuid().ToString('N')
}
$root=Join-Path $PWD ".work/$project"
$restored="$project-restored"
$prior=@($env:MTL_TAG,$env:MTL_SECURE_COOKIE,$env:MTL_TEST_SUITE)
function Invoke-FixtureCompose {
    & docker @compose @args
    if ($LASTEXITCODE -ne 0) {throw "Docker integration test failed ($args)"}
}
function Get-FixtureArgs([string]$name) {
    @('compose','--env-file',"$root/test.env",'-p',$name,'-f','compose.yaml','-f','integration/compose.test.yaml')
    if($P2){@('-f','integration/compose.p2.yaml')}
}
$projects=@()
try {
    $endpoint=docker context inspect --format '{{.Endpoints.docker.Host}}'
    if ($LASTEXITCODE -ne 0 -or $endpoint -notmatch '^(npipe|unix)://' -or $env:DOCKER_HOST) {
        throw 'Use a local Docker socket without a DOCKER_HOST override.'
    }
    if ($Demo) { $P0=$true }
    if ($P4) { $P3=$true }
    if ($P3) { $P2=$true }
    if ($P0 -and $P1) {throw 'Run P1 separately from P0.'}
    $env:MTL_TAG=if($P6){'p6-check'}elseif($P4){'p4-check'}elseif($P3){'p3-check'}elseif($P1){'p1-check'}elseif($P2){'p2-check'}else{'check'}
    if ($Xml) { $env:MTL_TAG='xml-check' }
    $env:MTL_SECURE_COOKIE='false'
    if ($P2 -and ($P1 -or $P0)) {throw 'Run P2 separately.'}
    $env:MTL_TEST_SUITE=if($P2){'p2'}elseif($P0){'p0'}else{'basic'}
    [IO.Directory]::CreateDirectory($root) | Out-Null
    [IO.File]::WriteAllText("$root/test.env",'# isolated fixture')
    foreach($secret in 'db_owner','db_password'){
        [IO.File]::WriteAllText("$root/$secret",[Guid]::NewGuid().ToString('N'))
    }
    $compose=Get-FixtureArgs $project
    $projects+=$project
    Invoke-FixtureCompose up -d --build --wait
    if ($P1) {
        Invoke-FixtureCompose exec -T web node /fixture/p1-bootstrap.cjs
        Invoke-FixtureCompose exec -T web node /fixture/check.cjs
        Invoke-FixtureCompose exec -T web node /fixture/p1-check.cjs
        $expire='UPDATE "Invitations" SET "Expires" = now() WHERE "Email" = ''expired@example.org'' RETURNING "Id";'
        $expire | & docker @compose exec -T db psql -v ON_ERROR_STOP=1 -U postgres -d invoice
        if($LASTEXITCODE -ne 0){throw 'Expiry setup failed'}
        Invoke-FixtureCompose exec -T web node /fixture/p1-browser.cjs
        Invoke-FixtureCompose cp web:/tmp/screens "$root/screens"
        # Preserve the DB and /tmp fixture, restart before testing a full login rate window.
        Invoke-FixtureCompose restart web
        Invoke-FixtureCompose up -d --no-build --wait
        Invoke-FixtureCompose exec -T web node /fixture/p1-check.cjs --final
        $leaks = & docker @compose logs web db 2>&1 | Select-String 'Fixture-only-Password|fixture-mail-secret|#invite=|passwordHash=|[?&]token='
        if ($leaks) {throw 'Sensitive value in application logs'}
        Write-Output "PASS P1.01-13. Screenshots in $root/screens"
        return
    }
    @('root@example.org','Fixture-only-Password-321!') | & docker @compose exec -T web dotnet MTLInvoice.Web.dll --bootstrap
    if($LASTEXITCODE -ne 0){throw 'Bootstrap failed'}
    if($P6){
        Invoke-FixtureCompose exec -T web node /fixture/p6-check.cjs
        # A second process exercises session revocation in a fresh rate-limit window.
        Invoke-FixtureCompose restart web
        Invoke-FixtureCompose up -d --no-build --wait
        & "$PSScriptRoot/p6-race.ps1" -Project $project
        Invoke-FixtureCompose exec -T web node /fixture/p6-browser.cjs
        Invoke-FixtureCompose cp web:/tmp/screens "$root/screens"
        Invoke-FixtureCompose cp web:/tmp/mtl-bundle.zip "$root/mtl-bundle.zip"
        python -X utf8 -B integration/p6-bundle.py "$root/mtl-bundle.zip"
        if($LASTEXITCODE){throw 'Bundle check failed'}
        $leaks=& docker @compose logs web db 2>&1 | Select-String 'fixture-mail-secret|Fixture-only-Password|#invite=|passwordHash=|[?&]token='
        if($leaks){throw 'Sensitive fixture value in logs'}
        Write-Output "PASS P6 reports, screenshots in $root"
        return
    }
    if($P2){
        Invoke-FixtureCompose exec -T web node /fixture/check.cjs --p0
        if($Xml){Invoke-FixtureCompose exec -T web node /fixture/p2-data.cjs --xml}
        elseif($P3){Invoke-FixtureCompose exec -T web node /fixture/p2-data.cjs --books}
        else{Invoke-FixtureCompose exec -T web node /fixture/p2-data.cjs}
        Invoke-FixtureCompose cp web:/tmp/source/. "$root/history"
        Invoke-FixtureCompose exec -T web node /fixture/p2-check.cjs
        # Reproduce one scoped P5 membership without enabling new Admin grants through the API.
        $scoped='UPDATE "Members" SET "Role"=''Admin'' WHERE "UserId"=(SELECT "Id" FROM "AspNetUsers" WHERE "Email"=''admin@example.org''); DELETE FROM "Sessions" WHERE "UserId"=(SELECT "Id" FROM "AspNetUsers" WHERE "Email"=''admin@example.org'');'
        $scoped | & docker @compose exec -T db psql -v ON_ERROR_STOP=1 -U postgres -d invoice
        if($LASTEXITCODE){throw 'Scoped user setup failed'}
        Invoke-FixtureCompose restart web
        Invoke-FixtureCompose up -d --no-build --wait
        Invoke-FixtureCompose exec -T web node /fixture/p2-check.cjs --resume
        if ($Xml) {
            Invoke-FixtureCompose exec -T web node /fixture/xml-check.cjs
            Invoke-FixtureCompose cp web:/tmp/vnd.xlsx "$root/vnd.xlsx"
            Invoke-FixtureCompose cp web:/tmp/vnd.png "$root/vnd.png"
            Write-Output "PASS XML review, screenshots and workbook in $root"
            return
        }
        if($P3){
            Invoke-FixtureCompose exec -T web node /fixture/p3-check.cjs
            if(!$ApiOnly){
                Invoke-FixtureCompose exec -T web node /fixture/p3-browser.cjs
                if($P4){
                    Invoke-FixtureCompose restart web
                    Invoke-FixtureCompose up -d --no-build --wait
                    try { Invoke-FixtureCompose exec -T web node /fixture/p4-browser.cjs }
                    finally { Invoke-FixtureCompose cp web:/tmp/screens "$root/screens" }
                } else { Invoke-FixtureCompose cp web:/tmp/screens "$root/screens" }
                Write-Output "Browser screens in $root/screens"
            }
            Invoke-FixtureCompose exec -T web node /fixture/p3-check.cjs --final
            Invoke-FixtureCompose cp web:/tmp/p3 "$root/results"
            python -X utf8 -B integration/p3-excel.py "$root/results" "$ApiOnly"
            if ($LASTEXITCODE -ne 0) {throw 'P3 workbook comparison failed'}
            Get-Content -Raw integration/p3-scale.sql | & docker @compose exec -T db psql -v ON_ERROR_STOP=1 -U postgres -d invoice
            if ($LASTEXITCODE -ne 0) {throw 'P3 scale setup failed'}
            Invoke-FixtureCompose exec -T web node /fixture/p3-check.cjs --scale
            $leaks=& docker @compose logs web db 2>&1 | Select-String 'fixture-mail-secret|TestCodeOnly|Fixture-only-Password|TestPrivateNote|secret=|[?&]sc='
            if ($leaks) {throw 'Sensitive data in logs'}
            return
        }
        Invoke-FixtureCompose exec -T mock touch /data/fail-beta /data/second
        Invoke-FixtureCompose exec -T web node /fixture/p2-check.cjs --failure
        Invoke-FixtureCompose exec -T mock mv /data/fail-beta /data/reset
        Invoke-FixtureCompose exec -T web node /fixture/p2-check.cjs --reset
        Invoke-FixtureCompose exec -T web node /fixture/p2-browser.cjs
        Invoke-FixtureCompose cp web:/tmp/screens "$root/screens"
        Write-Output "P2 screens in $root/screens"
        Get-Content -Raw integration/p2-database.sql | & docker @compose exec -T db psql -v ON_ERROR_STOP=1 -U postgres -d invoice
        if($LASTEXITCODE -ne 0){throw 'Company ledger integrity failed'}
        $leaks=& docker @compose logs web db 2>&1 | Select-String 'fixture-mail-secret|TestCodeOnly|Fixture-only-Password|secret=|[?&]sc='
        if ($leaks) {throw 'Found fixture secret in logs'}
    } elseif (!$P0) {
        Invoke-FixtureCompose exec -T web node /fixture/check.cjs
        Invoke-FixtureCompose exec -T web node /fixture/browser.cjs
        Invoke-FixtureCompose exec -T web node /fixture/check.cjs --restart --pause
        Invoke-FixtureCompose up -d --no-deps --force-recreate --wait web
        Invoke-FixtureCompose exec -T web node /fixture/check.cjs --restart --paused
        return
    }
    if($P0){
        Invoke-FixtureCompose exec -T web node /fixture/check.cjs --p0
        Invoke-FixtureCompose exec -T web node /fixture/browser.cjs --p0
        Invoke-FixtureCompose cp web:/tmp/p0 "$root/results"
    }

    # Transfer the stopped fixture's /data and /keys into a new project.
    # Store the temporary archive only in the first project's disposable volume.
    Invoke-FixtureCompose stop web
    Invoke-FixtureCompose exec -T db pg_dump -U postgres -Fc -f /tmp/test.dump invoice
    Invoke-FixtureCompose cp db:/tmp/test.dump "$root/test.dump"
    $backup=$project+'_certs:/backup'
    Invoke-FixtureCompose run --rm --no-deps -T -v $backup --entrypoint sh web /fixture/p0-volumes.sh backup
    $target=Join-Path $PWD ".work/$restored"
    [IO.Directory]::CreateDirectory($target) | Out-Null
    if($P2){Copy-Item -LiteralPath "$root/history" -Destination "$target/history" -Recurse}
    foreach($secret in 'db_owner','db_password'){
        Copy-Item -LiteralPath "$root/$secret" -Destination "$target/$secret"
        if ((Get-FileHash "$root/$secret").Hash -ne (Get-FileHash "$target/$secret").Hash) {throw 'Secret mismatch'}
    }
    $compose=Get-FixtureArgs $restored
    $projects+=$restored
    Invoke-FixtureCompose run --rm --no-deps -T -v ($backup+':ro') --entrypoint sh web /fixture/p0-volumes.sh restore
    Invoke-FixtureCompose up -d --no-build --wait db
    Invoke-FixtureCompose cp "$root/test.dump" db:/tmp/test.dump
    Invoke-FixtureCompose exec -T db pg_restore -U postgres -d invoice --exit-on-error /tmp/test.dump
    Invoke-FixtureCompose up -d --no-build --wait
    if($P2){
        Invoke-FixtureCompose exec -T web node /fixture/p2-check.cjs --restored
        Get-Content -Raw integration/p2-database.sql | & docker @compose exec -T db psql -v ON_ERROR_STOP=1 -U postgres -d invoice
        if($LASTEXITCODE -ne 0){throw 'Restored ledger integrity failed'}
        return
    }
    Invoke-FixtureCompose exec -T web node /fixture/check.cjs --p0 --restored
    Invoke-FixtureCompose exec -T mock touch /data/fail-beta
    Invoke-FixtureCompose exec -T web node /fixture/check.cjs --p0 --failure
    Invoke-FixtureCompose exec -T mock mv /data/fail-beta /data/reset
    Invoke-FixtureCompose exec -T web node /fixture/check.cjs --p0 --reset
    Invoke-FixtureCompose cp web:/tmp/p0/history.xlsx "$root/results/history.xlsx"
    $check=@("$root/results")
    if ($Demo) {
        [IO.Directory]::CreateDirectory("$root/preview") | Out-Null
        docker run --rm --network none --init --cap-drop ALL --security-opt no-new-privileges:true `
            --security-opt seccomp=./deploy/chromium-seccomp.json `
            --mount "type=bind,source=$PWD/integration/fixtures/MTL-Invoice-Demo.html,target=/sample.html,readonly" `
            --mount "type=bind,source=$PWD/integration/p0-demo.cjs,target=/demo.cjs,readonly" `
            --mount "type=bind,source=$root/preview,target=/out" `
            --entrypoint node mtl-invoice-web:check /demo.cjs
        if ($LASTEXITCODE -ne 0) {throw 'Offline demo check failed'}
        $check+="$root/preview"
    }
    python -X utf8 integration/p0-excel.py @check
    if ($LASTEXITCODE -ne 0) {throw 'Workbook comparison failed'}
    Write-Output "Synthetic files in $root/results"
} catch {
    if($projects.Count) {
        & docker @compose logs --tail 80 web db 2>&1 | Select-String 'Exception|fail:|ERROR:|FATAL:|^.*error:|Stack trace| at MTLInvoice|Intake run|scheduler temporarily'
    }
    throw
} finally {
    foreach($name in $projects) {
        $compose=Get-FixtureArgs $name
        docker @compose down --volumes
        if ($LASTEXITCODE -ne 0) {Write-Warning "Check fixture cleanup for $name"}
    }
    $env:MTL_TAG,$env:MTL_SECURE_COOKIE,$env:MTL_TEST_SUITE=$prior
    Pop-Location
}
