#Requires -Version 7.4
# Exercise an untouched published executable with a test page in an isolated copy.
param(
    [Parameter(Mandatory)] [string]$Release,
    [Parameter(Mandatory)] [string]$Fixture,
    [Parameter(Mandatory)] [string]$Work
)
$ErrorActionPreference = 'Stop'
$Release = (Resolve-Path -LiteralPath $Release).Path
$Fixture = (Resolve-Path -LiteralPath $Fixture).Path
$Work = [IO.Path]::GetFullPath($Work)
if (Test-Path -LiteralPath $Work) { throw '请指定新的测试目录。' }
$test = @{
    java = (Resolve-Path -LiteralPath "$Fixture\java-source").Path
    modern = (Resolve-Path -LiteralPath "$Fixture\items-modern").Path
    target = (Resolve-Path -LiteralPath "$Fixture\items-modern-target").Path
    bedrock = (Resolve-Path -LiteralPath "$Fixture\bedrock-source").Path
    output = $Work
}
$null = New-Item -ItemType Directory -Path "$Work\tmp" -Force
Copy-Item -LiteralPath "$Release\PlayerData.Desktop.exe","$Release\frontend" -Destination $Work -Recurse
Copy-Item -LiteralPath "$PSScriptRoot\..\tests\desktop-smoke.js" -Destination "$Work\frontend"
$script = '<script>window.fixture=' + ($test | ConvertTo-Json -Compress) + '</script><script src="desktop-smoke.js"></script>'
$html = Get-Content -LiteralPath "$Work\frontend\app.html" -Raw
[IO.File]::WriteAllText("$Work\frontend\app.html", $html.Replace('</body>', $script + '</body>'))
$env:TMP = "$Work\tmp"
$env:TEMP = "$Work\tmp"
$env:DOTNET_BUNDLE_EXTRACT_BASE_DIR = "$Work\extract"
$overrides = @{ MC_PLAYER_LIBRARY = "$Work\library"; PLAYERDATA_WEBVIEW_PATH = "$Work\WebView2" }
$app = Start-Process -FilePath "$Work\PlayerData.Desktop.exe" -WorkingDirectory $Work -WindowStyle Hidden -PassThru -Environment $overrides
try {
    $timeout = [datetime]::UtcNow.AddSeconds(65)
    while (!(Test-Path -LiteralPath "$Work\bedrock.mcplayer")) {
        if ($app.HasExited) { throw "桌面程序提前结束，退出码 $($app.ExitCode)" }
        $errors = Get-ChildItem -LiteralPath "$Work\library\预设" -Filter '错误*' -ErrorAction SilentlyContinue
        if ($errors) { throw $errors[0].BaseName }
        if ([datetime]::UtcNow -gt $timeout) { throw '等待 WebView2 导出角色超时' }
        Start-Sleep -Milliseconds 300
    }
    foreach ($edition in 'java','bedrock') {
        $json = @{command='show';package="$Work\$edition.mcplayer"} | ConvertTo-Json -Compress
        $result = $json | & "$Release\cli\PlayerData.Backend.exe" --stdio | ConvertFrom-Json -Depth 256
        if (!$result.ok -or $result.result.manifest.source.edition -ne $edition) { throw "角色回读失败 $edition" }
        $inventory = $result.result.player.containers | Where-Object name -eq Inventory
        $stack = $inventory.items | Where-Object slot -eq 0
        if ($stack.id -ne 'minecraft:diamond' -or ($edition -eq 'java' -and $stack.count -ne 8)) { throw "物品回读失败 $edition" }
        Write-Output "桌面版回读通过 $edition $($stack.id) × $($stack.count)"
    }
    $query = @{command='role-open';world="$Work\modern-copy";player='local'} | ConvertTo-Json -Compress
    $reply = $query | & "$Release\cli\PlayerData.Backend.exe" --stdio | ConvertFrom-Json -Depth 256
    $back = $reply.result.containers | Where-Object name -eq 'back/Stacks'
    if (!$reply.ok -or $back.items[0].contents.maps[0] -ne 3 -or $reply.result.manifest.itemFiles.Count -ne 2) {
        throw '桌面端写入的新版饰品、背包记录或地图回读异常。'
    }
    Write-Output '桌面版回读通过 NeoForge 1.21.1 Curios、精妙背包与地图'
} finally {
    if (!$app.HasExited) {
        $null = $app.CloseMainWindow()
        if (!$app.WaitForExit(4000)) { $app.Kill() }
    }
}
