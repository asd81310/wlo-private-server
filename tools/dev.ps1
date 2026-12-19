<#
 One-command dev loop:  stop server -> build/deploy -> ensure MariaDB -> compile tests -> run tests -> summary.

 Examples:
   tools\dev.ps1                          # full loop, all suites
   tools\dev.ps1 -SkipBuild               # only compile+run tests (server already deployed)
   tools\dev.ps1 -BuildOnly               # only build+deploy server
   tools\dev.ps1 -Suite 3E,4              # selected suites (3B 3C 3D 3E 3F 4)
   tools\dev.ps1 -SkipBuild -TestFilter Tent      # Phase4 tests whose method name contains 'Tent'
   tools\dev.ps1 -SkipBuild -TestFilter T05,World_7
   tools\dev.ps1 -KeepServer              # do not stop the running server (skips build+deploy, tests only)
   tools\dev.ps1 -SkipAudit               # skip Layer-3 audits (AuditAC23, AuditArch & AuditEve)
#>
param(
    [switch]$BuildOnly,
    [switch]$SkipBuild,
    [switch]$KeepServer,
    [switch]$SkipAudit,
    [string[]]$Suite,
    [string[]]$TestFilter
)

$ErrorActionPreference = 'Stop'
$root     = Split-Path -Parent $PSScriptRoot
$srvDir   = Join-Path $root 'server'
$testsDir = Join-Path $root 'tests'
$outDir   = Join-Path $testsDir 'build'
$csc      = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'

$allSuites = @('3B', '3C', '3D', '3E', '3F', '4')
if (-not $Suite -or $Suite.Count -eq 0) {
    if ($TestFilter) { $Suite = @('4') } else { $Suite = $allSuites }
}
$Suite = @($Suite | ForEach-Object { ($_ -replace '^(?i)phase', '').ToUpper() })

# ---------------- 1. stop server + build/deploy ----------------
if (-not $SkipBuild -and -not $KeepServer) {
    $proc = Get-Process -Name 'Wonderland Private Server' -ErrorAction SilentlyContinue
    if ($proc) {
        Write-Host "[dev] Stopping Wonderland Private Server (PID $($proc.Id -join ',')) ..."
        $proc | Stop-Process -Force
        Start-Sleep -Seconds 2
    }
    Write-Host '[dev] Building + deploying server ...'
    & powershell -ExecutionPolicy Bypass -File (Join-Path $root 'server_src\build.ps1') -Deploy
    if ($LASTEXITCODE -ne 0) { throw "server build failed ($LASTEXITCODE)" }
}
if ($BuildOnly) { Write-Host '[dev] BuildOnly done.'; exit 0 }

# ---------------- 2. ensure MariaDB ----------------
function Test-Port($port) {
    try { $c = New-Object System.Net.Sockets.TcpClient; $c.Connect('127.0.0.1', $port); $c.Close(); return $true } catch { return $false }
}
if (-not (Test-Port 3306)) {
    Write-Host '[dev] MariaDB not listening on 3306, starting mysqld ...'
    $my = Join-Path $root 'mysql'
    Start-Process -FilePath (Join-Path $my 'bin\mysqld.exe') -WindowStyle Hidden -ArgumentList @(
        "--defaults-file=$my\my.ini", "--basedir=$my", "--datadir=$my\data")
    $ok = $false
    for ($i = 0; $i -lt 40; $i++) { Start-Sleep -Milliseconds 750; if (Test-Port 3306) { $ok = $true; break } }
    if (-not $ok) { throw 'MariaDB failed to open port 3306 within 30s' }
}
Write-Host '[dev] MariaDB OK (127.0.0.1:3306)'

# ---------------- 3. compile + run tests ----------------
New-Item -ItemType Directory -Force -Path (Join-Path $outDir 'logs') | Out-Null
$refs = @(
    'RCLibrary.dll', 'PhoenixData.dll', 'wlo.pserver.core.dll', 'Wonderland Private Server.exe',
    'log4net.dll', 'MySql.Data.dll', 'System.Data.SQLite.dll'
) | ForEach-Object { "/r:$(Join-Path $srvDir $_)" }
$refs += @('/r:System.dll', '/r:System.Core.dll', '/r:System.Data.dll', '/r:System.Xml.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll')

