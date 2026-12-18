# Only for isolated, disposable Compose test projects with no published ports.
param([Parameter(Mandatory)][string]$Project)
$ErrorActionPreference='Stop'
if($Project -notmatch '^mtl-invoice-fixture-p6[a-z0-9-]+$' -or (docker context show) -ne 'desktop-linux' -or $env:DOCKER_HOST){throw 'Expected a local fixture'}
$compose=@('compose','--env-file',".work/$Project/test.env",'-p',$Project,'-f','compose.yaml','-f','integration/compose.test.yaml','-f','integration/compose.p2.yaml')
$config=docker @compose config --format json | ConvertFrom-Json
if($config.name -ne $Project -or $config.services.web.ports -or !$config.networks.default.internal -or !$config.networks.private.internal){throw 'Unsafe scope'}
function Invoke-RaceSql([string]$sql) {
    $answer=docker @compose exec -T db psql -U postgres -d invoice -Atq -v ON_ERROR_STOP=1 -c $sql
    if($LASTEXITCODE){throw 'SQL fixture failed'}
    return $answer
}
# Re-deliver one synthetic job from a revoked session. Re-grant must not revive that session.
$insert=@'
INSERT INTO "Runs" ("Id","CompanyId","MailboxId","RequestedBy","RequestedSession","State","QueuedAt","Processed","Received")
SELECT gen_random_uuid(),r."CompanyId",r."MailboxId",r."RequestedBy",r."RequestedSession",'Queued',now(),0,0
FROM "Runs" r JOIN "AspNetUsers" u ON r."RequestedBy"=u."Id"
WHERE u."Email"='b@example.org' AND r."State"='Done' AND r."RequestedSession" IS NOT NULL
AND NOT EXISTS (SELECT 1 FROM "Sessions" s WHERE s."Id"=r."RequestedSession")
LIMIT 1 RETURNING "Id"
'@
$id=Invoke-RaceSql $insert
if (!$id) {
    # In a fresh run scans were initiated by B. Revoke B using the Super Admin session.
    docker @compose exec -T web node /fixture/p6-check.cjs revoke-b
    if ($LASTEXITCODE){throw 'Revoke B failed'}
    $id=Invoke-RaceSql $insert
}
if($id -notmatch '^[a-f0-9-]{36}$'){throw 'Missing synthetic job'}
Start-Sleep -Seconds 4
$state=Invoke-RaceSql ('SELECT "State" FROM "Runs" WHERE "Id"='''+"$id'")
if($state -ne 'Cancelled'){throw "Stale job returned $state"}
Write-Output 'PASS stale manual job cancelled by worker'
docker @compose exec -T web node /fixture/p6-check.cjs prepare
if ($LASTEXITCODE){throw 'Report snapshot failed'}
docker @compose exec -d db psql -U postgres -d invoice -c 'BEGIN; LOCK TABLE "Documents" IN ACCESS EXCLUSIVE MODE; SELECT pg_sleep(11); COMMIT;'
if ($LASTEXITCODE){throw 'Could not hold the synthetic report'}
docker @compose exec -T web node /fixture/p6-check.cjs race
if ($LASTEXITCODE){throw 'Concurrent test failed'}
