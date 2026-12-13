param(
    [switch]$Deploy
)

$ErrorActionPreference = 'Stop'

$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) {
    throw "csc.exe not found at $csc"
}

$root    = Split-Path -Parent $PSScriptRoot
$srvDir  = Join-Path $root 'server'
$srcRoot = $PSScriptRoot
$outDir  = Join-Path $srcRoot 'build'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null

Write-Host '[1/4] Building RCLibrary.dll ...'
$rcCs = Get-ChildItem (Join-Path $srcRoot 'RCLibrary') -Recurse -Filter '*.cs' | Where-Object { $_.FullName -notmatch '\\(obj|bin)\\' } | ForEach-Object { $_.FullName }
$rcArgs = @(
    '/nologo',
    '/target:library',
    '/unsafe+',
    '/langversion:5',
    '/debug:pdbonly',
    "/out:$outDir\RCLibrary.dll",
    "/r:$srvDir\log4net.dll",
    "/r:$srvDir\MySql.Data.dll",
    "/r:$srvDir\System.Data.SQLite.dll",
    '/r:System.dll',
    '/r:System.Core.dll',
    '/r:System.Data.dll',
    '/r:System.Data.DataSetExtensions.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    '/r:System.Xml.dll'
) + $rcCs
& $csc @rcArgs
if ($LASTEXITCODE -ne 0) { throw "RCLibrary.dll build failed ($LASTEXITCODE)" }

Write-Host '[2/4] Building PhoenixData.dll ...'
$phxCs = Get-ChildItem (Join-Path $srcRoot 'PhoenixData') -Recurse -Filter '*.cs' | Where-Object { $_.FullName -notmatch '\\(obj|bin)\\' } | ForEach-Object { $_.FullName }
$phxArgs = @(
    '/nologo',
    '/target:library',
    '/unsafe+',
    '/langversion:5',
    '/debug:pdbonly',
    "/out:$outDir\PhoenixData.dll",
    '/r:System.dll',
    '/r:System.Core.dll',
    '/r:System.Data.dll',
    '/r:System.Xml.dll'
) + $phxCs
& $csc @phxArgs
if ($LASTEXITCODE -ne 0) { throw "PhoenixData.dll build failed ($LASTEXITCODE)" }

Write-Host '[3/4] Building wlo.pserver.core.dll ...'
$coreCs = Get-ChildItem (Join-Path $srcRoot 'wlo.pserver.core') -Recurse -Filter '*.cs' | ForEach-Object { $_.FullName }
$coreArgs = @(
    '/nologo',
    '/target:library',
    '/unsafe+',
    '/langversion:5',
    '/debug:pdbonly',
    "/out:$outDir\wlo.pserver.core.dll",
    "/r:$outDir\RCLibrary.dll",
    "/r:$outDir\PhoenixData.dll",
    "/r:$srvDir\log4net.dll",
    "/r:$srvDir\MySql.Data.dll",
    "/r:$srvDir\System.Data.SQLite.dll",
    '/r:System.dll',
    '/r:System.Core.dll',
    '/r:System.Data.dll',
    '/r:System.Xml.dll'
) + $coreCs
& $csc @coreArgs
if ($LASTEXITCODE -ne 0) { throw "wlo.pserver.core.dll build failed ($LASTEXITCODE)" }

Write-Host '[4/4] Building Wonderland Private Server.exe ...'
$appDir = Join-Path $srcRoot 'WonderlandPrivateServer'
Add-Type -AssemblyName System.Windows.Forms
$resxPath = Join-Path $appDir 'Wonderland_Private_Server.Properties.Resources.resx'
$resOut   = Join-Path $outDir 'Wonderland_Private_Server.Properties.Resources.resources'
$reader = New-Object System.Resources.ResXResourceReader($resxPath)
$writer = New-Object System.Resources.ResourceWriter($resOut)
foreach ($entry in $reader) { $writer.AddResource($entry.Key, $entry.Value) }
$reader.Close()
$writer.Generate()
$writer.Close()

