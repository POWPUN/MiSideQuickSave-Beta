param([string]$Directory = "$PSScriptRoot/Evidence/v020")
$ErrorActionPreference = 'Stop'
function Read-Evidence([string]$Name) {
    $lines = Get-Content -LiteralPath (Join-Path $Directory "$Name.txt")
    if ($lines -match 'LAB TIMEOUT|Quick Save disabled|Rollback failed|\[Error +:MiSide Quick Save\]') {
        throw "Fatal runtime condition in $Name"
    }
    return $lines
}
function Assert-Evidence([bool]$Passed, [string]$Description) {
    if (!$Passed) { throw "FAIL $Description" }
    "PASS $Description"
}
$cross = Read-Evidence cross
$before = @($cross -match 'LAB before-F9 ' -replace '^.*LAB before-F9 ', '')
$after = @($cross -match 'LAB after-F9 ' -replace '^.*LAB after-F9 ', '')
Assert-Evidence ($before.Count -gt 0 -and !(Compare-Object $before $after)) "Cross-scene native hashes unchanged ($($before.Count) files)"
Assert-Evidence ([bool]($cross -match 'step=3 scene=Scene 6 .*last=Game Loaded Successfully')) 'Scene 2 to 6 settled verification'
$q = Read-Evidence queue
Assert-Evidence ([bool]($q -match 'Save queued Dialogue') -and [bool]($q -match 'queue result Game Saved Successfully')) 'Deferred save after dialogue'
$save = Read-Evidence repeat7
Assert-Evidence (@($save -match '\] Game Saved Successfully').Count -eq 2) 'Two writes despite overlapping requests'
Assert-Evidence ([bool]($save -match 'step=4 .*pitch=-10')) 'Player pitch was changed'
Assert-Evidence (@($save -match 'step=[567] .*pitch=0 last=Game Loaded Successfully').Count -eq 3) 'Three scene 7 restores'
$restart = Read-Evidence restart7
Assert-Evidence ([bool]($restart -match 'last=Game Loaded Successfully \(backup\)')) 'Restart from menu with damaged main slot'
foreach ($name in 'capture-before','capture-after','capture7-before','capture7-after') {
    $samples = @(Read-Evidence $name | ForEach-Object {
        if ($_ -match 'LAB BENCH (\d+) ms=([\d.]+) bytes=(\d+) nodes=(\d+)' -and [int]$Matches[1] -gt 1) {
            [pscustomobject]@{Ms=[double]$Matches[2]; Bytes=[long]$Matches[3]; Nodes=[int]$Matches[4]}
        }
    })
    if ($samples.Count -ne 20) {throw "Incomplete benchmark $name"}
    $times = @($samples.Ms | Sort-Object)
    $memory = @($samples.Bytes | Sort-Object)
    "$name n=20 nodes=$($samples[0].Nodes) median=$([math]::Round(($times[9]+$times[10])/2,3))ms p95=$($times[18])ms allocated=$($memory[9])B"
}
