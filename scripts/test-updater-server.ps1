<#
.SYNOPSIS
    本地启动模拟 GitHub Releases 的 HTTP 服务，用于在未发正式 Release 时端到端实测桌面端自动更新。

.DESCRIPTION
    1. 使用 scripts\build.ps1 以指定版本号（默认 9.9.9）构建 Desktop 与 DesktopUpdater 并打包为模拟 BepInEx5.zip；
    2. 在本机 http://127.0.0.1:<Port>/ 启动 HTTP 服务：
       - /releases.json          返回标准 GitHub Releases API JSON
       - /download/<zip文件名>   提供真实可安装的 BepInEx5.zip 下载
    3. 在游戏的 BepInEx\config\GOILauncher.Multiplayer.cfg 中把 [Update] 下的 CustomFeedUrl 设为
       http://127.0.0.1:<Port>/releases.json 后启动游戏即可完整体验：
       检查更新 -> 更新 -> 退出/重启游戏 -> Preloader Patcher 自动替换 -> 关于页显示 v9.9.9。

.EXAMPLE
    .\scripts\test-updater-server.ps1
    构建 v9.9.9 模拟更新包并在 http://127.0.0.1:18080/ 启动模拟更新服务。

.EXAMPLE
    .\scripts\test-updater-server.ps1 -Version 0.2.0-beta.1 -Prerelease -Port 18081
    测试预发布版本检测与下载流程。
#>
param(
    [string]$Version = "9.9.9",
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Debug",
    [int]$Port = 18080,
    [switch]$Prerelease,
    [switch]$SkipBuild,
    [switch]$SkipRestore
)

$ErrorActionPreference = "Stop"

$solutionDir = Split-Path -Parent $PSScriptRoot
$buildScript = Join-Path $solutionDir "scripts\build.ps1"
$workRoot = Join-Path $solutionDir "artifacts\mock-updater"
$stageDir = Join-Path $workRoot "stage"
$resolvedVersion = $Version.TrimStart('v')
$zipName = "GOILauncher.Multiplayer-v$resolvedVersion-BepInEx5.zip"
$zipPath = Join-Path $workRoot $zipName

if (-not $SkipBuild) {
    Write-Host "`n>> Building mock Desktop & DesktopUpdater v$resolvedVersion ($Configuration)" -ForegroundColor Cyan
    $common = @{ Configuration = $Configuration; Version = $resolvedVersion }
    if ($SkipRestore) { $common.SkipRestore = $true }

    & $buildScript -Project Desktop @common
    if ($LASTEXITCODE -ne 0) { throw "Desktop build failed." }

    & $buildScript -Project DesktopUpdater @common
    if ($LASTEXITCODE -ne 0) { throw "DesktopUpdater build failed." }
}

if (Test-Path -LiteralPath $stageDir) { Remove-Item -LiteralPath $stageDir -Recurse -Force }
New-Item -ItemType Directory -Path (Join-Path $stageDir "BepInEx\plugins\GOILauncher.Multiplayer") -Force | Out-Null
New-Item -ItemType Directory -Path (Join-Path $stageDir "BepInEx\patchers") -Force | Out-Null

$desktopOutDir = Join-Path $solutionDir "src\Desktop\bin\$Configuration\netstandard2.0"
$updaterDll = Join-Path $solutionDir "src\DesktopUpdater\bin\$Configuration\netstandard2.0\GOILauncher.Multiplayer.Updater.dll"

$dlls = Get-ChildItem -LiteralPath $desktopOutDir -Filter "*.dll" -File
if ($dlls.Count -eq 0) { throw "No plugin DLLs found in $desktopOutDir" }
if (-not (Test-Path -LiteralPath $updaterDll)) { throw "Updater DLL not found: $updaterDll" }

foreach ($dll in $dlls) {
    Copy-Item -LiteralPath $dll.FullName -Destination (Join-Path $stageDir "BepInEx\plugins\GOILauncher.Multiplayer")
}
Copy-Item -LiteralPath $updaterDll -Destination (Join-Path $stageDir "BepInEx\patchers")

