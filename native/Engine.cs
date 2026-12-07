using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace VirtualCompany;

public class ActivityEntry
{
    public string Time { get; set; } = DateTime.Now.ToString("HH:mm");
    public string Date { get; set; } = DateTime.Now.ToString("yyyy-MM-dd");
    public string Department { get; set; } = "";
    public string Text { get; set; } = "";
}

public class Routine
{
    public string Title { get; set; } = "";
    public string Department { get; set; } = "";
    public string Instructions { get; set; } = "";
    public string Time { get; set; } = "09:00";
    public bool Enabled { get; set; } = true;
    public string LastRunDate { get; set; } = "";
}

public class AgentTool
{
    public string Name = "";
    public string Description = "";
    public string SchemaJson = "{\"type\":\"object\",\"properties\":{}}";
    public Func<JsonObject, Task<string>> Run = _ => Task.FromResult("");
}

public partial class MainForm
{
    System.Windows.Forms.Timer? routineTimer;
    bool routineBusy;

    void NormalizeData()
    {
        data.Departments ??= new(); data.Tasks ??= new(); data.Approvals ??= new();
        data.McpServers ??= new(); data.ActivityLog ??= new(); data.Routines ??= new();
        data.ProviderKeysProtected ??= new();
        string[] colors = { "#1F7A5C", "#E8A33D", "#3B82C4", "#8B5CF6", "#E5638C", "#C9A227", "#2AA198", "#7A8B99" };
        for (int i = 0; i < data.Departments.Count; i++)
        {
            var d = data.Departments[i];
            d.Memory ??= new();
            if (string.IsNullOrWhiteSpace(d.ColorHex)) d.ColorHex = colors[i % colors.Length];
        }
        foreach (var t in data.Tasks)
        {
            t.Status = t.Status switch
            {
                "مفتوحة" => "جاي",
                "منتهية" => "خلص",
                "" => "جاي",
                _ => t.Status
            };
            if (string.IsNullOrWhiteSpace(t.Id)) t.Id = Guid.NewGuid().ToString("N")[..8];
        }
        // migrate single legacy key into per-provider store
        if (!string.IsNullOrWhiteSpace(data.AiKeyProtected) && data.ProviderKeysProtected.Count == 0)
            data.ProviderKeysProtected[data.AiProvider] = data.AiKeyProtected;
    }

    public void LogActivity(string department, string text)
    {
        data.ActivityLog.Insert(0, new ActivityEntry { Department = department, Text = text });
        if (data.ActivityLog.Count > 300) data.ActivityLog.RemoveRange(300, data.ActivityLog.Count - 300);
        SaveData();
        RefreshHeaderKpis();
        RefreshActivityPanel();
    }

    string DeptWorkspace(Department d)
    {
        string safe = string.Join("_", d.Name.Split(Path.GetInvalidFileNameChars()));
        string dir = Path.Combine(dataDir, "workspaces", safe);
        Directory.CreateDirectory(dir);
        return dir;
    }