$appCs = Get-ChildItem $appDir -Recurse -Filter '*.cs' | ForEach-Object { $_.FullName }
$resArgs = @(
    "/res:$resOut,Wonderland_Private_Server.Properties.Resources.resources",
    "/res:$appDir\Wonderland_Private_Server.Resources.1383936576_refresh.png,Wonderland_Private_Server.Resources.1383936576_refresh.png",
    "/res:$appDir\Wonderland_Private_Server.Resources.bullet_green.png,Wonderland_Private_Server.Resources.bullet_green.png",
    "/res:$appDir\Wonderland_Private_Server.Resources.bullet_red.png,Wonderland_Private_Server.Resources.bullet_red.png",
    "/res:$appDir\Wonderland_Private_Server.Resources.checkmark-24-48.png,Wonderland_Private_Server.Resources.checkmark-24-48.png",
    "/res:$appDir\Wonderland_Private_Server.Resources.install_button.png,Wonderland_Private_Server.Resources.install_button.png"
)

$appArgs = @(
    '/nologo',
    '/target:winexe',
    '/platform:anycpu32bitpreferred',
    '/unsafe+',
    '/langversion:5',
    '/debug:pdbonly',
    "/out:$outDir\Wonderland Private Server.exe",
    "/r:$outDir\wlo.pserver.core.dll",
    "/r:$outDir\RCLibrary.dll",
    "/r:$outDir\PhoenixData.dll",
    "/r:$srvDir\log4net.dll",
    "/r:$srvDir\Octokit.dll",
    "/r:$srvDir\GupdtSrv.dll",
    "/r:$srvDir\MySql.Data.dll",
    '/r:System.dll',
    '/r:System.Core.dll',
    '/r:System.Data.dll',
    '/r:System.Drawing.dll',
    '/r:System.Windows.Forms.dll',
    '/r:System.Xml.dll'
) + $resArgs + $appCs
& $csc @appArgs
if ($LASTEXITCODE -ne 0) { throw "Wonderland Private Server.exe build failed ($LASTEXITCODE)" }

Write-Host "Build succeeded! Output in: $outDir"

if ($Deploy) {
    $ts = Get-Date -Format 'yyyyMMdd_HHmmss'
    Copy-Item (Join-Path $srvDir 'RCLibrary.dll') (Join-Path $srvDir "RCLibrary.dll.bak_$ts") -Force
    Copy-Item (Join-Path $srvDir 'PhoenixData.dll') (Join-Path $srvDir "PhoenixData.dll.bak_$ts") -Force
    Copy-Item (Join-Path $srvDir 'wlo.pserver.core.dll') (Join-Path $srvDir "wlo.pserver.core.dll.bak_$ts") -Force
    Copy-Item (Join-Path $srvDir 'Wonderland Private Server.exe') (Join-Path $srvDir "Wonderland Private Server.exe.bak_$ts") -Force
    Copy-Item (Join-Path $outDir 'RCLibrary.dll') (Join-Path $srvDir 'RCLibrary.dll') -Force
    Copy-Item (Join-Path $outDir 'RCLibrary.pdb') (Join-Path $srvDir 'RCLibrary.pdb') -Force
    Copy-Item (Join-Path $outDir 'PhoenixData.dll') (Join-Path $srvDir 'PhoenixData.dll') -Force
    Copy-Item (Join-Path $outDir 'PhoenixData.pdb') (Join-Path $srvDir 'PhoenixData.pdb') -Force
    Copy-Item (Join-Path $outDir 'wlo.pserver.core.dll') (Join-Path $srvDir 'wlo.pserver.core.dll') -Force
    Copy-Item (Join-Path $outDir 'wlo.pserver.core.pdb') (Join-Path $srvDir 'wlo.pserver.core.pdb') -Force
    Copy-Item (Join-Path $outDir 'Wonderland Private Server.exe') (Join-Path $srvDir 'Wonderland Private Server.exe') -Force
    Copy-Item (Join-Path $outDir 'Wonderland Private Server.pdb') (Join-Path $srvDir 'Wonderland Private Server.pdb') -Force
    $gmPanelSrc = Join-Path $srcRoot 'data\gm_panel.html'
    if (Test-Path $gmPanelSrc) {
        $gmDataDst = Join-Path $srvDir 'data'
        New-Item -ItemType Directory -Force -Path $gmDataDst | Out-Null
        Copy-Item $gmPanelSrc (Join-Path $gmDataDst 'gm_panel.html') -Force
        Write-Host "Deployed GM web panel to $gmDataDst\gm_panel.html"
    }
    Write-Host "Deployed to $srvDir (previous binaries backed up with suffix .bak_$ts)"
}