if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
Add-Type -AssemblyName System.IO.Compression.FileSystem
[System.IO.Compression.ZipFile]::CreateFromDirectory(
    $stageDir,
    $zipPath,
    [System.IO.Compression.CompressionLevel]::Optimal,
    $false)
Remove-Item -LiteralPath $stageDir -Recurse -Force

$zipSize = (Get-Item -LiteralPath $zipPath).Length
$isPrerelease = $Prerelease.IsPresent -or $resolvedVersion.Contains("-")
$baseUrl = "http://127.0.0.1:$Port"
$downloadUrl = "$baseUrl/download/$zipName"
$feedUrl = "$baseUrl/releases.json"

$releasePayload = @(
    @{
        tag_name = "v$resolvedVersion"
        name = "GOILauncher.Multiplayer v$resolvedVersion (Local Mock)"
        draft = $false
        prerelease = $isPrerelease
        html_url = "$baseUrl/releases/v$resolvedVersion"
        published_at = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")
        body = "Local mock release for end-to-end Preloader Patcher updater testing."
        assets = @(
            @{
                name = $zipName
                size = $zipSize
                browser_download_url = $downloadUrl
            }
        )
    }
)
$jsonBytes = [System.Text.Encoding]::UTF8.GetBytes((ConvertTo-Json -InputObject $releasePayload -Depth 6))

$listener = New-Object System.Net.HttpListener
$listener.Prefixes.Add("$baseUrl/")
$listener.Start()

Write-Host "`n============================================================" -ForegroundColor Green
Write-Host "Mock GitHub Releases Server 已启动: $baseUrl" -ForegroundColor Green
Write-Host "  Feed URL : $feedUrl" -ForegroundColor Cyan
Write-Host "  Asset    : $zipName ($([Math]::Round($zipSize / 1KB, 1)) KB)" -ForegroundColor Cyan
Write-Host "============================================================" -ForegroundColor Green
Write-Host "测试步骤：" -ForegroundColor Yellow
Write-Host "  1. 确保游戏目录同时装有当前旧版插件和 BepInEx\patchers\GOILauncher.Multiplayer.Updater.dll"
Write-Host "  2. 在 BepInEx\config\GOILauncher.Multiplayer.cfg 的 [Update] 节写入："
Write-Host "       CustomFeedUrl = $feedUrl" -ForegroundColor White
Write-Host "  3. 启动游戏 -> 按 F2 -> 「关于」页 -> 点击「检查更新」->「更新」->「退出游戏以应用」"
Write-Host "  4. 重新启动游戏，观察版本号已变为 v$resolvedVersion！按 Ctrl+C 停止此服务。"
Write-Host ""

try {
    while ($listener.IsListening) {
        $ctx = $listener.GetContext()
        $reqPath = $ctx.Request.Url.AbsolutePath
        $res = $ctx.Response

        try {
            if ($reqPath -eq "/releases.json") {
                Write-Host "[$(Get-Date -Format 'HH:mm:ss')] GET $reqPath -> 200 (v$resolvedVersion)" -ForegroundColor DarkCyan
                $res.StatusCode = 200
                $res.ContentType = "application/json; charset=utf-8"
                $res.ContentLength64 = $jsonBytes.Length
                $res.OutputStream.Write($jsonBytes, 0, $jsonBytes.Length)
            }
            elseif ($reqPath -eq "/download/$zipName") {
                Write-Host "[$(Get-Date -Format 'HH:mm:ss')] GET $reqPath -> 200 ($zipSize bytes)" -ForegroundColor DarkGreen
                $res.StatusCode = 200
                $res.ContentType = "application/zip"
                $res.ContentLength64 = $zipSize
                $fs = [System.IO.File]::OpenRead($zipPath)
                try { $fs.CopyTo($res.OutputStream) } finally { $fs.Dispose() }
            }
            else {
                Write-Host "[$(Get-Date -Format 'HH:mm:ss')] GET $reqPath -> 404" -ForegroundColor DarkGray
                $res.StatusCode = 404
            }
        }
        finally {
            $res.OutputStream.Close()
        }
    }
}
finally {
    $listener.Stop()
    $listener.Close()
}
