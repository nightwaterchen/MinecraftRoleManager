#Requires -Version 7.4
# Requires the pinned LevelDB release DLL, .NET 10 SDK and Inno Setup with ChineseSimplified.isl.
param(
    [string]$OutputRoot = (Join-Path $PSScriptRoot 'dist'),
    [string]$BuildRoot = (Join-Path $PSScriptRoot 'native\build'),
    [string]$Inno = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source,
    [string]$ForgeJar,
    [string]$NativeDll
)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$csproj = [xml](Get-Content -LiteralPath src/PlayerData.Desktop/PlayerData.Desktop.csproj -Raw)
$props = [xml](Get-Content -LiteralPath Directory.Build.props -Raw)
$version = $props.Project.PropertyGroup.InformationalVersion
$fileVersion = $props.Project.PropertyGroup.Version
$OutputRoot = [IO.Path]::GetFullPath($OutputRoot)
$work = [IO.Path]::GetFullPath($BuildRoot)
if (!$Inno) { throw '请用 -Inno 指定 Inno Setup 的 ISCC.exe。' }
$base = "MC-Manager-$version-win-x64"
$release = Join-Path $OutputRoot $base
$zip = "$release.zip"
$setup = "$release-Setup.exe"
foreach ($path in @($release, $zip, $setup, "$release.sha256")) {
    if (Test-Path -LiteralPath $path) { throw "发行文件已存在，请使用新的输出目录：$path" }
}
if (!$NativeDll) {
    $NativeDll = Join-Path $work 'native\Release\leveldb.dll'
    if (!(Test-Path -LiteralPath $NativeDll)) { $NativeDll = Join-Path $PSScriptRoot 'native\build\Release\leveldb.dll' }
}
$NativeDll = (Resolve-Path -LiteralPath $NativeDll).Path
$Inno = (Resolve-Path -LiteralPath $Inno).Path
if ($ForgeJar) { $ForgeJar = (Resolve-Path -LiteralPath $ForgeJar).Path }
$env:TEMP = Join-Path $work 'tmp'
$env:TMP = $env:TEMP
$env:DOTNET_CLI_HOME = Join-Path $work 'dotnet'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
$env:NUGET_PACKAGES = Join-Path $work 'nuget'
$env:NUGET_HTTP_CACHE_PATH = Join-Path $work 'http'
$env:NUGET_SCRATCH = Join-Path $work 'scratch'
$null = New-Item -ItemType Directory -Force $env:TEMP
$settings = @('-c','Release','-r','win-x64','--self-contained','true','--artifacts-path',"$work\publish-build",
    '-p:PublishSingleFile=true','-p:IncludeNativeLibrariesForSelfExtract=true',"-p:LevelDbPath=$NativeDll",
    '-p:DebugType=None','-p:DebugSymbols=false','--disable-build-servers')
foreach ($project in 'Desktop','Cli') {
    $dir = if ($project -eq 'Desktop') { $release } else { Join-Path $release 'cli' }
    dotnet publish "src/PlayerData.$project/PlayerData.$project.csproj" @settings -o $dir
    if ($LASTEXITCODE) { throw "发布失败：$project" }
}
Copy-Item -LiteralPath 'README.md','HOUSE-GUIDE.md','使用说明.txt','licenses','examples' -Destination $release -Recurse
$webview = $csproj.Project.ItemGroup.PackageReference | Where-Object { $_.Include -eq 'Microsoft.Web.WebView2' } | Select-Object -First 1
foreach ($file in 'LICENSE.txt','NOTICE.txt') {
    Copy-Item -LiteralPath "$env:NUGET_PACKAGES\microsoft.web.webview2\$($webview.Version)\$file" -Destination "$release\licenses\WebView2-$file"
}
if ($ForgeJar) {
    $null = New-Item -ItemType Directory -Path "$release\Forge-1.20.1"
    Copy-Item -LiteralPath $ForgeJar -Destination "$release\Forge-1.20.1"
}
$required = 'PlayerData.Desktop.exe','cli\PlayerData.Backend.exe','使用说明.txt'
$required += 'app.html','app.js','app.css','role.js','role.css','portrait.js','gallery.js','gallery.css',
    'overview.js','scene.js','map-gl.js','map-tiles.js','tile-mesh.js','terrain-surface.js','terrain-data.js','terrain-light.js','terrain-palette.js','terrain.css' |
    ForEach-Object { "frontend\$_" }
foreach ($part in $required) { if (!(Test-Path -LiteralPath "$release\$part")) { throw "缺少 $part" } }
& $Inno "/DSourceDir=$release" "/DManagerVersion=$version" "/DManagerFileVersion=$fileVersion" "/DOutputRoot=$OutputRoot" /Q 'tools\manager.iss'
if ($LASTEXITCODE -or !(Test-Path -LiteralPath $setup)) { throw '安装包生成失败' }
[IO.Compression.ZipFile]::CreateFromDirectory($release, $zip, [IO.Compression.CompressionLevel]::Optimal, $true)
$hashes = foreach ($artifact in $setup, $zip) {
    $hash = Get-FileHash -LiteralPath $artifact
    "$($hash.Hash.ToLowerInvariant())  $([IO.Path]::GetFileName($artifact))"
}
$hashes | Set-Content -LiteralPath "$release.sha256" -Encoding ascii
Write-Output $release,$zip,$setup
