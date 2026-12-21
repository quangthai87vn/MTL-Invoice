# PowerShell 7, Windows x64, .NET 10 SDK. Only new directories are created.
param([switch]$SkipChecks)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
function Invoke-CollectorDotnet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed ($LASTEXITCODE)" }
}
function Invoke-CollectorTest([string]$Exe,[string]$Test) {
    $p=Start-Process -FilePath $Exe -ArgumentList $Test -PassThru -WindowStyle Hidden
    if (-not $p.WaitForExit(70000) -or $p.ExitCode -ne 0) { throw "Collector $Test failed. Exit $($p.ExitCode)" }
}
$release=(New-Item -ItemType Directory -Path ("dist/"+(Get-Date -Format 'yyyyMMdd-HHmmss'))).FullName
Write-Output "Building $release"
$publish=Join-Path $release 'MTL-Collector'
$sample=Join-Path $release 'Mau-237'
if(!$SkipChecks){
    Invoke-CollectorDotnet restore Checks --locked-mode
    $testbin=Join-Path $release 'checks'
    Invoke-CollectorDotnet build Checks -c Release -o $testbin --no-restore
    $apiRoot=Join-Path $env:TEMP ("Collector-API-"+[guid]::NewGuid().ToString("N"))
    & "$testbin/Checks.exe" viettel-api $apiRoot | Tee-Object -FilePath "$release/tests-viettel-api.log"
    if($LASTEXITCODE -ne 0){throw 'Viettel API simulation failed'}
    & "$testbin/Checks.exe" sample $sample | Tee-Object -FilePath "$release/tests.log"
    if($LASTEXITCODE -ne 0){throw 'Tests failed'}
    $viet=Join-Path $release 'Mau-Viettel'
    & "$testbin/Checks.exe" c5 $viet | Tee-Object -FilePath "$release/tests-c5.log"
    if($LASTEXITCODE -ne 0){throw 'Tests C5 failed'}
    & "$testbin/Checks.exe" sales "$release/Excel" | Tee-Object -FilePath "$release/tests-sales.log"
    if($LASTEXITCODE -ne 0){throw 'Sales workbook tests failed'}
    [IO.Compression.ZipFile]::CreateFromDirectory($viet,"$release/Mau-Viettel.zip")
    [IO.Compression.ZipFile]::CreateFromDirectory($sample,"$release/Mau-237.zip")
}
Invoke-CollectorDotnet restore Desktop --locked-mode -r win-x64 '-p:SelfContained=true'
$isolated="bin/portable-"+(Split-Path $release -Leaf)+"/"
Invoke-CollectorDotnet publish Desktop "-p:BaseOutputPath=$isolated" -r win-x64 --self-contained true -c Release --no-restore '-p:DebugType=None' '-p:DebugSymbols=false' -o $publish
foreach($file in 'MTL.Invoice.Collector.exe','Microsoft.Playwright.dll','.playwright/node/win32_x64/node.exe','.playwright/package/cli.js','Microsoft.Data.Sqlite.dll','e_sqlite3.dll','coreclr.dll','PresentationFramework.dll'){
    if(!(Test-Path -LiteralPath "$publish/$file" -PathType Leaf)){throw "Missing $file"}
}
foreach($item in 'HUONG-DAN.md','C5.md','DOI-CHIEU.md','XUAT-EXCEL.md','Cai-Chromium.cmd','Kiem-tra-goi.cmd'){Copy-Item -LiteralPath $item -Destination $publish}
$package=Join-Path $release 'MTL.Invoice.Collector-win-x64.zip'
[IO.Compression.ZipFile]::CreateFromDirectory($publish,$package,[IO.Compression.CompressionLevel]::Optimal,$true)
$check=Join-Path $env:TEMP ("Collector-portable-"+[Guid]::NewGuid().ToString('N'))
[IO.Compression.ZipFile]::ExtractToDirectory($package,$check)
$exe=Join-Path $check 'MTL-Collector/MTL.Invoice.Collector.exe'
$env:MTL_COLLECTOR_SMOKE_BROWSER='1'
$env:MTL_COLLECTOR_SMOKE_SAMPLE=$viet
$before=Get-Date
Invoke-CollectorTest $exe '--smoke'
if(!$SkipChecks){
    $screens=Join-Path $release 'Kiem-thu-WPF'
    $smoke=Get-ChildItem -LiteralPath $env:TEMP -Directory -Filter 'collector-smoke-*' | Where-Object { $_.CreationTime -ge $before -and (Test-Path -LiteralPath (Join-Path $_.FullName 'layout.txt')) } | Sort-Object CreationTime -Descending | Select-Object -First 1
    if(!$smoke){throw 'Missing smoke result'}
    New-Item -ItemType Directory -Path $screens | Out-Null
    foreach($name in 'doi-chieu.png','viettel.png','chi-tiet.png','xuat-excel.png','viettel-api.png','normal-AuditTab.png','normal-WebTab.png','small-AuditTab.png','small-WebTab.png','layout.txt'){
        Copy-Item -LiteralPath (Join-Path $smoke.FullName $name) -Destination $screens
    }
    Write-Output "PASS WPF board modes, layout matrix, paging, filters, details"
}
Write-Output "PASS extracted: $exe (WPF + SQLite + offline Playwright)"
if(!$SkipChecks){
    Invoke-CollectorTest $exe ('--verify "'+$sample+'"')
    Write-Output 'PASS portable verifies 237 XML'
    Invoke-CollectorTest $exe ('--verify "'+$viet+'/KQ-07"')
    Invoke-CollectorTest $exe ('--verify "'+$viet+'/KQ-10"')
    Write-Output 'PASS portable verifies both Viettel samples'
}
Get-ChildItem -LiteralPath $release -Filter '*.zip' | ForEach-Object {
    $sha=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText($_.FullName+'.sha256',$sha+'  '+$_.Name+[char]10)
    Write-Output "$($_.Name) $($_.Length) $sha"
}
