using System.Text;
using System.Text.Json;
using PlayerData.Core;

Console.InputEncoding = Encoding.UTF8;
Console.OutputEncoding = new UTF8Encoding(false);
using var service = new BackendService();
var lineOptions = new JsonSerializerOptions(Json.Options) { WriteIndented = false };

if (args.Length == 0 || args is ["--help"])
{
    Console.WriteLine($"PlayerData.Backend {BackendService.ManagerVersion}\n用法：\n  PlayerData.Backend.exe --request 请求.json\n  PlayerData.Backend.exe --stdio\n  PlayerData.Backend.exe --capabilities\n--stdio 使用逐行 JSON 请求/响应，草稿在同一进程中保留；所有世界写入都生成新副本。\n角色与房屋教程见 README.md 和 HOUSE-GUIDE.md。");
    return 0;
}
if (args is ["--capabilities"]) return Handle("{\"command\":\"capabilities\"}", false) ? 0 : 1;
if (args is ["--request", var file])
{
    try { return Handle(File.ReadAllText(file), false) ? 0 : 1; }
    catch (Exception ex) { Console.WriteLine(JsonSerializer.Serialize(new { ok = false, error = new { code = "request_file_error", message = ex.Message } }, Json.Options)); return 1; }
}
if (args is ["--stdio"])
{
    while (Console.ReadLine() is { } line) if (!string.IsNullOrWhiteSpace(line)) Handle(line, true);
    return 0;
}
Console.Error.WriteLine("参数错误。使用 --help 查看用法。");
return 2;

bool Handle(string text, bool singleLine)
{
    JsonElement? id = null;
    try
    {
        using var doc = JsonDocument.Parse(text);
        if (doc.RootElement.TryGetProperty("id", out var requestId)) id = requestId.Clone();
        var result = service.Execute(doc.RootElement);
        Console.WriteLine(JsonSerializer.Serialize(new { id, ok = true, result }, singleLine ? lineOptions : Json.Options));
        return true;
    }
    catch (Exception ex)
    {
        var code = ex is BackendException expected ? expected.Code : ex is JsonException ? "invalid_json" : "operation_failed";
        Console.WriteLine(JsonSerializer.Serialize(new { id, ok = false, error = new { code, message = ex.Message } }, singleLine ? lineOptions : Json.Options));
        return false;
    }
}
