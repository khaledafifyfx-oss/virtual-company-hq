using System.Diagnostics;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace VirtualCompany;

public class McpServerConfig
{
    public string Name { get; set; } = "";
    public string Command { get; set; } = "";
    public string Args { get; set; } = "";
    public bool Enabled { get; set; } = true;
}

public class McpToolInfo
{
    public string ServerName { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public string InputSchemaJson { get; set; } = "{\"type\":\"object\",\"properties\":{}}";
}

/// <summary>Minimal MCP client over stdio (JSON-RPC 2.0, newline-delimited).</summary>
public class McpClient : IDisposable
{
    readonly McpServerConfig config;
    Process? proc;
    StreamWriter? stdin;
    StreamReader? stdout;
    int nextId = 1;
    readonly SemaphoreSlim gate = new(1, 1);
    readonly List<string> stderrTail = new();
    public List<McpToolInfo> Tools { get; private set; } = new();
    public string ServerName => config.Name;

    public McpClient(McpServerConfig config) => this.config = config;

    public async Task ConnectAsync(int timeoutSeconds = 30)
    {
        var psi = new ProcessStartInfo
        {
            FileName = config.Command.Trim(),
            Arguments = config.Args ?? "",
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardInputEncoding = Encoding.UTF8,
        };
        proc = Process.Start(psi) ?? throw new Exception($"معرفتش أشغّل الأمر: {config.Command}");
        stdin = proc.StandardInput;
        stdout = proc.StandardOutput;
        _ = Task.Run(async () =>
        {
            try
            {
                string? line;
                while ((line = await proc.StandardError.ReadLineAsync()) != null)
                {
                    lock (stderrTail)
                    {
                        stderrTail.Add(line);
                        if (stderrTail.Count > 20) stderrTail.RemoveAt(0);
                    }
                }
            }
            catch { /* process ended */ }
        });

        await RequestAsync("initialize", new JsonObject
        {
            ["protocolVersion"] = "2024-11-05",
            ["capabilities"] = new JsonObject(),
            ["clientInfo"] = new JsonObject
            {
                ["name"] = "VirtualCompanyHQ",
                ["version"] = MainForm.AppVersion
            }
        }, timeoutSeconds);
        await NotifyAsync("notifications/initialized", null);

        var list = await RequestAsync("tools/list", new JsonObject(), timeoutSeconds);
        Tools = new List<McpToolInfo>();
        if (list is JsonObject obj && obj["tools"] is JsonArray arr)
        {
            foreach (var t in arr.OfType<JsonObject>())
            {
                Tools.Add(new McpToolInfo
                {
                    ServerName = config.Name,
                    Name = t["name"]?.GetValue<string>() ?? "",
                    Description = t["description"]?.GetValue<string>() ?? "",
                    InputSchemaJson = t["inputSchema"]?.ToJsonString() ?? "{\"type\":\"object\",\"properties\":{}}"
                });
            }
        }
    }

    async Task NotifyAsync(string method, JsonObject? parameters)
    {
        var msg = new JsonObject { ["jsonrpc"] = "2.0", ["method"] = method };
        if (parameters != null) msg["params"] = parameters;
        await stdin!.WriteLineAsync(msg.ToJsonString());
        await stdin.FlushAsync();
    }

    public async Task<JsonNode?> RequestAsync(string method, JsonObject parameters, int timeoutSeconds = 60)
    {
        await gate.WaitAsync();
        try
        {
            if (proc == null || proc.HasExited || stdin == null || stdout == null)
                throw new Exception($"سيرفر MCP «{config.Name}» مش شغال. {StderrNote()}");
            int id = nextId++;
            var msg = new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["id"] = id,
                ["method"] = method,
                ["params"] = parameters
            };
            await stdin.WriteLineAsync(msg.ToJsonString());
            await stdin.FlushAsync();

            var deadline = DateTime.UtcNow.AddSeconds(timeoutSeconds);
            while (true)
            {
                var remaining = deadline - DateTime.UtcNow;
                if (remaining <= TimeSpan.Zero)
                    throw new Exception($"سيرفر MCP «{config.Name}» ما ردش على {method} خلال {timeoutSeconds} ثانية. {StderrNote()}");
                var readTask = stdout.ReadLineAsync();
                var done = await Task.WhenAny(readTask, Task.Delay(remaining));
                if (done != readTask)
                    throw new Exception($"سيرفر MCP «{config.Name}» ما ردش على {method} خلال {timeoutSeconds} ثانية. {StderrNote()}");
                string? line = await readTask;
                if (line == null)
                    throw new Exception($"سيرفر MCP «{config.Name}» قفل الاتصال. {StderrNote()}");
                if (string.IsNullOrWhiteSpace(line)) continue;
                JsonNode? node;
                try { node = JsonNode.Parse(line); }
                catch { continue; } // ignore non-JSON noise on stdout
                if (node is not JsonObject resp) continue;
                if (resp["id"] == null) continue; // server notification
                if (resp["id"]!.GetValue<int>() != id) continue;
                if (resp["error"] is JsonObject err)
                    throw new Exception($"MCP error من «{config.Name}»: {err["message"]?.GetValue<string>() ?? err.ToJsonString()}");
                return resp["result"]?.DeepClone();
            }
        }
        finally { gate.Release(); }
    }

