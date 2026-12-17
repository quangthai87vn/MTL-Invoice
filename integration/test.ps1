# One isolated project per run. No real mailbox or Web password is required.
$ErrorActionPreference='Stop'
Set-Location -LiteralPath (Split-Path -Parent $PSScriptRoot)
$project='mtl-invoice-fixture-'+[Guid]::NewGuid().ToString('N')
$compose=@('compose','-p',$project,'-f','compose.yaml','-f','integration/compose.test.yaml')
function Invoke-FixtureCompose {
    & docker @compose @args
    if ($LASTEXITCODE -ne 0) {throw 'Docker integration test failed'}
}
$prior=@($env:MTL_TAG,$env:MTL_PORT,$env:MTL_SECURE_COOKIE)
try {
    $env:MTL_TAG='check'
    $env:MTL_PORT='5199'
    $env:MTL_SECURE_COOKIE='false'
    [IO.Directory]::CreateDirectory((Join-Path $PWD '.work')) | Out-Null
    [IO.File]::WriteAllText((Join-Path $PWD '.work/imap-test-secret'),'fixture-web-only-Docker-test-321')
    Invoke-FixtureCompose up -d --build --wait
    Invoke-FixtureCompose exec -T web node /fixture/check.cjs
    Invoke-FixtureCompose exec -T web node /fixture/browser.cjs
    Invoke-FixtureCompose exec -T web node /fixture/check.cjs --restart --pause
    Invoke-FixtureCompose up -d --no-deps --force-recreate --wait web
    Invoke-FixtureCompose exec -T web node /fixture/check.cjs --restart --paused
} finally {
    # Only the unique fixture project's ephemeral volumes are removed.
    docker @compose down --volumes
    $env:MTL_TAG,$env:MTL_PORT,$env:MTL_SECURE_COOKIE=$prior
}