    string ConfineToWorkspace(Department d, string relative)
    {
        string root = Path.GetFullPath(DeptWorkspace(d));
        string full = Path.GetFullPath(Path.Combine(root, relative));
        if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && full != root)
            throw new Exception("المسار بره مساحة عمل الإدارة وممنوع.");
        return full;
    }

    // ---------- provider keys (DPAPI per provider) ----------
    string LoadProviderKey(string provider)
    {
        if (data.ProviderKeysProtected.TryGetValue(provider, out string? enc) && !string.IsNullOrWhiteSpace(enc))
        {
            try
            {
                return Encoding.UTF8.GetString(ProtectedData.Unprotect(
                    Convert.FromBase64String(enc), null, DataProtectionScope.CurrentUser));
            }
            catch { return ""; }
        }
        return provider == data.AiProvider ? LoadApiKey() : "";
    }

    void SaveProviderKey(string provider, string key)
    {
        if (provider.EndsWith("CLI")) return;
        if (string.IsNullOrWhiteSpace(key)) { data.ProviderKeysProtected.Remove(provider); SaveData(); return; }
        data.ProviderKeysProtected[provider] = Convert.ToBase64String(ProtectedData.Protect(
            Encoding.UTF8.GetBytes(key.Trim()), null, DataProtectionScope.CurrentUser));
        SaveData();
    }

    static string Schema(params (string n, string t, string d, bool r)[] props)
    {
        var properties = new JsonObject(); var required = new JsonArray();
        foreach (var p in props)
        {
            properties[p.n] = new JsonObject { ["type"] = p.t, ["description"] = p.d };
            if (p.r) required.Add(p.n);
        }
        var s = new JsonObject { ["type"] = "object", ["properties"] = properties };
        if (required.Count > 0) s["required"] = required;
        return s.ToJsonString();
    }

    static string ArgS(JsonObject a, string n) => a[n]?.GetValue<string>()?.Trim() ?? "";

    List<AgentTool> BuildInternalTools(Department d, WorkTask? task)
    {
        return new List<AgentTool>
        {
            new() { Name = "send_message", Description = "ابعت مهمة/رسالة لإدارة تانية عشان وكيلها ينفذها (تسليم بين الوكلاء).",
                SchemaJson = Schema(("department","string","اسم الإدارة المستلمة",true),("message","string","نص المهمة أو الرسالة",true)),
                Run = a =>
                {
                    string dept = ArgS(a, "department"), msg = ArgS(a, "message");
                    if (!data.Departments.Any(x => x.Name == dept))
                        return Task.FromResult("إدارة غير موجودة: " + dept + ". الإدارات: " + string.Join("، ", data.Departments.Select(x => x.Name)));
                    data.Tasks.Insert(0, new WorkTask { Title = msg, Department = dept, Priority = "متوسطة" });
                    LogActivity(d.Name, $"سلّم مهمة لـ{dept}: {Truncate(msg, 80)}");
                    return Task.FromResult($"اتعملت مهمة جديدة عند {dept} وحالتها «جاي».");
                } },
            new() { Name = "remember", Description = "احفظ معلومة في ذاكرة الوكيل الدائمة.",
                SchemaJson = Schema(("text","string","المعلومة",true)),
                Run = a =>
                {
                    string t = ArgS(a, "text");
                    if (t != "" && !d.Memory.Contains(t)) { d.Memory.Add(t); if (d.Memory.Count > 100) d.Memory.RemoveAt(0); }
                    SaveData();
                    return Task.FromResult("اتحفظت في الذاكرة.");
                } },
            new() { Name = "list_company_tasks", Description = "اعرض مهام الشركة الحالية بحالاتها.",
                SchemaJson = Schema(),
                Run = _ => Task.FromResult(data.Tasks.Count == 0 ? "مفيش مهام." :
                    string.Join("\n", data.Tasks.Take(30).Select(t => $"- [{t.Status}] {t.Title} | {t.Department}"))) },
            new() { Name = "read_file", Description = "اقرأ ملف نصي من مساحة عمل إدارتك فقط.",
                SchemaJson = Schema(("path","string","مسار نسبي جوه مساحة العمل",true)),
                Run = a =>
                {
                    string full = ConfineToWorkspace(d, ArgS(a, "path"));
                    if (!File.Exists(full)) return Task.FromResult("الملف مش موجود.");
                    return Task.FromResult(Truncate(File.ReadAllText(full), 12000));
                } },
            new() { Name = "list_files", Description = "اعرض ملفات مساحة عمل إدارتك.",
                SchemaJson = Schema(),
                Run = _ =>
                {
                    var files = Directory.GetFiles(DeptWorkspace(d), "*", SearchOption.AllDirectories)
                        .Select(f => Path.GetRelativePath(DeptWorkspace(d), f)).Take(100);
                    return Task.FromResult(string.Join("\n", files) is { Length: > 0 } s ? s : "مساحة العمل فاضية.");
                } },
            new() { Name = "write_file", Description = "اكتب ملف في مساحة عمل إدارتك. فعل حساس: بيروح لموافقة صاحب الشركة الأول ومش بيتنفذ قبلها.",
                SchemaJson = Schema(("path","string","مسار نسبي",true),("content","string","محتوى الملف",true)),
                Run = a =>
                {
                    string rel = ArgS(a, "path");
                    ConfineToWorkspace(d, rel); // validate now
                    var payload = new JsonObject { ["department"] = d.Name, ["path"] = rel, ["content"] = ArgS(a, "content") };
                    data.Approvals.Insert(0, new Approval
                    {
                        Title = $"كتابة ملف: {rel}", Department = d.Name,
                        Details = $"الوكيل {d.Agent} عايز يكتب ملف في مساحة عمله:\n{rel}\n\n{Truncate(ArgS(a, "content"), 600)}",
                        ActionType = "write_file", ActionPayload = payload.ToJsonString(), TaskId = task?.Id ?? ""
                    });
                    if (task != null) task.Status = "مستني موافقتك";
                    LogActivity(d.Name, $"طلب موافقة لكتابة ملف {rel}");
                    return Task.FromResult("طلب الكتابة راح لصفحة الموافقات ومش هيتنفذ قبل موافقة صاحب الشركة. كمّل شغلك أو اختم بتقرير عن اللي مستني.");
                } },
            new() { Name = "fetch_url", Description = "اجلب محتوى صفحة ويب نصيًا (قراءة فقط).",
                SchemaJson = Schema(("url","string","رابط http/https",true)),
                Run = async a =>
                {
                    string url = ArgS(a, "url");
                    if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || (uri.Scheme != "http" && uri.Scheme != "https"))
                        return "رابط غير صالح.";
                    using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
                    http.DefaultRequestHeaders.UserAgent.ParseAdd("VirtualCompanyHQ/2.0");
                    string html = await http.GetStringAsync(uri);
                    html = Regex.Replace(html, "<script[\\s\\S]*?</script>|<style[\\s\\S]*?</style>", " ", RegexOptions.IgnoreCase);
                    string text = Regex.Replace(html, "<[^>]+>", " ");
                    text = Regex.Replace(System.Net.WebUtility.HtmlDecode(text), "\\s+", " ").Trim();
                    LogActivity(d.Name, $"جلب صفحة: {uri.Host}");
                    return Truncate(text, 12000);
                } },
            new() { Name = "run_command", Description = "نفّذ أمر نظام على الجهاز. فعل حساس جدًا: بيروح لموافقة صاحب الشركة بالنص الكامل ومش بيتنفذ قبلها أبدًا.",
                SchemaJson = Schema(("command","string","الأمر كامل كما سيتنفذ",true)),
                Run = a =>
                {
                    string cmd = ArgS(a, "command");
                    var payload = new JsonObject { ["department"] = d.Name, ["command"] = cmd };
                    data.Approvals.Insert(0, new Approval
                    {
                        Title = "تنفيذ أمر نظام", Department = d.Name,
                        Details = $"الوكيل {d.Agent} عايز ينفّذ الأمر ده على الجهاز:\n\n{cmd}",
                        ActionType = "run_command", ActionPayload = payload.ToJsonString(), TaskId = task?.Id ?? ""
                    });
                    if (task != null) task.Status = "مستني موافقتك";
                    LogActivity(d.Name, "طلب موافقة لتنفيذ أمر نظام");
                    return Task.FromResult("الأمر راح لصفحة الموافقات ومش هيتنفذ قبل موافقة صاحب الشركة. اختم بتقرير عن اللي مستني.");
                } },
            new() { Name = "request_approval", Description = "اطلب موافقة صاحب الشركة على قرار (صرف/إرسال/نشر/سعر).",
                SchemaJson = Schema(("title","string","عنوان القرار",true),("details","string","التفاصيل والأرقام",true)),
                Run = a =>
                {
                    data.Approvals.Insert(0, new Approval
                    {
                        Title = ArgS(a, "title"), Department = d.Name, Details = ArgS(a, "details"),
                        TaskId = task?.Id ?? ""
                    });
                    if (task != null) task.Status = "مستني موافقتك";
                    LogActivity(d.Name, $"طلب موافقة: {ArgS(a, "title")}");
                    return Task.FromResult("الطلب في صفحة الموافقات منتظر قرار صاحب الشركة.");
                } },
        };
    }

    string SystemPromptFor(Department d, bool withTools)
    {
        var sb = new StringBuilder(d.Instructions);
        sb.Append("\n\nقواعد ثابتة: رد بالعربية. ما تخترعش أرقام أو أسعار. أي صرف إعلانات أو إرسال لعميل أو نشر أو تغيير سعر محتاج موافقة بشرية صريحة قبل التنفيذ — اقترح واطلب موافقة بأداة request_approval.");
        if (d.Memory.Count > 0)
            sb.Append("\n\nذاكرتك المحفوظة:\n- " + string.Join("\n- ", d.Memory.TakeLast(30)));
        if (withTools)
            sb.Append("\nعندك أدوات داخلية (send_message للتسليم لإدارة تانية، remember، قراءة ملفات مساحة عملك، fetch_url) وأدوات حساسة (write_file/run_command) بتروح لموافقة صاحب الشركة قبل التنفيذ. استخدم الأدوات لما تحتاج بيانات أو تنفيذ فعلي، وسلّم الشغل اللي مش تخصصك للإدارة المختصة.");
        return sb.ToString();
    }

    // ---------- unified provider dispatch ----------
    async Task<string> RunAgentUnifiedAsync(string provider, string model, string apiKey, Department d, string prompt,
        bool useMcpTools = false, Action<string>? log = null, WorkTask? task = null)
    {
        if (!data.CompanyRunning)
            throw new Exception("الشركة واقفة من الهيدر. شغّلها الأول عشان الوكلاء يشتغلوا.");
        return provider switch
        {
            "Claude API" => await RunAnthropicAsync(model, apiKey, d, prompt, useMcpTools, log, task),
            "Codex CLI" => await RunCliProviderAsync("codex", model, d, prompt, log),
            "Claude Code CLI" => await RunCliProviderAsync("claude", model, d, prompt, log),
            _ => await RunOpenAiCompatAsync(provider, model, apiKey, d, prompt, useMcpTools, log, task),
        };
    }

    async Task<List<AgentTool>> CollectToolsAsync(Department d, WorkTask? task, bool useMcp, Action<string>? log,
        List<McpClient> clientsToDispose)
    {
        var tools = BuildInternalTools(d, task);
        if (useMcp)
        {
            foreach (var cfg in data.McpServers.Where(m => m.Enabled))
            {
                var client = new McpClient(cfg);
                try
                {
                    log?.Invoke($"🔌 بيتصل بسيرفر MCP «{cfg.Name}»...");
                    await client.ConnectAsync();
                    clientsToDispose.Add(client);
                    foreach (var t in client.Tools)
                    {
                        var captured = t; var capturedClient = client;
                        tools.Add(new AgentTool
                        {
                            Name = SanitizeFunctionName(cfg.Name + "__" + t.Name),
                            Description = t.Description,
                            SchemaJson = t.InputSchemaJson,
                            Run = a => capturedClient.CallToolAsync(captured.Name, a)
                        });
                    }
                    log?.Invoke($"✔ «{cfg.Name}»: {client.Tools.Count} أداة جاهزة.");
                }
                catch (Exception ex)
                {
                    client.Dispose();
                    log?.Invoke($"✖ «{cfg.Name}» ما اتصلش: {ex.Message}");
                }
            }
        }
        return tools;
    }

    async Task<string> RunOpenAiCompatAsync(string provider, string model, string apiKey, Department d, string prompt,
        bool useMcp, Action<string>? log, WorkTask? task)
    {
        bool toolsOk = provider != "Gemini";
        if (!toolsOk && useMcp) log?.Invoke("⚠ أدوات MCP مش مفعّلة مع Gemini في النسخة دي — الوكيل هيشتغل نصيًا بس.");
        var clients = new List<McpClient>();
        try
        {
            var tools = toolsOk ? await CollectToolsAsync(d, task, useMcp, log, clients) : new List<AgentTool>();
            var byName = tools.GroupBy(t => t.Name).ToDictionary(g => g.Key, g => g.First());
            var toolsArray = new JsonArray();
            foreach (var t in byName.Values)
            {
                JsonNode? schema;
                try { schema = JsonNode.Parse(t.SchemaJson); }
                catch { schema = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() }; }
                toolsArray.Add(new JsonObject
                {
                    ["type"] = "function",
                    ["function"] = new JsonObject { ["name"] = t.Name, ["description"] = t.Description, ["parameters"] = schema }
                });
            }
            var messages = new JsonArray
            {
                new JsonObject { ["role"] = "system", ["content"] = SystemPromptFor(d, tools.Count > 0) },
                new JsonObject { ["role"] = "user", ["content"] = prompt }
            };
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(300) };
            http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);
            const int maxSteps = 8;
            for (int step = 0; step <= maxSteps; step++)
            {
                var payload = new JsonObject { ["model"] = model, ["messages"] = messages.DeepClone() };
                if (toolsArray.Count > 0) { payload["tools"] = toolsArray.DeepClone(); payload["tool_choice"] = "auto"; }
                using var req = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");
                using var resp = await http.PostAsync(ProviderBaseUrl(provider) + "/chat/completions", req);
                string text = await resp.Content.ReadAsStringAsync();
                if (!resp.IsSuccessStatusCode)
                    throw new Exception($"المزوّد {provider} رد بـ {(int)resp.StatusCode}: {Truncate(text, 400)}");
                var message = (JsonNode.Parse(text) as JsonObject)?["choices"]?[0]?["message"] as JsonObject
                    ?? throw new Exception("المزوّد رد بشكل غير متوقع.");
                var toolCalls = message["tool_calls"] as JsonArray;
                if (toolCalls == null || toolCalls.Count == 0)
                {
                    string reply = message["content"]?.GetValue<string>() ?? "";
                    if (string.IsNullOrWhiteSpace(reply)) throw new Exception("المزوّد رد من غير محتوى.");
                    return reply;
                }
                if (step == maxSteps) return "الوكيل وصل لحد خطوات الأدوات من غير رد نهائي. راجع السجل.";
                messages.Add(message.DeepClone());
                foreach (var call in toolCalls.OfType<JsonObject>())
                {
                    string fn = call["function"]?["name"]?.GetValue<string>() ?? "";
                    string argsJson = call["function"]?["arguments"]?.GetValue<string>() ?? "{}";
                    string result;
                    log?.Invoke($"🛠 {fn}({Truncate(argsJson, 200)})");
                    try
                    {
                        if (!byName.TryGetValue(fn, out var tool)) result = "أداة غير معروفة: " + fn;
                        else
                        {
                            var argsObj = JsonNode.Parse(string.IsNullOrWhiteSpace(argsJson) ? "{}" : argsJson) as JsonObject ?? new JsonObject();
                            result = await tool.Run(argsObj);
                        }
                        log?.Invoke($"✔ {fn}: {Truncate(result, 400)}");
                    }
                    catch (Exception ex) { result = "خطأ: " + ex.Message; log?.Invoke("✖ " + result); }
                    messages.Add(new JsonObject
                    {
                        ["role"] = "tool",
                        ["tool_call_id"] = call["id"]?.GetValue<string>() ?? "",
                        ["content"] = Truncate(result, 8000)
                    });
                }
            }
            return "";
        }
        finally { foreach (var c in clients) c.Dispose(); }
    }

    async Task<string> RunAnthropicAsync(string model, string apiKey, Department d, string prompt,
        bool useMcp, Action<string>? log, WorkTask? task)
    {
        if (string.IsNullOrWhiteSpace(model) || model == "افتراضي الحساب") model = "claude-sonnet-4-5";
        var clients = new List<McpClient>();
        try
        {
            var tools = await CollectToolsAsync(d, task, useMcp, log, clients);
            var byName = tools.GroupBy(t => t.Name).ToDictionary(g => g.Key, g => g.First());
            var toolsArray = new JsonArray();
            foreach (var t in byName.Values)
            {
                JsonNode? schema;
                try { schema = JsonNode.Parse(t.SchemaJson); }
                catch { schema = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() }; }
                toolsArray.Add(new JsonObject { ["name"] = t.Name, ["description"] = t.Description, ["input_schema"] = schema });
            }
            var messages = new JsonArray
            {
                new JsonObject { ["role"] = "user", ["content"] = prompt }
            };
            using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(300) };
            http.DefaultRequestHeaders.Add("x-api-key", apiKey);
            http.DefaultRequestHeaders.Add("anthropic-version", "2023-06-01");
            const int maxSteps = 8;
            for (int step = 0; step <= maxSteps; step++)
            {
                var payload = new JsonObject
                {
                    ["model"] = model,
                    ["max_tokens"] = 4096,
                    ["system"] = SystemPromptFor(d, true),
                    ["messages"] = messages.DeepClone(),
                    ["tools"] = toolsArray.DeepClone()
                };
                using var req = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");
                using var resp = await http.PostAsync("https://api.anthropic.com/v1/messages", req);
                string text = await resp.Content.ReadAsStringAsync();
                if (!resp.IsSuccessStatusCode)
                    throw new Exception($"Claude API رد بـ {(int)resp.StatusCode}: {Truncate(text, 400)}");
                var doc = JsonNode.Parse(text) as JsonObject ?? throw new Exception("Claude رد بشكل غير متوقع.");
                var content = doc["content"] as JsonArray ?? new JsonArray();
                var toolUses = content.OfType<JsonObject>().Where(b => b["type"]?.GetValue<string>() == "tool_use").ToList();
                string replyText = string.Join("\n", content.OfType<JsonObject>()
                    .Where(b => b["type"]?.GetValue<string>() == "text")
                    .Select(b => b["text"]?.GetValue<string>() ?? ""));
                if (toolUses.Count == 0)
                {
                    if (string.IsNullOrWhiteSpace(replyText)) throw new Exception("Claude رد من غير محتوى.");
                    return replyText;
                }
                if (step == maxSteps) return "الوكيل وصل لحد خطوات الأدوات من غير رد نهائي. راجع السجل.";
                messages.Add(new JsonObject { ["role"] = "assistant", ["content"] = content.DeepClone() });
                var results = new JsonArray();
                foreach (var use in toolUses)
                {
                    string fn = use["name"]?.GetValue<string>() ?? "";
                    var input = use["input"] as JsonObject ?? new JsonObject();
                    string result; bool isError = false;
                    log?.Invoke($"🛠 {fn}({Truncate(input.ToJsonString(), 200)})");
                    try
                    {
                        if (!byName.TryGetValue(fn, out var tool)) { result = "أداة غير معروفة: " + fn; isError = true; }
                        else result = await tool.Run(input);
                        log?.Invoke($"✔ {fn}: {Truncate(result, 400)}");
                    }
                    catch (Exception ex) { result = "خطأ: " + ex.Message; isError = true; log?.Invoke("✖ " + result); }
                    results.Add(new JsonObject
                    {
                        ["type"] = "tool_result",
                        ["tool_use_id"] = use["id"]?.GetValue<string>() ?? "",
                        ["content"] = Truncate(result, 8000),
                        ["is_error"] = isError
                    });
                }
                messages.Add(new JsonObject { ["role"] = "user", ["content"] = results });
            }
            return "";
        }
        finally { foreach (var c in clients) c.Dispose(); }
    }

    // ---------- local CLI providers: Codex / Claude Code ----------
    public static string? FindInPath(string exe)
    {
        string[] exts = OperatingSystem.IsWindows() ? new[] { ".exe", ".cmd", ".bat", "" } : new[] { "" };
        foreach (string dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator))
        {
            if (string.IsNullOrWhiteSpace(dir)) continue;
            foreach (string ext in exts)
            {
                string candidate = Path.Combine(dir.Trim(), exe + ext);
                if (File.Exists(candidate)) return candidate;
            }
        }
        return null;
    }

    async Task<string> RunCliProviderAsync(string cli, string model, Department d, string prompt, Action<string>? log)
    {
        string? path = FindInPath(cli);
        string label = cli == "codex" ? "Codex CLI" : "Claude Code CLI";
        if (path == null)
            throw new Exception($"{label} مش مثبت على الجهاز أو مش في PATH. ثبّته وسجّل دخول بحسابك الأول، وبعدين جرّب تاني. " +
                (cli == "codex" ? "التثبيت: npm i -g @openai/codex ثم codex login." : "التثبيت: npm i -g @anthropic-ai/claude-code ثم claude login."));
        string workspace = DeptWorkspace(d);
        string fullPrompt = SystemPromptFor(d, false) +
            $"\n\nمساحة عملك الحالية هي مجلد الشغل. نفّذ المهمة دي واختم بملخص عربي قصير:\n{prompt}";
        var psi = new ProcessStartInfo
        {
            FileName = path,
            WorkingDirectory = workspace,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
        };
        // Arguments passed separately (no shell), so the prompt cannot inject commands.
        if (cli == "codex")
        {
            psi.ArgumentList.Add("exec");
            psi.ArgumentList.Add("--sandbox"); psi.ArgumentList.Add("workspace-write");
            psi.ArgumentList.Add("--skip-git-repo-check");
            if (!string.IsNullOrWhiteSpace(model) && model != "افتراضي الحساب")
            { psi.ArgumentList.Add("-m"); psi.ArgumentList.Add(model); }
            psi.ArgumentList.Add(fullPrompt);
        }
        else
        {
            psi.ArgumentList.Add("-p");
            psi.ArgumentList.Add(fullPrompt);
            psi.ArgumentList.Add("--permission-mode"); psi.ArgumentList.Add("acceptEdits");
            if (!string.IsNullOrWhiteSpace(model) && model != "افتراضي الحساب")
            { psi.ArgumentList.Add("--model"); psi.ArgumentList.Add(model); }
        }
        log?.Invoke($"▶ تشغيل {label} في مساحة عمل {d.Name}...");
        using var proc = Process.Start(psi) ?? throw new Exception($"معرفتش أشغّل {label}.");
        proc.StandardInput.Close();
        var stdoutTask = proc.StandardOutput.ReadToEndAsync();
        var stderrTask = proc.StandardError.ReadToEndAsync();
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(10));
        try { await proc.WaitForExitAsync(cts.Token); }
        catch (OperationCanceledException)
        {
            try { proc.Kill(entireProcessTree: true); } catch { }
            throw new Exception($"{label} خد أكتر من 10 دقايق واتوقف.");
        }
        string stdout = await stdoutTask, stderr = await stderrTask;
        if (proc.ExitCode != 0)
            throw new Exception($"{label} خرج بكود {proc.ExitCode}. غالبًا مش مسجل دخول أو الحساب وصل لحدّه.\n{Truncate(stderr + stdout, 600)}");
        if (string.IsNullOrWhiteSpace(stdout))
            throw new Exception($"{label} خلّص من غير مخرجات.\n{Truncate(stderr, 400)}");
        return stdout.Trim();
    }

    // ---------- task execution engine ----------
    async Task ExecuteTaskAsync(WorkTask task, Action<string>? log = null)
    {
        var d = data.Departments.FirstOrDefault(x => x.Name == task.Department)
            ?? throw new Exception("إدارة المهمة مش موجودة: " + task.Department);
        task.Status = "شغال";
        d.Status = "شغال على مهمة";
        task.Log = "";
        SaveData(); RefreshHeaderKpis(); RefreshBuilding();
        LogActivity(d.Name, $"بدأ تنفيذ: {Truncate(task.Title, 80)}");
        void TaskLog(string line)
        {
            task.Log += line + "\n";
            log?.Invoke(line);
        }
        try
        {
            string provider = data.AiProvider, model = data.AiModel;
            string key = provider.EndsWith("CLI") ? "" : LoadProviderKey(provider);
            if (!provider.EndsWith("CLI") && string.IsNullOrWhiteSpace(key))
                throw new Exception($"مفيش مفتاح محفوظ للمزوّد {provider}. حطه من صفحة «تشغيل وكيل AI» الأول.");
            string reply = await RunAgentUnifiedAsync(provider, model, key, d,
                "نفّذ المهمة دي واختم بملخص النتيجة:\n" + task.Title,
                data.McpToolsEnabled, TaskLog, task);
            task.Result = reply;
            if (task.Status == "شغال") task.Status = "خلص";
            d.Status = task.Status == "خلص" ? "متاح" : "منتظر موافقة";
            LogActivity(d.Name, task.Status == "خلص"
                ? $"خلّص: {Truncate(task.Title, 80)}"
                : $"مستني موافقتك في: {Truncate(task.Title, 80)}");
        }
        catch (Exception ex)
        {
            task.Status = "جاي";
            task.Result = "فشل التنفيذ: " + ex.Message;
            d.Status = "مشكلة";
            LogActivity(d.Name, $"فشل تنفيذ «{Truncate(task.Title, 60)}»: {Truncate(ex.Message, 120)}");
            throw;
        }
        finally { SaveData(); RefreshHeaderKpis(); RefreshBuilding(); }
    }

    // ---------- approvals: execute approved sensitive actions ----------
    async Task ExecuteApprovedActionAsync(Approval a)
    {
        if (string.IsNullOrWhiteSpace(a.ActionType)) return;
        var payload = JsonNode.Parse(a.ActionPayload) as JsonObject ?? new JsonObject();
        var d = data.Departments.FirstOrDefault(x => x.Name == a.Department) ?? data.Departments[0];
        if (a.ActionType == "write_file")
        {
            string full = ConfineToWorkspace(d, ArgS(payload, "path"));
            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            await File.WriteAllTextAsync(full, ArgS(payload, "content"), Encoding.UTF8);
            LogActivity(d.Name, $"اتكتب ملف بموافقتك: {ArgS(payload, "path")}");
        }
        else if (a.ActionType == "run_command")
        {
            string cmd = ArgS(payload, "command");
            var psi = new ProcessStartInfo
            {
                FileName = OperatingSystem.IsWindows() ? "cmd.exe" : "/bin/sh",
                WorkingDirectory = DeptWorkspace(d),
                RedirectStandardOutput = true, RedirectStandardError = true,
                UseShellExecute = false, CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            };
            psi.ArgumentList.Add(OperatingSystem.IsWindows() ? "/c" : "-c");
            psi.ArgumentList.Add(cmd);
            using var proc = Process.Start(psi) ?? throw new Exception("معرفتش أشغّل الأمر.");
            string stdout = await proc.StandardOutput.ReadToEndAsync();
            string stderr = await proc.StandardError.ReadToEndAsync();
            await proc.WaitForExitAsync();
            LogActivity(d.Name, $"اتنفذ أمر بموافقتك (كود {proc.ExitCode}): {Truncate(cmd, 80)}");
            a.Details += $"\n\n— نتيجة التنفيذ (كود {proc.ExitCode}):\n{Truncate(stdout + stderr, 1500)}";
        }
        var task = data.Tasks.FirstOrDefault(t => t.Id == a.TaskId);
        if (task != null && task.Status == "مستني موافقتك") task.Status = "خلص";
        SaveData(); RefreshHeaderKpis(); RefreshBuilding();
    }

    // ---------- routines ----------
    void StartRoutineTimer()
    {
        routineTimer = new System.Windows.Forms.Timer { Interval = 30000 };
        routineTimer.Tick += async (_, _) => await CheckRoutinesAsync();
        routineTimer.Start();
    }

    async Task CheckRoutinesAsync()
    {
        if (routineBusy || !data.CompanyRunning) return;
        string today = DateTime.Now.ToString("yyyy-MM-dd");
        string now = DateTime.Now.ToString("HH:mm");
        try
        {
            routineBusy = true;
            if (data.MorningReportLastRun != today &&
                string.Compare(now, data.MorningReportTime, StringComparison.Ordinal) >= 0)
            {
                data.MorningReportLastRun = today; SaveData();
                var gm = data.Departments[0];
                var task = new WorkTask
                {
                    Title = "التقرير الصباحي اليومي: لخّص حالة الشركة والقرارات المطلوبة من البيانات دي:\n" + BuildReport(),
                    Department = gm.Name, Priority = "عالية"
                };
                data.Tasks.Insert(0, task); SaveData();
                LogActivity(gm.Name, "روتين التقرير الصباحي اشتغل");
                try { await ExecuteTaskAsync(task); } catch { /* logged inside */ }
            }
            foreach (var r in data.Routines.Where(r => r.Enabled && r.LastRunDate != today &&
                         string.Compare(now, r.Time, StringComparison.Ordinal) >= 0).ToList())
            {
                r.LastRunDate = today; SaveData();
                var task = new WorkTask { Title = r.Instructions, Department = r.Department, Priority = "متوسطة" };
                data.Tasks.Insert(0, task); SaveData();
                LogActivity(r.Department, $"روتين «{r.Title}» اشتغل");
                try { await ExecuteTaskAsync(task); } catch { /* logged inside */ }
            }
        }
        finally { routineBusy = false; }
    }
}