$results = @()
foreach ($s in $Suite) {
    $name = "Phase$s"
    $dir  = Join-Path $testsDir $name
    if (-not (Test-Path $dir)) { Write-Host "[dev] unknown suite '$s'"; $results += [pscustomobject]@{ Suite = $name; Result = 'MISSING'; Seconds = 0 }; continue }
    $exe = Join-Path $outDir "Test$name.exe"
    $cs  = @(Get-ChildItem $dir -Filter '*.cs' -Recurse | ForEach-Object { $_.FullName })
    if ($s -eq '4') { $cs += (Join-Path $testsDir 'common\TestEnv.cs') }

    Write-Host "[dev] Compiling $name ..."
    $cscArgs = @('/nologo', '/target:exe', '/platform:x86', '/unsafe+', '/langversion:5', '/debug:pdbonly', "/out:$exe") + $refs + $cs
    & $csc @cscArgs
    if ($LASTEXITCODE -ne 0) { $results += [pscustomobject]@{ Suite = $name; Result = 'BUILD-FAIL'; Seconds = 0 }; continue }
    Copy-Item (Join-Path $testsDir 'TestApp.exe.config') "$exe.config" -Force   # MySql.Data -> 8.0.33.0 redirect

    Write-Host "[dev] Running $name ..."
    $log = Join-Path $outDir "logs\$name.log"
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $runArgs = @()
    if ($s -eq '4' -and $TestFilter) { $runArgs = $TestFilter }
    & $exe @runArgs 2>&1 | Tee-Object -FilePath $log | ForEach-Object { $_ }
    $code = $LASTEXITCODE
    $sw.Stop()
    $results += [pscustomobject]@{ Suite = $name; Result = $(if ($code -eq 0) { 'PASS' } else { "FAIL(exit=$code)" }); Seconds = [math]::Round($sw.Elapsed.TotalSeconds, 1) }
}

# ---------------- 4. Layer-3 item / AC23 protocol coverage audit ----------------
if (-not $SkipAudit) {
    $auditScript = Join-Path $root 'tools\audit_item_protocol.py'
    $pyCmd = Get-Command python -ErrorAction SilentlyContinue
    if ((Test-Path $auditScript) -and $pyCmd) {
        Write-Host '[dev] Running AuditAC23 (mall.csv & AC23 client SEND coverage) ...'
        $auditLog = Join-Path $outDir 'logs\AuditAC23.log'
        $sw = [Diagnostics.Stopwatch]::StartNew()
        & $pyCmd.Source $auditScript --mall-only --fail-on-mall-gap 2>&1 | Tee-Object -FilePath $auditLog | ForEach-Object { $_ }
        $acode = $LASTEXITCODE
        $sw.Stop()
        $results += [pscustomobject]@{ Suite = 'AuditAC23'; Result = $(if ($acode -eq 0) { 'PASS' } else { "FAIL(exit=$acode)" }); Seconds = [math]::Round($sw.Elapsed.TotalSeconds, 1) }
    } elseif (-not $pyCmd) {
        Write-Host '[dev] Warning: python not found on PATH; skipping AuditAC23.'
    }

    $archScript   = Join-Path $root 'tools\audit_arch.py'
    $archBaseline = Join-Path $root 'tools\audit_arch.baseline.json'
    if ((Test-Path $archScript) -and $pyCmd) {
        Write-Host '[dev] Running AuditArch (cross-module static architecture audit) ...'
        $archLog = Join-Path $outDir 'logs\AuditArch.log'
        $sw = [Diagnostics.Stopwatch]::StartNew()
        & $pyCmd.Source $archScript --baseline $archBaseline 2>&1 | Tee-Object -FilePath $archLog | ForEach-Object { $_ }
        $archCode = $LASTEXITCODE
        $sw.Stop()
        $results += [pscustomobject]@{ Suite = 'AuditArch'; Result = $(if ($archCode -eq 0) { 'PASS' } else { "FAIL(exit=$archCode)" }); Seconds = [math]::Round($sw.Elapsed.TotalSeconds, 1) }
    } elseif (-not $pyCmd) {
        Write-Host '[dev] Warning: python not found on PATH; skipping AuditArch.'
    }

    $eveScript   = Join-Path $root 'tools\audit_eve_coverage.py'
    $eveBaseline = Join-Path $root 'tools\audit_eve_coverage.baseline.json'
    $eveData     = Join-Path $root 'server\Data\eve.Emg'
    if ((Test-Path $eveScript) -and $pyCmd) {
        if (Test-Path $eveData) {
            Write-Host '[dev] Running AuditEve (eve.Emg static coverage & reachability audit) ...'
            $eveLog = Join-Path $outDir 'logs\AuditEve.log'
            $sw = [Diagnostics.Stopwatch]::StartNew()
            & $pyCmd.Source $eveScript --baseline $eveBaseline --summary-only 2>&1 | Tee-Object -FilePath $eveLog | ForEach-Object { $_ }
            $eveCode = $LASTEXITCODE
            $sw.Stop()
            $results += [pscustomobject]@{ Suite = 'AuditEve'; Result = $(if ($eveCode -eq 0) { 'PASS' } else { "FAIL(exit=$eveCode)" }); Seconds = [math]::Round($sw.Elapsed.TotalSeconds, 1) }
        } else {
            Write-Host '[dev] Info: server\Data\eve.Emg not found; skipping AuditEve.'
        }
    } elseif (-not $pyCmd) {
        Write-Host '[dev] Warning: python not found on PATH; skipping AuditEve.'
    }
}

Write-Host ''
Write-Host '================ SUMMARY ================'
$results | Format-Table -AutoSize | Out-String | Write-Host
$bad = @($results | Where-Object { $_.Result -ne 'PASS' })
if ($bad.Count -gt 0) { Write-Host "[dev] $($bad.Count) suite(s) not passing. Logs: $outDir\logs"; exit 1 }
Write-Host '[dev] ALL PASS'
exit 0
