# Docker Desktop, Git Bash and PowerShell 7. Only synthetic, disposable projects.
param([switch]$FromP1,[switch]$FromP2,[switch]$FromP3)
if (($FromP1 -and $FromP2) -or ($FromP3 -and ($FromP1 -or $FromP2))) {throw 'Choose one source version.'}
$ErrorActionPreference='Stop'
$bash=Join-Path $env:ProgramFiles 'Git/bin/bash.exe'
if (!(Test-Path -LiteralPath $bash)) {throw 'Install Git Bash to test Linux scripts.'}
$endpoint=docker context inspect --format '{{.Endpoints.docker.Host}}'
if ($LASTEXITCODE -ne 0 -or $endpoint -notmatch '^npipe://' -or $env:DOCKER_HOST -or $env:COMPOSE_FILE -or $env:COMPOSE_ENV_FILES) {
    throw 'Use a local Docker Desktop socket without overrides.'
}
$project='mtl-invoice-fixture-'+[Guid]::NewGuid().ToString('N')
$previous=@($env:COMPOSE_PROJECT_NAME,$env:MTL_TAG,$env:MSYS_NO_PATHCONV,$env:MTL_TRUSTED_PROXY,$env:MTL_SECURE_COOKIE)
$env:MSYS_NO_PATHCONV='1'
$env:MTL_TAG='p4-package-check'
$env:MTL_TRUSTED_PROXY=''
$env:MTL_SECURE_COOKIE='false'
Push-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$root=Join-Path $PWD ".work/$project"
$projects=@()
function Invoke-PackageCommand([string]$cmd) {
    & $cmd @args
    if ($LASTEXITCODE -ne 0) {throw "Package check failed ($cmd, code $LASTEXITCODE)"}
}
function Open-TestPackage([string]$suffix) {
    $env:COMPOSE_PROJECT_NAME=$project+$suffix
    $path=Join-Path $root $suffix
    [IO.Directory]::CreateDirectory($path) | Out-Null
    Set-Location -LiteralPath $path
    if (($FromP1 -or $FromP2 -or $FromP3) -and $suffix -eq 'original') {
        Invoke-PackageCommand tar '-xzf' "$root/previous.tar.gz"
    } else {
        Invoke-PackageCommand tar '-xzf' "$root/MTL-Invoice-Web-Docker.tar.gz"
    }
    [IO.Directory]::CreateDirectory("$path/sample") | Out-Null
    @'
services:
  web:
    ports: !reset []
    volumes:
      - ./sample:/history:ro
    environment:
      MTL_IMAP_HOST: ""
      MTL_IMAP_ACCOUNTS: ""
networks:
  default:
    internal: true
'@ | Set-Content -Encoding utf8 -LiteralPath compose.override.yaml
    $config=(docker compose config --format json) | ConvertFrom-Json
    if ($LASTEXITCODE -ne 0 -or $config.name -ne $env:COMPOSE_PROJECT_NAME -or $config.services.web.ports -or
        $config.services.db.ports -or !$config.networks.default.internal -or !$config.networks.private.internal) {throw 'Unexpected Docker scope'}
}
function Test-PackageLogin([string]$js) {
    ($session+[Environment]::NewLine+$js) | docker compose exec -T web node -
    if($LASTEXITCODE -ne 0) {throw 'Package login check failed'}
}
try {
    [IO.Directory]::CreateDirectory($root) | Out-Null
    $session=Get-Content -Raw -LiteralPath integration/session.cjs
    & .\deploy\package.ps1 -OutputDirectory $root
    if ($FromP1 -or $FromP2 -or $FromP3) {
        $previousTag=if($FromP1){'p1'}elseif($FromP2){'p2'}else{'p3'}
        $pin=if($FromP3){'e954a66906ca3832cad106292f53fc92b773129c29983c8fbf4316a4de62ee0b'}elseif($FromP1){'8dd1a60e645d0554c8276f007aae315fc58a7a5c2f1331802b237b4603395737'}else{'e405367a54f9989479addb09fb68766eb464023d6bca489a18fec3fce910d376'}
        Copy-Item -LiteralPath ".work/$previousTag-release/MTL-Invoice-Web-Docker.tar.gz" -Destination "$root/previous.tar.gz"
        if ((Get-FileHash -LiteralPath "$root/previous.tar.gz").Hash -ne $pin) {
            throw 'Expected a pinned local source-only release.'
        }
    }
    Open-TestPackage 'original'
    $projects+='original'
    Invoke-PackageCommand $bash 'deploy/start.sh'
    @('root@example.org','Fixture-only-Password-321!') | docker compose exec -T web dotnet MTLInvoice.Web.dll --bootstrap
    if($LASTEXITCODE -ne 0){throw 'Bootstrap failed'}
    Test-PackageLogin @'
(async()=>{
  const client=session();
  await client.login();
  await client.request("v2/companies",{name:"Fixture",shortName:"Test",taxId:"0999999900",proposedEmail:"test@example.org"});
  fs.writeFileSync("/data/test-cookie",client.cookie(),{mode:0o600});
})().catch(e=>{console.error(e.stack);process.exitCode=1});
'@
    if($FromP2 -or $FromP3){
        $invoice='<HDon><DLHDon><TTChung><SHDon>00007</SHDon><KHMSHDon>1</KHMSHDon><KHHDon>C26ABC</KHHDon><NLap>2026-12-01</NLap><DVTTe>VND</DVTTe></TTChung><NDHDon><NBan><Ten>Nhà bán</Ten><MST>0111111111</MST></NBan><NMua><Ten>Fixture</Ten><MST>0999999900</MST></NMua><DSHHDVu><HHDVu><THHDVu>Hàng thử</THHDVu><ThTien>200</ThTien></HHDVu></DSHHDVu><TToan><TgTTTBSo>200</TgTTTBSo></TToan></NDHDon></DLHDon></HDon>'
        [IO.File]::WriteAllText("$PWD/sample/test.xml",$invoice)
        $hash=(Get-FileHash sample/test.xml).Hash
        [IO.File]::WriteAllText("$PWD/sample/.mtl-inbox-test@example.org.json",'["'+$hash+'"]')
        Test-PackageLogin @'
(async()=>{
  const client=session();await client.login();
  const co=(await client.request("v2/me")).companies[0];
  const body={source:"test@example.org",companyId:co.id,taxId:"0999999900",revision:(await client.request("v2/admin/history")).revision};
  await client.request("v2/admin/history/map",body);
  await client.request("v2/admin/history/import",{...body,confirm:true});
  assert.equal((await client.request("v2/companies/"+co.id+"/sync-summary")).items,1);
  fs.writeFileSync("/data/test-p2","ok");
})().catch(e=>{console.error(e.stack);process.exitCode=1});
'@
    }
    if ($FromP1 -or $FromP2 -or $FromP3) {Invoke-PackageCommand tar '-xzf' "$root/MTL-Invoice-Web-Docker.tar.gz"}
    Invoke-PackageCommand $bash 'deploy/update.sh'
    $expected=if($FromP1){'mtl-invoice-p1'}elseif($FromP2){'mtl-invoice-p2'}else{'mtl-invoice-p3'}
    if ((Get-Content -Path backups/*/format) -ne $expected){throw 'Invalid pre-update snapshot'}
    Test-PackageLogin @'
(async()=>{
  const client=session();
  await client.login();
  const data=await client.request("v2/admin/mailboxes");
  assert.equal(data.items[0].name,"Fixture");
  assert.equal(data.items[0].current,null);
  const list=await client.request("v2/companies/"+data.items[0].companyId+"/invoices?q=hang+thu");
  const home=await client.request("v2/companies/"+data.items[0].companyId+"/overview");
  assert.equal(home.totals.total,list.total);
  assert.equal((await fetch(new URL("/workspace.js",base))).status,200);
  if(fs.existsSync("/data/test-p2"))assert.equal(list.items[0].number,"00007");
})().catch(e=>{console.error(e.stack);process.exitCode=1});
'@
    Write-Output "PASS $expected to P4, original company preserved, migrated search keys checked"
    Invoke-PackageCommand $bash 'deploy/backup.sh' '--keep-stopped'
    $backup=(Get-ChildItem -LiteralPath backups -Directory | Sort-Object Name -Descending | Select-Object -First 1).Name
    if(!$backup -or (Get-Content -LiteralPath "backups/$backup/format") -ne 'mtl-invoice-p3'){throw 'No P3 backup'}
    Write-Output 'PASS packaged image, startup, login, company, backup and update'
    Open-TestPackage 'recovery'
    $projects+='recovery'
    Invoke-PackageCommand $bash 'deploy/restore.sh' "../original/backups/$backup"
    Test-PackageLogin @'
(async()=>{
  const old=fs.readFileSync("/data/test-cookie","utf8");
  assert.equal((await fetch(base+"v2/me",{headers:{Cookie:old}})).status,401);
  const client=session();
  await client.login();
  assert.equal((await client.request("v2/me")).companies[0].name,"Fixture");
  if(fs.existsSync("/data/test-p2")){
    const co=(await client.request("v2/me")).companies[0];
    const invoices="v2/companies/"+co.id+"/invoices";
    const book=await client.request(invoices+"?q=nha+ban");
    assert.equal(book.lines,1);
    assert.match((await client.request(invoices+"/"+book.items[0].id+"/xml")).toString(),/00007/);
  }
  assert((await client.request("v2/admin/audit-events")).total>=4);
})().catch(e=>{console.error(e.stack);process.exitCode=1});
'@
    Write-Output 'PASS restored DB, audit, company, TOTP, old session revoked'
    $env:MTL_SECURE_COOKIE='true'
    $env:MTL_TRUSTED_PROXY='127.0.0.1'
    Invoke-PackageCommand docker 'compose' 'up' '-d' '--no-build' '--wait'
    $insecure=docker compose exec -T web curl -s -o /dev/null -w '%{http_code}' http://127.0.0.1:8080/api/v2/auth/csrf
    if ($LASTEXITCODE -ne 0 -or $insecure -ne '400') {throw 'Unexpected HTTP access'}
    $headers=docker compose exec -T web curl -fsSD - -o /dev/null -H 'X-Forwarded-Proto: https' http://127.0.0.1:8080/api/v2/auth/csrf
    if($LASTEXITCODE -ne 0 -or !($headers -match '^Set-Cookie: .*secure.*samesite=strict.*httponly')){throw 'Secure cookie check failed'}
    Test-PackageLogin @'
const plain=globalThis.fetch;
globalThis.fetch=async (url,options)=>{
  options.headers["X-Forwarded-Proto"]="https";
  const result=await plain(url.replace("localhost","127.0.0.1"),options);
  for(const header of result.headers.getSetCookie()){
    if(header.startsWith("mtl.v2.session=")){
      assert(/; secure/i.test(header)&&/; samesite=strict/i.test(header)&&/; httponly/i.test(header));
      confirmed=true;
    }
  }
  return result;
};
let confirmed=false;
(async()=>{const client=session();await client.login();assert(confirmed)})().catch(e=>{console.error(e.stack);process.exitCode=1});
'@
    Write-Output 'PASS trusted local proxy with Secure, SameSite and HttpOnly cookie'
    Write-Output "Package in $root"
} catch {
    if ($projects.Count -and $projects[-1] -eq (Split-Path $PWD -Leaf)) {
        docker compose logs --tail 30 db web 2>&1 | Select-String 'Exception|authentication failed|FATAL|error:'
    }
    throw
} finally {
    foreach ($name in $projects) {
        Set-Location -LiteralPath (Join-Path $root $name)
        $env:COMPOSE_PROJECT_NAME=$project+$name
        docker compose -p "$project$name" down --volumes
        if ($LASTEXITCODE -ne 0) {Write-Warning "Check cleanup of $project$name"}
    }
    $env:COMPOSE_PROJECT_NAME,$env:MTL_TAG,$env:MSYS_NO_PATHCONV,$env:MTL_TRUSTED_PROXY,$env:MTL_SECURE_COOKIE=$previous
    Pop-Location
}
