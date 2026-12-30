#Requires -Version 7.4
param(
    [string]$CMake,
    [string]$DependencyRoot,
    [string]$OutputRoot = (Join-Path $PSScriptRoot 'dist'),
    [string]$BuildRoot = (Join-Path $PSScriptRoot 'native\build'),
    [string]$Inno = (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source,
    [string]$ForgeJar
)
$ErrorActionPreference = 'Stop'
Set-Location -LiteralPath $PSScriptRoot
$BuildRoot = [IO.Path]::GetFullPath($BuildRoot)
if (!$Inno) { throw '请用 -Inno 指定 Inno Setup 的 ISCC.exe。' }
$env:TEMP = $env:TMP = Join-Path $BuildRoot 'tmp'
$env:DOTNET_CLI_HOME = Join-Path $BuildRoot 'dotnet'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
$env:NUGET_PACKAGES = Join-Path $BuildRoot 'nuget'
$env:NUGET_HTTP_CACHE_PATH = Join-Path $BuildRoot 'http'
$env:NUGET_SCRATCH = Join-Path $BuildRoot 'scratch'
$env:npm_config_cache = Join-Path $BuildRoot 'npm'
$null = New-Item -ItemType Directory -Force $env:TEMP
function Invoke-ManagerBuildStep([string]$Exe, [string[]]$Arguments) {
    & $Exe @Arguments
    if ($LASTEXITCODE -ne 0) { throw "$Exe failed with exit code $LASTEXITCODE" }
}
if (-not $CMake) {
    $command = Get-Command cmake -ErrorAction SilentlyContinue
    if ($command) { $CMake = $command.Source }
    else {
        $vswhere = Join-Path ${env:ProgramFiles(x86)} 'Microsoft Visual Studio\Installer\vswhere.exe'
        $vs = & $vswhere -latest -products '*' -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath
        $CMake = Join-Path $vs 'Common7\IDE\CommonExtensions\Microsoft\CMake\CMake\bin\cmake.exe'
    }
}
if (-not (Test-Path -LiteralPath $CMake)) { throw 'CMake not found. Supply -CMake with its path.' }
$revision = '1352243bb27d287b27be94f7591218dddb3ef900'
if (-not (Test-Path -LiteralPath 'native/leveldb/.git')) {
    New-Item -ItemType Directory -Path 'native' -Force | Out-Null
    Invoke-ManagerBuildStep git @('clone','https://github.com/Amulet-Team/leveldb.git','native/leveldb')
    Invoke-ManagerBuildStep git @('-C','native/leveldb','checkout','--detach',$revision)
}
$actual = & git -C native/leveldb rev-parse HEAD
if ($actual.Trim() -ne $revision) { throw 'Native source revision differs from the pinned version. No files changed.' }
if (& git -C native/leveldb status --porcelain) { throw 'Native source contains local changes. Review them before building.' }
$native = Join-Path $BuildRoot 'native'
$dll = Join-Path $native 'Release\leveldb.dll'
$configure = @('-S','native/leveldb','-B',$native,'-G','Visual Studio 17 2022','-A','x64','-DBUILD_SHARED_LIBS=ON','-DLEVELDB_BUILD_TESTS=OFF','-DLEVELDB_BUILD_BENCHMARKS=OFF','-DLEVELDB_INSTALL=OFF','-DLEVELDB_SUPPORT_LEGACY_ZLIB_ENUM=ON','-DCMAKE_POLICY_DEFAULT_CMP0091=NEW','-DCMAKE_MSVC_RUNTIME_LIBRARY=MultiThreaded')
if ($DependencyRoot) {
    foreach ($name in 'crc32c','snappy','zlib','zstd') {
        $dir = (Resolve-Path -LiteralPath (Join-Path $DependencyRoot $name)).Path
        $configure += "-DFETCHCONTENT_SOURCE_DIR_$($name.ToUpperInvariant())=$dir"
    }
}
Invoke-ManagerBuildStep $CMake $configure
Invoke-ManagerBuildStep $CMake @('--build',$native,'--config','Release','--target','leveldb','--parallel','4')
if (!(Test-Path -LiteralPath $dll)) { throw '找不到刚编译的 LevelDB 动态库。' }
$run = Join-Path $BuildRoot ('checks-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$addon = Join-Path $run 'addon'
$null = New-Item -ItemType Directory -Path $addon -Force
Copy-Item -LiteralPath 'addon/bedrock/scripts','addon/bedrock/tests','addon/bedrock/tsconfig.json','addon/bedrock/package.json','addon/bedrock/package-lock.json' -Destination $addon -Recurse
Invoke-ManagerBuildStep dotnet @('build','tests/PlayerData.Tests/PlayerData.Tests.csproj','-c','Release','--artifacts-path',"$BuildRoot\tests-build","-p:LevelDbPath=$dll",'--disable-build-servers')
Invoke-ManagerBuildStep "$BuildRoot\tests-build\bin\PlayerData.Tests\release\PlayerData.Tests.exe" @("$run\worlds")
Invoke-ManagerBuildStep node @('tests/terrain-light.cjs')
Invoke-ManagerBuildStep npm.cmd @('ci','--prefix',$addon,'--ignore-scripts','--no-audit','--no-fund')
Invoke-ManagerBuildStep npm.cmd @('run','check','--prefix',$addon)
Invoke-ManagerBuildStep npm.cmd @('run','test','--prefix',$addon)
& "$PSScriptRoot\package.ps1" -BuildRoot $BuildRoot -OutputRoot $OutputRoot -Inno $Inno -ForgeJar $ForgeJar -NativeDll $dll
