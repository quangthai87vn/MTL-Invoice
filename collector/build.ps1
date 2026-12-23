# PowerShell 7, Windows x64, .NET 10 SDK. Only new directories are created.
param([switch]$SkipChecks,[switch]$Installer,[switch]$SignUpdate)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'
function Invoke-CollectorDotnet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet failed ($LASTEXITCODE)" }
}
function Invoke-CollectorTest([string]$Exe,[string]$Test) {
    $p=Start-Process -FilePath $Exe -ArgumentList $Test -PassThru -WindowStyle Hidden
    if (-not $p.WaitForExit(160000) -or $p.ExitCode -ne 0) { throw "Collector $Test failed. Exit $($p.ExitCode)" }
}
if($SignUpdate -and (!$Installer -or $SkipChecks)){throw 'Signing requires -Installer with all checks.'}
$signingName='MTL.Invoice.Collector.Release.1'
if($Installer){
    $canSign=[Security.Cryptography.CngKey]::Exists($signingName,[Security.Cryptography.CngProvider]::MicrosoftSoftwareKeyStorageProvider)
    if(!$canSign -and $SignUpdate){throw 'The Windows publisher key is missing. Run on the original publishing account.'}
    $iscc=Join-Path ${env:ProgramFiles(x86)} 'Inno Setup 6/ISCC.exe'
    if(!(Test-Path -LiteralPath $iscc)){ $iscc=(Get-Command ISCC.exe -CommandType Application -ErrorAction Stop).Source }
    $version=([xml](Get-Content -Raw -LiteralPath 'Directory.Build.props')).Project.PropertyGroup.Version
    if($version -notmatch '^\d+\.\d+\.\d+$'){ throw 'Expected a three-part Collector version.' }
}
$release=(New-Item -ItemType Directory -Path ("dist/"+(Get-Date -Format 'yyyyMMdd-HHmmss'))).FullName
Write-Output "Building $release"
$publish=Join-Path $release 'MTL-Collector'
$sample=Join-Path $release 'Mau-237'
if(!$SkipChecks){
    Invoke-CollectorDotnet restore Checks --locked-mode
    $testbin=Join-Path $release 'checks'
    Invoke-CollectorDotnet build Checks -c Release -o $testbin --no-restore
    & "$testbin/Checks.exe" updates | Tee-Object -FilePath "$release/tests-updates.log"
    if($LASTEXITCODE -ne 0){throw 'Update checks failed'}
    & "$testbin/Checks.exe" imap | Tee-Object -FilePath "$release/tests-imap.log"
    if($LASTEXITCODE -ne 0){throw 'IMAP simulation failed'}
    & "$testbin/Checks.exe" incoming | Tee-Object -FilePath "$release/tests-incoming.log"
    if($LASTEXITCODE -ne 0){throw 'Incoming simulation failed'}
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
foreach($file in 'MTL.Invoice.Collector.exe','Microsoft.Playwright.dll','UglyToad.PdfPig.dll','MailKit.dll','MimeKit.Core.dll','MimeKit.Cryptography.dll','Microsoft.Identity.Client.dll','Google.Apis.Auth.dll','HtmlAgilityPack.dll','.playwright/node/win32_x64/node.exe','.playwright/package/cli.js','Microsoft.Data.Sqlite.dll','e_sqlite3.dll','coreclr.dll','PresentationFramework.dll'){
    if(!(Test-Path -LiteralPath "$publish/$file" -PathType Leaf)){throw "Missing $file"}
}
foreach($item in 'VAN-HANH.md','HUONG-DAN.md','C5.md','DOI-CHIEU.md','XUAT-EXCEL.md','Cai-Chromium.cmd','Kiem-tra-goi.cmd'){Copy-Item -LiteralPath $item -Destination $publish}
# Build the offline handbook from the same Markdown published on GitHub.
$guide=(ConvertFrom-Markdown -InputObject (Get-Content -Raw -Encoding utf8 -LiteralPath 'VAN-HANH.md')).Html
$sections=[regex]::Matches($guide,'<h2 id="([^"]+)">([^<]+)</h2>')
if(!$sections.Count){throw 'Missing guide headings'}
$links=foreach($section in $sections){'<a href="#{0}">{1}</a>' -f $section.Groups[1].Value,$section.Groups[2].Value}
$template=Get-Content -Raw -Encoding utf8 -LiteralPath 'van-hanh.template.html'
$html=$template.Replace('<!--TOC-->',($links -join [Environment]::NewLine)).Replace('<!--GUIDE-->',$guide)
[IO.File]::WriteAllText((Join-Path $publish 'VAN-HANH.html'),$html)
$package=Join-Path $release 'MTL.Invoice.Collector-win-x64.zip'
[IO.Compression.ZipFile]::CreateFromDirectory($publish,$package,[IO.Compression.CompressionLevel]::Optimal,$true)
$check=Join-Path $env:TEMP ("Collector-portable-"+[Guid]::NewGuid().ToString('N'))
[IO.Compression.ZipFile]::ExtractToDirectory($package,$check)
$exe=Join-Path $check 'MTL-Collector/MTL.Invoice.Collector.exe'
foreach($name in 'VAN-HANH.html','VAN-HANH.md'){
    if(!(Test-Path -LiteralPath (Join-Path $check "MTL-Collector/$name") -PathType Leaf)){throw "Missing $name"}
}
if((Get-ChildItem $check -Recurse -Force -File -Filter node.exe).Count -ne 1 -or
   (Get-ChildItem $check -Recurse -Force -File | Where-Object { $_.Name -in 'INBOX','MTLInvoice.exe','MimeKitLite.dll','companies-v1.json','incoming-v1.json','profiles.json','settings.json','active.txt' -or $_.Extension -in '.xml','.sqlite','.db','.dpapi' })){throw 'Unexpected package content'}
$env:MTL_COLLECTOR_SMOKE_BROWSER='1'
$env:MTL_COLLECTOR_SMOKE_SAMPLE=$viet
if(!$SkipChecks){
    # Only the isolated API simulator's ledger is used by the extracted WPF build.
    $fixture=Join-Path $env:TEMP ("collector-r5-"+[guid]::NewGuid().ToString("N"))
    New-Item -ItemType Directory -Path $fixture | Out-Null
    Copy-Item -LiteralPath (Join-Path $apiRoot 'ledger') -Destination $fixture -Recurse
    $env:MTL_VISUAL_FIXTURE=$fixture
    $env:MTL_VISUAL_DIR=Join-Path $release 'Kiem-thu-API'
}
$before=Get-Date
Invoke-CollectorTest $exe '--smoke'
if(!$SkipChecks){
    foreach($size in '1366','1093','911','1920','1536','1280'){
        $states=@('compact-sales','compact-detail','download')
        if($size -in '1366','1093','911'){$states+=@('annual','thirteen','opaque','confirm')}
        foreach($state in $states){
            if(!(Test-Path -LiteralPath "$release/Kiem-thu-API/wpf-$size/$state.png")){throw "Missing API screen $size $state"}
        }
    }
    Write-Output 'PASS API WPF download, annual, 12/13, explicit confirmation, cancel, one-time password, profile isolation and 100/125/150% layout'
    $screens=Join-Path $release 'Kiem-thu-WPF'
    $smoke=Get-ChildItem -LiteralPath $env:TEMP -Directory -Filter 'collector-smoke-*' | Where-Object { $_.CreationTime -ge $before -and (Test-Path -LiteralPath (Join-Path $_.FullName 'layout.txt')) } | Sort-Object CreationTime -Descending | Select-Object -First 1
    if(!$smoke){throw 'Missing smoke result'}
    New-Item -ItemType Directory -Path $screens | Out-Null
    foreach($name in 'issued-2740.png','issued-1366.png','issued-910.png','doi-chieu.png','viettel.png','chi-tiet.png','xuat-excel.png','viettel-api.png','normal-AuditTab.png','normal-WebTab.png','small-AuditTab.png','small-WebTab.png','directory-1366.png','sites-1366.png','layout.txt'){
        Copy-Item -LiteralPath (Join-Path $smoke.FullName $name) -Destination $screens
    }
    foreach($size in '1366','1920','1093','911','1536','1280'){
        foreach($group in 'incoming','purchase','repair','email','imap','thunderbird'){
            Copy-Item -LiteralPath (Join-Path $smoke.FullName "$group-$size.png") -Destination $screens
        }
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
if($Installer){
    & $iscc /Q "/DPayload=$publish" "/DAppVersion=$version" "/O$release" 'Collector.iss'
    if($LASTEXITCODE -ne 0){throw "Installer compilation failed ($LASTEXITCODE)"}
    $setup=Join-Path $release "MTL.Invoice.Collector-$version-win-x64-Setup.exe"
    # Exercise the actual Setup executable in an isolated directory, without Start shortcuts or uninstall registration.
    $probe=Join-Path $check 'Setup-test'
    $arguments='/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /NOICONS /EXTRACTONLY=1 /DIR="'+$probe+'" /LOG="'+$release+'\setup-test.log"'
    $process=Start-Process -FilePath $setup -ArgumentList $arguments -PassThru -WindowStyle Hidden
    if(!$process.WaitForExit(180000) -or $process.ExitCode -ne 0){throw "Setup extraction failed. Exit $($process.ExitCode)"}
    $originals=@(Get-ChildItem -LiteralPath $publish -File -Force -Recurse)
    if(@(Get-ChildItem -LiteralPath $probe -File -Force -Recurse).Count -ne $originals.Count){throw 'Setup file count mismatch'}
    foreach($file in $originals){
        $relative=[IO.Path]::GetRelativePath($publish,$file.FullName)
        $installed=Join-Path $probe $relative
        if((Get-FileHash -LiteralPath $file.FullName).Hash -ne (Get-FileHash -LiteralPath $installed).Hash){throw "Setup file mismatch: $relative"}
    }
    Write-Output "PASS Setup extracted and verified all $($originals.Count) files against the tested application"
}
Get-ChildItem -LiteralPath $release -File | Where-Object { $_.Extension -in '.zip','.exe' } | ForEach-Object {
    $sha=(Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText($_.FullName+'.sha256',$sha+'  '+$_.Name+[char]10)
    Write-Output "$($_.Name) $($_.Length) $sha"
}
if($Installer -and !$SkipChecks -and $canSign){
    $key=[Security.Cryptography.CngKey]::Open($signingName,[Security.Cryptography.CngProvider]::MicrosoftSoftwareKeyStorageProvider)
    $signer=[Security.Cryptography.ECDsaCng]::new($key)
    try{
        $public=(Get-Content -Raw -LiteralPath 'Core/UpdateKey.txt').Trim()
        if([Convert]::ToBase64String($signer.ExportSubjectPublicKeyInfo()) -cne $public){throw 'Wrong publisher key'}
        $data=[IO.File]::ReadAllBytes("$setup.sha256")
        $sig=$signer.SignData($data,[Security.Cryptography.HashAlgorithmName]::SHA256,[Security.Cryptography.DSASignatureFormat]::IeeeP1363FixedFieldConcatenation)
        [IO.File]::WriteAllBytes("$setup.sig",$sig)
        & "$testbin/Checks.exe" verify-update $setup $version
        if($LASTEXITCODE -ne 0){throw 'Installer signature check failed'}
    }finally{$signer.Dispose();$key.Dispose()}
}elseif($Installer){
    Write-Warning 'Manual installation only. Do not publish as an automatic update without a signature.'
}
