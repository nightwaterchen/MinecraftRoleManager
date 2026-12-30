# Build a test-only mod with an additional GameTest. Never write the extra class into the user's mods directory.
param(
    [Parameter(Mandatory=$true)][string]$Fixture,
    [Parameter(Mandatory=$true)][string]$Work,
    [string]$FoundationFixture,
    [string]$GradleHome = (Join-Path $HOME '.gradle'),
    [string]$Jdk = $env:JAVA_HOME
)
$ErrorActionPreference = 'Stop'
$Work = [IO.Path]::GetFullPath($Work)
if (Test-Path -LiteralPath $Work) { throw '请指定新的测试目录。' }
if (!$Jdk) { throw '请用 -Jdk 指定 Java 17 目录。' }
$src = Join-Path $PSScriptRoot '..\forge-mod'
$env:MC_IMPORT_FIXTURE = (Resolve-Path -LiteralPath $Fixture).Path
$env:JAVA_HOME = $Jdk.TrimEnd('\')
$env:GRADLE_USER_HOME = $GradleHome
$env:TEMP = Join-Path $Work 'tmp'
$env:TMP = $env:TEMP
$env:JAVA_TOOL_OPTIONS = "-Djava.io.tmpdir=$env:TEMP -XX:ActiveProcessorCount=3 -Xmx1500m"
$null = New-Item -ItemType Directory -Path $env:TEMP -Force
foreach ($entry in 'build.gradle','gradle.properties','settings.gradle','gradle','gradlew.bat','src') {
    Copy-Item -LiteralPath (Join-Path $src $entry) -Destination $Work -Recurse
}
Copy-Item -LiteralPath "$PSScriptRoot\..\tests\forge-bridge\ImportedRoleTest.java" -Destination "$Work\src\main\java\com\housebridge\gametest\"
if ($FoundationFixture) {
    $env:MC_FOUNDATION_FIXTURE = (Resolve-Path -LiteralPath $FoundationFixture).Path
    Copy-Item -LiteralPath "$PSScriptRoot\..\tests\forge-bridge\ImportedRoomTest.java" -Destination "$Work\src\main\java\com\housebridge\gametest\"
}
Push-Location -LiteralPath $Work
try {
    $out = "$Work\test-out".Replace('\','/')
    & .\gradlew.bat --offline --no-daemon --max-workers=2 '-Dorg.gradle.jvmargs=-Xmx1700m' "-PhousebridgeOut=$out" runGameTestServer
    if ($LASTEXITCODE) { throw "Forge 验证失败，退出码 $LASTEXITCODE" }
} finally { Pop-Location }
