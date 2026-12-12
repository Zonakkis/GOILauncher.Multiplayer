<#
.SYNOPSIS
    构建并打包 GOILauncher.Multiplayer 的三个 Release 发行产物。

.DESCRIPTION
    本地与 GitHub Actions 共用同一套打包逻辑，产出到 OutputDir（默认 artifacts\release）：
      1. GOILauncher.Multiplayer-v<Version>-BepInEx5.zip
         内含 BepInEx/plugins/GOILauncher.Multiplayer/*.dll 与 BepInEx/patchers/GOILauncher.Multiplayer.Updater.dll（解压到游戏根目录）。
      2. GOILauncher.Multiplayer.modpack
         Android MGC 1.28.0 Modpack 成品（固定文件名，兼容 MGC 内置更新的同名覆盖与去重规则）。
      3. GOILauncher.Multiplayer-v<Version>-Server.zip
         跨平台框架依赖的 DedicatedServer（含构建好的 React Web UI）。

.EXAMPLE
    .\scripts\package-release.ps1 -RunTests
    以 Release 配置完整构建、运行全部测试并输出三个发布文件。

.EXAMPLE
    .\scripts\package-release.ps1 -Version 0.2.0 -RunTests
    按指定版本号构建、测试并打包（CI 发版用）。
#>
param(
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release",

    [string]$Version,

    [string]$OutputDir,

    [switch]$SkipBuild,
    [switch]$SkipRestore,
    [switch]$RunTests
)

$ErrorActionPreference = "Stop"

$solutionDir = Split-Path -Parent $PSScriptRoot
$buildScript = Join-Path $PSScriptRoot "build.ps1"
if (-not $OutputDir) {
    $OutputDir = Join-Path $solutionDir "artifacts\release"
}
$stagingRoot = Join-Path $solutionDir "artifacts\release-staging"

function Write-Step($msg) { Write-Host "`n>> $msg" -ForegroundColor Cyan }
function Fail($msg) {
    Write-Host "ERROR: $msg" -ForegroundColor Red
    exit 1
}

function New-ZipFromDirectory([string]$SourceDir, [string]$DestinationZip) {
    if (Test-Path -LiteralPath $DestinationZip) {
        Remove-Item -LiteralPath $DestinationZip -Force
    }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [System.IO.Compression.ZipFile]::CreateFromDirectory(
        $SourceDir,
        $DestinationZip,
        [System.IO.Compression.CompressionLevel]::Optimal,
        $false)
}

function Resolve-PackageVersion([string]$ExplicitVersion) {
    if ($ExplicitVersion) {
        return $ExplicitVersion.TrimStart('v')
    }

    $propsPath = Join-Path $solutionDir "Directory.Build.props"
    if (Test-Path -LiteralPath $propsPath) {
        [xml]$xml = Get-Content -LiteralPath $propsPath -Raw
        $node = $xml.SelectSingleNode('//PropertyGroup/Version')
        if ($node -and $node.InnerText.Trim()) {
            return $node.InnerText.Trim()
        }
    }

    Fail "Unable to determine package version. Pass -Version or define <Version> in Directory.Build.props."
}

$resolvedVersion = Resolve-PackageVersion $Version
$bepinexZipName = "GOILauncher.Multiplayer-v$resolvedVersion-BepInEx5.zip"
$androidModpackName = "GOILauncher.Multiplayer.modpack"
$serverZipName = "GOILauncher.Multiplayer-v$resolvedVersion-Server.zip"

# ============================================================
# 1. Build (and optionally test)
# ============================================================
if (-not $SkipBuild) {
    $buildParams = @{
        Configuration = $Configuration
    }
    if ($Version)     { $buildParams.Version     = $resolvedVersion }
    if ($SkipRestore) { $buildParams.SkipRestore = $true }
    if ($RunTests)    { $buildParams.RunTests    = $true }

    & $buildScript @buildParams
    if ($LASTEXITCODE -ne 0) { Fail "Solution build failed." }
}

# ============================================================
# 2. Prepare staging & output directories
# ============================================================
if (Test-Path -LiteralPath $stagingRoot) {
    Remove-Item -LiteralPath $stagingRoot -Recurse -Force
}
if (Test-Path -LiteralPath $OutputDir) {
    Remove-Item -LiteralPath $OutputDir -Recurse -Force
}
New-Item -ItemType Directory -Path $stagingRoot -Force | Out-Null
New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null

# ============================================================
# 3. Package BepInEx5 zip
# ============================================================
Write-Step "Packaging $bepinexZipName"
$desktopOutDir = Join-Path $solutionDir "src\Desktop\bin\$Configuration\netstandard2.0"
if (-not (Test-Path -LiteralPath $desktopOutDir)) {
    Fail "Desktop output directory not found: $desktopOutDir"
}

$bepinexDlls = Get-ChildItem -LiteralPath $desktopOutDir -Filter "*.dll" -File
if ($bepinexDlls.Count -eq 0) {
    Fail "No DLLs found in $desktopOutDir"
}

$bepinexStage = Join-Path $stagingRoot "bepinex"
$bepinexPluginDir = Join-Path $bepinexStage "BepInEx\plugins\GOILauncher.Multiplayer"
$bepinexPatcherDir = Join-Path $bepinexStage "BepInEx\patchers"
New-Item -ItemType Directory -Path $bepinexPluginDir -Force | Out-Null
New-Item -ItemType Directory -Path $bepinexPatcherDir -Force | Out-Null
foreach ($dll in $bepinexDlls) {
    Copy-Item -LiteralPath $dll.FullName -Destination $bepinexPluginDir
}

$updaterDll = Join-Path $solutionDir "src\DesktopUpdater\bin\$Configuration\netstandard2.0\GOILauncher.Multiplayer.Updater.dll"
if (-not (Test-Path -LiteralPath $updaterDll)) {
    Fail "DesktopUpdater DLL not found: $updaterDll"
}
Copy-Item -LiteralPath $updaterDll -Destination $bepinexPatcherDir

$bepinexZip = Join-Path $OutputDir $bepinexZipName
New-ZipFromDirectory $bepinexStage $bepinexZip
Write-Host "  -> $bepinexZip ($($bepinexDlls.Count) plugin DLLs + 1 preloader patcher DLL)" -ForegroundColor DarkGray

# ============================================================
# 4. Package MGC1.28.0 modpack
# ============================================================
Write-Step "Packaging $androidModpackName"
$androidModpackSrc = Join-Path $solutionDir "src\Android\bin\$Configuration\net35\GOILauncher.Multiplayer.modpack"
if (-not (Test-Path -LiteralPath $androidModpackSrc)) {
    Fail "Android modpack not found: $androidModpackSrc"
}

$androidModpackDst = Join-Path $OutputDir $androidModpackName
Copy-Item -LiteralPath $androidModpackSrc -Destination $androidModpackDst -Force
Write-Host "  -> $androidModpackDst" -ForegroundColor DarkGray

# ============================================================
# 5. Package DedicatedServer zip
# ============================================================
Write-Step "Publishing and packaging $serverZipName"
$dotnet = (Get-Command dotnet -ErrorAction Stop).Source
$serverCsproj = Join-Path $solutionDir "src\DedicatedServer\DedicatedServer.csproj"
$serverStage = Join-Path $stagingRoot "server"
New-Item -ItemType Directory -Path $serverStage -Force | Out-Null

$publishArgs = @(
    "publish", $serverCsproj,
    "-c", $Configuration,
    "-f", "net10.0",
    "--no-restore",
    "-p:DebugType=None",
    "-p:DebugSymbols=false",
    "-o", $serverStage
)
if ($Version) {
    $publishArgs += "-p:Version=$resolvedVersion"
}

& $dotnet @publishArgs
if ($LASTEXITCODE -ne 0) { Fail "DedicatedServer publish failed." }

$webIndex = Join-Path $serverStage "wwwroot\index.html"
if (-not (Test-Path -LiteralPath $webIndex)) {
    Fail "DedicatedServer publish is missing wwwroot\index.html; Web UI was not bundled."
}

$serverZip = Join-Path $OutputDir $serverZipName
New-ZipFromDirectory $serverStage $serverZip
Write-Host "  -> $serverZip" -ForegroundColor DarkGray

# Clean staging directory after zips are created
Remove-Item -LiteralPath $stagingRoot -Recurse -Force

Write-Host "`nRelease artifacts ready in ${OutputDir}:" -ForegroundColor Green
Get-ChildItem -LiteralPath $OutputDir -File | ForEach-Object {
    $sizeKB = [Math]::Round($_.Length / 1KB, 1)
    Write-Host ("  - {0} ({1} KB)" -f $_.Name, $sizeKB) -ForegroundColor Green
}