    string StderrNote()
    {
        lock (stderrTail)
            return stderrTail.Count == 0 ? "" : "آخر رسائل السيرفر: " + string.Join(" | ", stderrTail.TakeLast(3));
    }

    public async Task<string> CallToolAsync(string toolName, JsonObject arguments, int timeoutSeconds = 120)
    {
        var result = await RequestAsync("tools/call", new JsonObject
        {
            ["name"] = toolName,
            ["arguments"] = arguments
        }, timeoutSeconds);
        if (result is JsonObject obj)
        {
            bool isError = obj["isError"]?.GetValue<bool>() ?? false;
            var parts = new List<string>();
            if (obj["content"] is JsonArray content)
            {
                foreach (var item in content.OfType<JsonObject>())
                {
                    string type = item["type"]?.GetValue<string>() ?? "";
                    if (type == "text") parts.Add(item["text"]?.GetValue<string>() ?? "");
                    else parts.Add(item.ToJsonString());
                }
            }
            string text = parts.Count > 0 ? string.Join("\n", parts) : obj.ToJsonString();
            if (isError) throw new Exception(text);
            return text;
        }
        return result?.ToJsonString() ?? "";
    }

    public void Dispose()
    {
        try { stdin?.Close(); } catch { }
        try
        {
            if (proc != null && !proc.HasExited)
            {
                if (!proc.WaitForExit(1500)) proc.Kill(entireProcessTree: true);
            }
        }
        catch { }
        proc?.Dispose();
        gate.Dispose();
    }
}

/// <summary>
/// MCP server mode: `VirtualCompanyHQ.exe --mcp-server`
/// stdio JSON-RPC exposing the company's departments/tasks/approvals/report.
/// Reads and writes the same VirtualCompanyData/data.json as the GUI.
/// </summary>
public static class McpServer
{
    static readonly string DataDir = Path.Combine(AppContext.BaseDirectory, "VirtualCompanyData");
    static string DataFile => Path.Combine(DataDir, "data.json");
    static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    static AppData Load()
    {
        Directory.CreateDirectory(DataDir);
        if (File.Exists(DataFile))
        {
            try { return JsonSerializer.Deserialize<AppData>(File.ReadAllText(DataFile)) ?? MainForm.Seed(); }
            catch { return MainForm.Seed(); }
        }
        var seed = MainForm.Seed();
        Save(seed);
        return seed;
    }

    static void Save(AppData data)
    {
        Directory.CreateDirectory(DataDir);
        File.WriteAllText(DataFile, JsonSerializer.Serialize(data, JsonOpts), Encoding.UTF8);
    }

    public static void Run()
    {
        Console.InputEncoding = Encoding.UTF8;
        Console.OutputEncoding = Encoding.UTF8;
        string? line;
        while ((line = Console.In.ReadLine()) != null)
        {
            if (string.IsNullOrWhiteSpace(line)) continue;
            JsonObject? req;
            try { req = JsonNode.Parse(line) as JsonObject; }
            catch { continue; }
            if (req == null) continue;
            string method = req["method"]?.GetValue<string>() ?? "";
            var id = req["id"]?.DeepClone();
            if (id == null) continue; // notification, no response
            try
            {
                JsonNode? result = method switch
                {
                    "initialize" => new JsonObject
                    {
                        ["protocolVersion"] = req["params"]?["protocolVersion"]?.GetValue<string>() ?? "2024-11-05",
                        ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
                        ["serverInfo"] = new JsonObject
                        {
                            ["name"] = "virtual-company-hq",
                            ["version"] = MainForm.AppVersion
                        }
                    },
                    "ping" => new JsonObject(),
                    "tools/list" => new JsonObject { ["tools"] = ToolDefinitions() },
                    "tools/call" => CallTool(req["params"] as JsonObject),
                    _ => throw new McpMethodNotFound(method)
                };
                Respond(id, result, null);
            }
            catch (McpMethodNotFound ex)
            {
                Respond(id, null, new JsonObject { ["code"] = -32601, ["message"] = ex.Message });
            }
            catch (Exception ex)
            {
                Respond(id, null, new JsonObject { ["code"] = -32603, ["message"] = ex.Message });
            }
        }
    }

    class McpMethodNotFound(string method) : Exception($"Method not found: {method}");

