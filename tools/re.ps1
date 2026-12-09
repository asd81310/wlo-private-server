<#
 re.ps1 - one-command reverse-engineering queries against the analysed aLogin.exe Ghidra project.
 Starts ONE headless JVM per invocation (~7s) and runs one or many queries.

 Usage:
   tools\re.ps1 ac 62                 # client RECV+SEND handler of AC 62 (decompile + callees depth 1 + case labels) and the docs/02 row
   tools\re.ps1 ac 62 -Depth 2        # follow callees deeper
   tools\re.ps1 aclist                # whole AC table (S->C and C->S handler addresses)
   tools\re.ps1 decompile 0x006c4100 [0x... ] [-Depth 1]
   tools\re.ps1 disasm 0x006c4100 40
   tools\re.ps1 pseudo 0x006c3987 40
   tools\re.ps1 xref 0x006c4100
   tools\re.ps1 bytes 0x006d4630 128
   tools\re.ps1 jt 0x006d1b3d 32
   tools\re.ps1 func 0x006c4150
   tools\re.ps1 -Batch "ac 62","ac 25","decompile 0x006c4100"   # several queries, single JVM start
 Output is printed and saved to ghidra_out\re\last.txt (and ghidra_out\re\<query>.txt for single queries).
 The project is opened -readOnly: nothing is ever saved into the Ghidra project.
#>
param(
    [Parameter(Position = 0)] [string]$Command,
    [Parameter(Position = 1, ValueFromRemainingArguments = $true)] [string[]]$Rest,
    [string[]]$Batch,
    [int]$Depth = -1,
    [switch]$Quiet,
    [string]$Ghidra = 'D:\Tools\ghidra_12.2_PUBLIC'
)

$ErrorActionPreference = 'Stop'
$root    = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'ghidra_out\project'
$outDir  = Join-Path $root 'ghidra_out\re'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

$lines = @()
if ($Batch) { $lines = @($Batch) }
elseif ($Command) {
    $q = (@($Command) + @($Rest)) -join ' '
    if ($Depth -ge 0) {
        if ($Command -eq 'ac') { $q = "$q $Depth" } elseif ($Command -eq 'decompile') { $q = "$q depth=$Depth" }
    }
    $lines = @($q)
}
else { Get-Help $MyInvocation.MyCommand.Path | Out-Null; Write-Host (Get-Content $MyInvocation.MyCommand.Path -TotalCount 22 -Encoding UTF8 -ErrorAction SilentlyContinue | Out-String); exit 1 }

# commands file: UTF-8 without BOM (Ghidra/Java readers choke on BOMs)
$cmdFile = Join-Path $outDir '_cmd.txt'
[System.IO.File]::WriteAllText($cmdFile, (($lines -join "`n") + "`n"), (New-Object System.Text.UTF8Encoding($false)))
$outFile = Join-Path $outDir 'last.txt'
if (Test-Path $outFile) { Remove-Item $outFile -Force }

$headless = Join-Path $Ghidra 'support\analyzeHeadless.bat'
if (-not (Test-Path $headless)) { throw "analyzeHeadless.bat not found: $headless" }

$log = Join-Path $outDir '_headless.log'
& $headless $project wlo -process 'aLogin.exe' -noanalysis -readOnly `
    -scriptPath (Join-Path $PSScriptRoot 'ghidra_scripts') `
    -postScript InspectWlo.java $cmdFile $outFile *> $log
if (-not (Test-Path $outFile)) {
    Write-Host '[re] no output produced; tail of headless log:'
    Get-Content $log -Tail 25
    exit 1
}

# context from the living docs: the docs/02 row for "ac N"
foreach ($l in $lines) {
    if ($l -match '^\s*ac\s+(\d+)') {
        $n = $Matches[1]
        $row = Select-String -Path (Join-Path $root 'docs\02_opcode-index.md') -Pattern ('^\|\s*\*\*' + $n + '\*\*\s*\|') -Encoding UTF8 | Select-Object -First 1
        if ($row) { Write-Host "[docs/02] $($row.Line)"; Write-Host '' }
        else { Write-Host "[docs/02] AC $n is not documented yet - add it after verifying (see docs/05 Protocol-First SOP)."; Write-Host '' }
    }
}

if (@($lines).Count -eq 1) {
    $slug = (($lines[0] -replace '[^A-Za-z0-9]+', '_').Trim('_'))
    if ($slug.Length -gt 60) { $slug = $slug.Substring(0, 60) }
    Copy-Item $outFile (Join-Path $outDir "$slug.txt") -Force
}
if (-not $Quiet) { Get-Content $outFile -Encoding UTF8 }
Write-Host "[re] saved: $outFile"
