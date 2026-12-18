# Compare snapshots exported by a FUTURE P8 test adapter. Never contacts a server.
# Snapshot format: { "testOnly":true, "purchaseFingerprint":"...", "sales":[{...}] }
param([Parameter(Mandatory)][string]$Folder,[Parameter(Mandatory)][string]$Before,
    [Parameter(Mandatory)][string]$Preview,[Parameter(Mandatory)][string]$AfterFirst,
    [Parameter(Mandatory)][string]$AfterSecond)
$ErrorActionPreference='Stop'
Set-StrictMode -Version Latest
function Read-FixtureJson([string]$Path) {
    Get-Content -LiteralPath $Path -Raw -Encoding UTF8 | ConvertFrom-Json -AsHashtable -DateKind String
}
function Get-SalesEvidence([object[]]$Rows) {
    $keys=@{}
    $totals=@{}
    foreach($row in $Rows) {
        $key=$row.Key
        if(!$key -or $keys.ContainsKey($key) -or $row.Hash -notmatch '^[A-Fa-f0-9]{64}$'){throw 'Invalid key/hash or duplicate sale'}
        $keys[$key]=$row.Hash
        $m=$row.Amounts
        if (!$m.Currency) {throw 'Missing currency'}
        if(!$totals.ContainsKey($m.Currency)){$totals[$m.Currency]=[decimal[]]@(0,0,0,0,0)}
        $a=$totals[$m.Currency]
        $a[0]+=1
        $a[1]+=[decimal]$m.Lines
        $a[2]+=[decimal]$m.Net
        $a[3]+=[decimal]$m.Vat
        $a[4]+=[decimal]$m.Paid
        "$key|$($row.Hash)|$($m.Currency)|$($m.Lines)|$($m.Net)|$($m.Vat)|$($m.Paid)"
    }
    foreach ($currency in ($totals.Keys | Sort-Object)) { "$currency $($totals[$currency] -join ' ')" }
}
$m=Read-FixtureJson (Join-Path $Folder manifest.json)
if ($m.Scope.Tax -ne '0000000001-001' -or $m.Parts.Count -ne 2) {throw 'Use only the synthetic 237 fixture'}
$expected=@($m.Details | Where-Object Package | ForEach-Object { @{Key=$_.Invoice.Key;Hash=$_.Hash;Amounts=$_.Amounts} })
if($expected.Count -ne 237){throw 'Expected 237 sales'}
$evidence=Get-SalesEvidence $expected
$base=Read-FixtureJson $Before
if($base.testOnly -ne $true -or !$base.purchaseFingerprint -or $base.sales.Count -ne 0){throw 'Require a fresh synthetic sales book and a purchase fingerprint'}
foreach($file in @($Preview,$AfterFirst,$AfterSecond)){
    $result=Read-FixtureJson $file
    if($result.testOnly -ne $true -or $result.purchaseFingerprint -ne $base.purchaseFingerprint){throw 'Purchase book or template changed'}
    if($result.sales.Count -ne 237){throw 'Mismatched count after preview/import'}
    if(Compare-Object ($evidence | Sort-Object) (Get-SalesEvidence $result.sales | Sort-Object)){throw 'Sales mismatch'}
}
'PASS supplied snapshots agree with 237 fixture. This comparison does not perform imports.'