    static void Respond(JsonNode id, JsonNode? result, JsonObject? error)
    {
        var msg = new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id };
        if (error != null) msg["error"] = error;
        else msg["result"] = result ?? new JsonObject();
        Console.Out.WriteLine(msg.ToJsonString());
        Console.Out.Flush();
    }

    static JsonObject Schema(params (string name, string type, string desc, bool required)[] props)
    {
        var properties = new JsonObject();
        var required = new JsonArray();
        foreach (var p in props)
        {
            properties[p.name] = new JsonObject { ["type"] = p.type, ["description"] = p.desc };
            if (p.required) required.Add(p.name);
        }
        var schema = new JsonObject { ["type"] = "object", ["properties"] = properties };
        if (required.Count > 0) schema["required"] = required;
        return schema;
    }

    static JsonArray ToolDefinitions() => new()
    {
        Tool("list_departments", "List the virtual company's departments and their AI agents.", Schema()),
        Tool("list_tasks", "List company tasks, optionally filtered by status.", Schema(("status", "string", "Optional status filter, e.g. جاي / شغال / مستني موافقتك / خلص", false))),
        Tool("add_task", "Add a new task for a department.", Schema(
            ("title", "string", "Task title", true),
            ("department", "string", "Department name", true),
            ("priority", "string", "Priority: عالية / متوسطة / منخفضة", false))),
        Tool("list_approvals", "List approval requests waiting for the owner.", Schema()),
        Tool("request_approval", "Create an approval request for the owner to decide in the app.", Schema(
            ("title", "string", "Approval title", true),
            ("department", "string", "Department name", true),
            ("details", "string", "Details for the owner", false))),
        Tool("morning_report", "Get the company's morning report text.", Schema()),
    };

    static JsonObject Tool(string name, string description, JsonObject schema) => new()
    {
        ["name"] = name,
        ["description"] = description,
        ["inputSchema"] = schema
    };

    static JsonObject TextResult(string text, bool isError = false) => new()
    {
        ["content"] = new JsonArray
        {
            new JsonObject { ["type"] = "text", ["text"] = text }
        },
        ["isError"] = isError
    };

    static string Arg(JsonObject? args, string name) =>
        args?[name]?.GetValue<string>()?.Trim() ?? "";

    static JsonObject CallTool(JsonObject? parameters)
    {
        string name = parameters?["name"]?.GetValue<string>() ?? "";
        var args = parameters?["arguments"] as JsonObject;
        var data = Load();
        try
        {
            switch (name)
            {
                case "list_departments":
                    return TextResult(string.Join("\n", data.Departments.Select(d =>
                        $"- {d.Name} | {d.Agent} | {d.Role} | الحالة: {d.Status} | المؤشر: {d.Kpi}")));
                case "list_tasks":
                {
                    string status = Arg(args, "status");
                    var tasks = string.IsNullOrEmpty(status)
                        ? data.Tasks
                        : data.Tasks.Where(t => t.Status == status).ToList();
                    return TextResult(tasks.Count == 0 ? "مفيش مهام." : string.Join("\n", tasks.Select(t =>
                        $"- [{t.Priority}] {t.Title} | {t.Department} | {t.Status} | {t.Created}")));
                }
                case "add_task":
                {
                    string title = Arg(args, "title"), dept = Arg(args, "department");
                    if (title == "" || dept == "") return TextResult("title وdepartment مطلوبين.", true);
                    string priority = Arg(args, "priority");
                    data.Tasks.Insert(0, new WorkTask
                    {
                        Title = title,
                        Department = dept,
                        Priority = priority == "" ? "متوسطة" : priority
                    });
                    Save(data);
                    return TextResult($"اتضافت مهمة: {title} ({dept})");
                }
                case "list_approvals":
                    return TextResult(data.Approvals.Count == 0 ? "مفيش موافقات." : string.Join("\n", data.Approvals.Select(a =>
                        $"- {a.Title} | {a.Department} | {a.Status} | {a.Details}")));
                case "request_approval":
                {
                    string title = Arg(args, "title"), dept = Arg(args, "department");
                    if (title == "" || dept == "") return TextResult("title وdepartment مطلوبين.", true);
                    data.Approvals.Insert(0, new Approval
                    {
                        Title = title,
                        Department = dept,
                        Details = Arg(args, "details")
                    });
                    Save(data);
                    return TextResult($"اتعمل طلب موافقة: {title} ({dept}) — منتظر قرار صاحب الشركة في التطبيق.");
                }
                case "morning_report":
                    return TextResult(MainForm.BuildReportText(data));
                default:
                    return TextResult($"أداة غير معروفة: {name}", true);
            }
        }
        catch (Exception ex)
        {
            return TextResult(ex.Message, true);
        }
    }
}
