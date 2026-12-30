# Compare a genuine NeoForge 1.21.1 Curios back slot with its transferred copy.
# Uses the installed instance's own jars. No game launch, player login or server is required.
param(
    [Parameter(Mandatory)][string]$Instance,
    [Parameter(Mandatory)][string]$SourceWorld,
    [Parameter(Mandatory)][string]$Copy,
    [Parameter(Mandatory)][string]$Work,
    [string]$JdkBin
)
$ErrorActionPreference = 'Stop'
$instanceDir = Get-Item -LiteralPath $Instance
$metadata = Get-Content -LiteralPath (Join-Path $Instance ($instanceDir.Name + '.json')) -Raw -Encoding UTF8 | ConvertFrom-Json
$version = $metadata.arguments.game | Where-Object { $_ -is [string] -and $_ -match '^21\.1\.\d+$' } | Select-Object -First 1
if (!$version) { throw '需要 NeoForge 1.21.1 实例。' }
$libraries = Join-Path $instanceDir.Parent.Parent.FullName 'libraries'
$patched = Join-Path $libraries "net\neoforged\neoforge\$version"
$client = Join-Path $libraries 'net\minecraft\client\1.21.1-20240808.144430\client-1.21.1-20240808.144430-srg.jar'
$classes = [IO.Path]::GetFullPath($Work)
$original = (Get-Item -LiteralPath $SourceWorld).FullName
$result = (Get-Item -LiteralPath $Copy).FullName
foreach ($world in @($original,$result)) {
    if ($classes.StartsWith($world.TrimEnd('\') + '\',[StringComparison]::OrdinalIgnoreCase)) { throw '测试目录不能放在存档里。' }
}
if (Test-Path -LiteralPath $classes) { throw '请提供新的测试目录。' }
$mods = foreach ($mod in @('sophisticatedbackpacks','sophisticatedcore')) {
    $found = @(Get-ChildItem -LiteralPath (Join-Path $Instance 'mods') -Filter "*$mod-1.21.1-*.jar")
    if ($found.Count -ne 1) { throw "需要一个 $mod 模组文件。" }
    $found[0].FullName
}
# Resolve the exact Maven versions chosen by this instance, never the first launcher-wide match.
$dependencies = foreach ($lib in $metadata.libraries) {
    $m = $lib.name.Split(':')
    if ($m[3] -like 'natives-*') { continue }
    $path = Join-Path $libraries ($m[0].Replace('.','\') + '\' + $m[1] + '\' + $m[2] + '\' + ($m[1..($m.Length - 1)] -join '-') + '.jar')
    if (Test-Path -LiteralPath $path) { $path }
}
$classpath = (@($classes, "$patched\neoforge-$version-client.jar", "$patched\neoforge-$version-universal.jar", $client) + $mods + $dependencies) -join ';'
$javac = if ($JdkBin) { Join-Path $JdkBin 'javac.exe' } else { 'javac.exe' }
$java = if ($JdkBin) { Join-Path $JdkBin 'java.exe' } else { 'java.exe' }
$null = New-Item -ItemType Directory -Path $classes
Push-Location -LiteralPath $classes
try {
    & $javac -encoding UTF-8 -proc:none -cp $classpath -d $classes (Join-Path $PSScriptRoot '..\tests\CompareBackpack.java')
    if ($LASTEXITCODE) { throw '验证程序编译失败，请使用 JDK 21 或更高版本。' }
    & $java -cp $classpath CompareBackpack $original $result
    if ($LASTEXITCODE) { throw '原世界与目标副本的背包回读失败。' }
}
finally { Pop-Location }
