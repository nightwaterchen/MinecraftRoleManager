using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using PlayerData.Core;

namespace PlayerData.Desktop;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

// Hosts frontend/app.html. The page posts {id, request}; requests go straight to BackendService in-process
// (no network port) and the reply {id, ok, result|error} has the same shape as --stdio.
sealed class MainForm : Form
{
    // The page takes ~2 s to load on a cold start; paint its background meanwhile instead of WebView2's default black.
    readonly WebView2 view = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(35, 38, 47) };
    readonly BackendService service = new();
    readonly SemaphoreSlim gate = new(1, 1);   // snapshots hold world locks, so requests run one at a time like --stdio
    Rectangle? beforeMap;
    bool wide;

    public MainForm()
    {
        Text = $"MC 跨存档角色管理器 {BackendService.ManagerVersion}";
        AutoScaleMode = AutoScaleMode.None;   // FitPage sizes the window in device pixels itself
        FitPage();
        DpiChanged += (_, _) => { if (beforeMap is null) FitPage(); };
        FormBorderStyle = FormBorderStyle.FixedSingle; MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(35, 38, 47);
        Controls.Add(view);
        Load += async (_, _) => await StartAsync();
        FormClosed += (_, _) => service.Dispose();
    }

    // The vault widens the inventory only. Let it lose a few columns on smaller monitors.
    void FitPage()
    {
        var work = Screen.FromControl(this).WorkingArea;
        var scale = DeviceDpi / 96.0;
        var frame = Size - ClientSize;
        var available = (work.Width - frame.Width) / scale;
        var width = wide ? Math.Clamp(available, 1120, 1270) : 874;
        var fit = Math.Min(1.0, Math.Min(available / width, (work.Height - frame.Height) / scale / 748));
        ClientSize = new Size((int)Math.Round(width * fit * scale), (int)Math.Round(748 * fit * scale));
    }

    // Let the map use the monitor's work area, including Windows' normal restore and resize controls.
    void MapWindow(bool open, bool role)
    {
        if (open && beforeMap is null)
        {
            beforeMap = Bounds;
            FormBorderStyle = FormBorderStyle.Sizable;
            MaximizeBox = true;
            WindowState = FormWindowState.Maximized;
        }
        else if (!open && beforeMap is { } saved)
        {
            WindowState = FormWindowState.Normal;
            MaximizeBox = false;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            Bounds = saved;
            beforeMap = null;
        }
        if (!open && role != wide)
        {
            var old = Bounds;
            var area = Screen.FromControl(this).WorkingArea;
            wide = role;
            FitPage();
            Location = new Point(
                Math.Clamp(old.Left + (old.Width - Width) / 2, area.Left, Math.Max(area.Left, area.Right - Width)),
                Math.Clamp(old.Top + (old.Height - Height) / 2, area.Top, Math.Max(area.Top, area.Bottom - Height)));
        }
    }

    async Task StartAsync()
    {
        try
        {
            var data = Environment.GetEnvironmentVariable("PLAYERDATA_WEBVIEW_PATH") ??
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PlayerDataBackend", "WebView2");
            await view.EnsureCoreWebView2Async(await CoreWebView2Environment.CreateAsync(null, data));
        }
        catch (WebView2RuntimeNotFoundException)
        {
            MessageBox.Show(this, "需要 Microsoft Edge WebView2 运行时。Windows 11 自带；如被移除，请从微软官网安装后重试。", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
            Close(); return;
        }
        var core = view.CoreWebView2;
        core.Settings.AreDefaultContextMenusEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = false;   // the page fits itself; Ctrl+wheel would break the pixel layout
        core.Settings.AreDevToolsEnabled = Environment.GetEnvironmentVariable("PLAYERDATA_DEVTOOLS") == "1";
        core.SetVirtualHostNameToFolderMapping("app.local", Path.Combine(AppContext.BaseDirectory, "frontend"), CoreWebView2HostResourceAccessKind.Deny);
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.NavigationStarting += (_, e) => e.Cancel = !e.Uri.StartsWith("https://app.local/", StringComparison.OrdinalIgnoreCase);
        core.WebMessageReceived += OnMessage;
        core.Navigate("https://app.local/app.html");
    }

    async void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!e.Source.StartsWith("https://app.local/", StringComparison.OrdinalIgnoreCase)) return;
        JsonElement? id = null;
        string reply;
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            if (doc.RootElement.TryGetProperty("id", out var requestId)) id = requestId.Clone();
            var request = doc.RootElement.GetProperty("request").Clone();
            var command = request.GetProperty("command").GetString()!;
            var result = command.StartsWith("host-") ? Dialog(command, request) : await RunAsync(request, command);
            reply = JsonSerializer.Serialize(new { id, ok = true, result }, Json.Options);
        }
        catch (Exception ex)
        {
            var code = ex is BackendException expected ? expected.Code : ex is JsonException ? "invalid_json" : "operation_failed";
            reply = JsonSerializer.Serialize(new { id, ok = false, error = new { code, message = ex.Message } }, Json.Options);
        }
        if (!IsDisposed) view.CoreWebView2?.PostWebMessageAsJson(reply);
    }

    readonly SemaphoreSlim imageGate = new(1, 1);
    async Task<object> RunAsync(JsonElement request, string command)
    {
        var queue = command is "item-images" or "block-images" or "role-appearance" or "package-appearance" ? imageGate : gate;
        await queue.WaitAsync();
        try { return await Task.Run(() => service.Execute(request)); }
        finally { queue.Release(); }
    }

    // The backend never overwrites, so the dialog does not offer to; an existing file comes back as output_exists.
    object? Dialog(string command, JsonElement request)
    {
        if (command == "host-map-window")
        {
            MapWindow(request.GetProperty("open").GetBoolean(), request.TryGetProperty("role", out var role) && role.GetBoolean());
            return null;
        }
        if (command == "host-world-folder")
        {
            using var folder = new FolderBrowserDialog { Description = "选择含 level.dat 的存档文件夹", UseDescriptionForTitle = true, ShowNewFolderButton = false };
            return folder.ShowDialog(this) == DialogResult.OK ? new { path = folder.SelectedPath } : null;
        }
        if (command is "host-open-role" or "host-open-house" or "host-open-world")
        {
            using var file = new OpenFileDialog { CheckFileExists = true, RestoreDirectory = true };
            if (command == "host-open-role" && Directory.Exists(service.PackagesFolder)) file.InitialDirectory = service.PackagesFolder;
            (file.Title, file.Filter) = command switch
            {
                "host-open-role" => ("打开角色包", "角色包 (*.mcplayer)|*.mcplayer"),
                "host-open-house" => ("打开房屋包", "房屋包 (*.mchouse)|*.mchouse"),
                _ => ("打开世界压缩包", "世界存档 (*.zip, *.mcworld)|*.zip;*.mcworld")
            };
            return file.ShowDialog(this) == DialogResult.OK ? new { path = file.FileName } : null;
        }
        using var dialog = new SaveFileDialog
        {
            AddExtension = true, OverwritePrompt = false, RestoreDirectory = true,
            FileName = request.TryGetProperty("name", out var name) ? Path.GetFileName(name.GetString()) : null
        };
        switch (command)
        {
            case "host-save-dialog":
                dialog.Title = "导出房屋包"; dialog.Filter = "房屋包 (*.mchouse)|*.mchouse"; dialog.DefaultExt = "mchouse"; break;
            case "host-save-role":
                if (!Directory.Exists(service.PackagesFolder))
                {
                    WorldSnapshot.EnsureNewOutput(service.PackagesFolder);
                    Directory.CreateDirectory(service.PackagesFolder);
                }
                dialog.InitialDirectory = service.PackagesFolder;
                dialog.Title = "导出角色包"; dialog.Filter = "角色包 (*.mcplayer)|*.mcplayer"; dialog.DefaultExt = "mcplayer"; break;
            case "host-copy-dialog":
                bool bedrock = request.GetProperty("edition").GetString() == "bedrock";
                dialog.Title = bedrock ? "另存为新的基岩版世界" : "为新世界文件夹命名（不可重名）";
                dialog.Filter = bedrock ? "基岩版世界 (*.mcworld)|*.mcworld" : "新建世界文件夹（输入文件夹名）|*.*|世界压缩包 (*.zip)|*.zip";
                dialog.DefaultExt = bedrock ? "mcworld" : "";
                var directory = Path.GetDirectoryName(request.GetProperty("target").GetString());
                if (!bedrock && Directory.Exists(directory)) dialog.InitialDirectory = directory;
                break;
            default: throw new BackendException("unknown_dialog", "无法打开此对话框。");
        }
        return dialog.ShowDialog(this) == DialogResult.OK ? new { path = dialog.FileName } : null;
    }
}
