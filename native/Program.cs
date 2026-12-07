using System.Diagnostics;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace VirtualCompany;

public class Department
{
    public string Name { get; set; } = "";
    public string Agent { get; set; } = "";
    public string Role { get; set; } = "";
    public string Status { get; set; } = "جاهز";
    public string Kpi { get; set; } = "";
    public string Instructions { get; set; } = "";
    public string SystemUrl { get; set; } = "";
    public string ColorHex { get; set; } = "#1F7A5C";
    public List<string> Memory { get; set; } = new();
    public int Credits { get; set; } = 0;
}

public class WorkTask
{
    public string Title { get; set; } = "";
    public string Department { get; set; } = "";
    public string Priority { get; set; } = "متوسطة";
    public string Status { get; set; } = "جاي";
    public string Created { get; set; } = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Result { get; set; } = "";
    public string Log { get; set; } = "";
}

public class Approval
{
    public string Title { get; set; } = "";
    public string Department { get; set; } = "";
    public string Details { get; set; } = "";
    public string Status { get; set; } = "منتظرة موافقة";
    public string Created { get; set; } = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
    public string ActionType { get; set; } = "";   // run_command | write_file | ""
    public string ActionPayload { get; set; } = "";
    public string TaskId { get; set; } = "";
}

public class AppData
{
    public List<Department> Departments { get; set; } = new();
    public List<WorkTask> Tasks { get; set; } = new();
    public List<Approval> Approvals { get; set; } = new();
    public string OpenBotPath { get; set; } = "";
    public string CompanyName { get; set; } = "شركتي";
    public string AiProvider { get; set; } = "Groq";
    public string AiModel { get; set; } = "openai/gpt-oss-120b";
    // API key encrypted with Windows DPAPI (CurrentUser), never stored in plain text.
    public string AiKeyProtected { get; set; } = "";
    public List<McpServerConfig> McpServers { get; set; } = new();
    public bool McpToolsEnabled { get; set; } = false;
    public Dictionary<string, string> ProviderKeysProtected { get; set; } = new();
    public List<ActivityEntry> ActivityLog { get; set; } = new();
    public List<Routine> Routines { get; set; } = new();
    public bool CompanyRunning { get; set; } = true;
    public bool NightMode { get; set; } = false;
    public int DailySpendLimit { get; set; } = 200;
    public string MorningReportTime { get; set; } = "09:00";
    public string MorningReportLastRun { get; set; } = "";
    public bool SetupDone { get; set; } = false;
}

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        if (args.Contains("--mcp-server"))
        {
            McpServer.Run();
            return;
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

public partial class MainForm : Form
{
    public const string AppVersion = "3.0.1";
    const string GitHubRepo = "khaledafifyfx-oss/virtual-company-hq";
    // Nexus design system: charcoal frame, warm amber accent, bone text.
    static readonly Color Navy = Color.FromArgb(23, 26, 33);
    static readonly Color Navy2 = Color.FromArgb(34, 38, 47);
    static readonly Color Green = Color.FromArgb(201, 122, 32);
    static readonly Color Amber = Color.FromArgb(232, 163, 61);
    static readonly Color Bg = Color.FromArgb(16, 18, 22);
    static readonly Color Surface = Color.FromArgb(28, 32, 41);
    static readonly Color Bone = Color.FromArgb(242, 238, 230);
    static readonly Color Muted = Color.FromArgb(154, 163, 178);

    readonly string dataDir = Path.Combine(AppContext.BaseDirectory, "VirtualCompanyData");
    string DataFile => Path.Combine(dataDir, "data.json");
    AppData data = new();
    Panel content = new();
    Panel sidebarPanel = new();
    readonly List<Button> navButtons = new();
    bool sidebarCollapsed;
    Label titleLabel = new();
    McpClient? mcpTestClient;
    List<McpToolInfo> mcpTestTools = new();

    public MainForm()
    {
        Text = $"نيكسس — Nexus v{AppVersion}";
        Width = 1280; Height = 800;
        MinimumSize = new Size(1024, 640);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Bg;
        Font = new Font("Segoe UI", 10);
        LoadData();
        FormClosing += (_, _) => mcpTestClient?.Dispose();
        BuildShell();
        ShowOfficeV2();
        if (!data.SetupDone) Shown += (_, _) => ShowSetupWizard();
        StartRoutineTimer();
        _ = CheckForUpdatesAsync(manual: false);
    }

    void LoadData()
    {
        Directory.CreateDirectory(dataDir);
        if (File.Exists(DataFile))
        {
            try { data = JsonSerializer.Deserialize<AppData>(File.ReadAllText(DataFile)) ?? Seed(); }
            catch { data = Seed(); }
        }
        else { data = Seed(); SaveData(); }
        NormalizeData();
    }

    public static AppData Seed() => new()
    {
        Departments = new()
        {
            new(){ Name="الإدارة العامة", Agent="المدير العام", Role="توزيع المهام والتقارير اليومية ورفع القرارات", Kpi="تقرير صباحي ومسائي", ColorHex="#1F7A5C", Instructions="أنت المدير العام للشركة الافتراضية. استقبل الهدف من صاحب الشركة، وزّعه على الإدارات، تابع التنفيذ، واجمع تقريرًا صباحيًا ومسائيًا مختصرًا بالأرقام والقرارات المطلوبة. لا تنفّذ صرفًا أو إرسالًا لعميل أو نشرًا بدون موافقة بشرية." },
            new(){ Name="التسويق والإعلانات", Agent="وكيل التسويق", Role="مراقبة حملات Meta وجودة الليدز عبر Alradar", Kpi="CPL وتكلفة الليد المؤهل", ColorHex="#E8A33D", SystemUrl="https://alradar.duckdns.org", Instructions="راقب حملات Meta الإعلانية: الصرف، الليدز، CPL، وجودة الليد. اقترح إيقاف أو زيادة ميزانية بالأرقام، والتنفيذ بعد موافقة صاحب الشركة فقط." },
            new(){ Name="المبيعات ومتابعة الليدز", Agent="وكيل المبيعات", Role="ليدز جديدة وغير متابَعَة ومتأخرة ورسائل متابعة", Kpi="زمن أول متابعة ونسبة التحويل", ColorHex="#3B82C4", Instructions="تابع الليدز الجديدة وغير المتابَعَة والمتأخرة. جهّز مسودة رسالة متابعة لكل ليد، ولا ترسل أي رسالة لعميل قبل الموافقة. سجّل نتيجة كل متابعة." },
            new(){ Name="المحتوى وSEO", Agent="وكيل المحتوى", Role="مقالات المدونة وسكربتات الريلز وصفحات المشاريع", Kpi="مقال أسبوعيًا وترتيب البحث", ColorHex="#8B5CF6", SystemUrl="https://royalhills-egy.com/blog/", Instructions="اكتب مقالات وسكربتات مبنية على أرقام موثقة من كتالوج المشاريع فقط. لا تخترع أسعارًا. النشر بعد مراجعة وموافقة صاحب الشركة." },
            new(){ Name="العمليات والموارد البشرية", Agent="وكيل العمليات", Role="الحضور والغياب والإجازات والمهام عبر Dawam", Kpi="غياب وتأخير ومهام متأخرة", ColorHex="#E5638C", SystemUrl="https://dawam.duckdns.org", Instructions="راجع بيانات الحضور والانصراف والإجازات والمهام المتأخرة يوميًا، ونبّه صاحب الشركة بالغياب والتأخير بالأسماء." },
            new(){ Name="المالية والتقارير", Agent="وكيل المالية", Role="صرف الإعلانات والعقود والعمولات — تقارير فقط", Kpi="صرف شهري وتكلفة ليد", ColorHex="#C9A227", Instructions="اجمع أرقام الصرف والعقود والعمولات من المصادر المتصلة وقدم تقارير دقيقة. قراءة وتقارير فقط، بدون أي حركة مالية." },
            new(){ Name="خدمة العملاء", Agent="وكيل خدمة العملاء", Role="تصنيف الاستفسارات ومسودات ردود واتساب", Kpi="زمن الرد ورضا العملاء", ColorHex="#2AA198", Instructions="صنّف استفسارات العملاء وجهّز مسودات ردود دقيقة من بيانات المشاريع. صعّد الشكاوى وأسئلة الأسعار النهائية لصاحب الشركة." },
            new(){ Name="البحث والمنافسين", Agent="وكيل البحث", Role="أسعار المنافسين وأخبار السوق بمصادر", Kpi="تقرير منافسين أسبوعي", ColorHex="#7A8B99", Instructions="تابع أسعار ومشاريع المنافسين وأخبار السوق من مصادر موثقة، وافصل الرقم المؤكد عن المتضارب، مع رابط المصدر." },
        },
        Tasks = new()
        {
            new(){ Title="إعداد التقرير الصباحي الأول", Department="الإدارة العامة", Priority="عالية" },
            new(){ Title="مراجعة الليدز غير المتابَعَة", Department="المبيعات ومتابعة الليدز", Priority="عالية" },
            new(){ Title="مراجعة أداء حملات الأسبوع", Department="التسويق والإعلانات", Priority="متوسطة" },
        },
        Approvals = new()
        {
            new(){ Title="مثال: اعتماد رسالة متابعة ليد", Department="المبيعات ومتابعة الليدز", Details="دي موافقة تجريبية عشان تشوف الشكل. امسحها أو ارفضها وابدأ بموافقات حقيقية." },
        }
    };

    void SaveData()
    {
        Directory.CreateDirectory(dataDir);
        var opts = new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        File.WriteAllText(DataFile, JsonSerializer.Serialize(data, opts), Encoding.UTF8);
    }

    Button NavButton(string text, Action onClick)
    {
        var b = new Button
        {
            Text = text, Dock = DockStyle.Top, Height = 46, FlatStyle = FlatStyle.Flat,
            BackColor = Navy, ForeColor = Color.White, TextAlign = ContentAlignment.MiddleRight,
            Font = new Font("Segoe UI", 11, FontStyle.Bold), Cursor = Cursors.Hand
        };
        b.FlatAppearance.BorderSize = 0;
        b.Tag = text;
        navButtons.Add(b);
        b.Click += (_, _) => onClick();
        return b;
    }

    void BuildShell()
    {
        var sidebar = sidebarPanel = new Panel { Dock = DockStyle.Right, Width = 240, BackColor = Navy };
        var logo = new Label
        {
            Text = "نيكسس\nNexus", Dock = DockStyle.Top, Height = 92,
            ForeColor = Amber, Font = new Font("Segoe UI", 17, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleCenter, BackColor = Navy2
        };
        sidebar.Controls.Add(NavButton("الإعدادات والربط", ShowSettings));
        sidebar.Controls.Add(NavButton("تشغيل وكيل AI", ShowAgentChat));
        sidebar.Controls.Add(NavButton("MCP — أدوات وسيرفرات", ShowMcp));
        sidebar.Controls.Add(NavButton("الوكلاء وتعليماتهم", ShowAgents));
        sidebar.Controls.Add(NavButton("التقرير الصباحي", ShowReport));
        sidebar.Controls.Add(NavButton("الموافقات", ShowApprovals));
        sidebar.Controls.Add(NavButton("المهام والروتينات", ShowTasksV2));
        sidebar.Controls.Add(NavButton("المبنى — الشركة", ShowOfficeV2));
        sidebar.Controls.Add(logo);

        var header = new Panel { Dock = DockStyle.Top, Height = 64, BackColor = Navy };
        titleLabel = new Label
        {
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleRight,
            Font = new Font("Segoe UI", 16, FontStyle.Bold), ForeColor = Bone,
            Padding = new Padding(0, 0, 24, 0)
        };
        header.Controls.Add(titleLabel);

        content = new Panel { Dock = DockStyle.Fill, BackColor = Bg, Padding = new Padding(20), AutoScroll = true };
        content.ControlAdded += (_, e) => ThemeTree(e.Control);
        Controls.Add(content);
        Controls.Add(header);
        Controls.Add(sidebar);
    }


    static void ThemeTree(Control c)
    {
        if (c is TextBox or ListBox or ComboBox)
        {
            c.BackColor = Color.FromArgb(35, 40, 51);
            c.ForeColor = Bone;
        }
        if (c is CheckBox cb) cb.ForeColor = Bone;
        c.ControlAdded += (_, e) => ThemeTree(e.Control);
        foreach (Control child in c.Controls) ThemeTree(child);
    }

    void ShowSetupWizard()
    {
        using var form = new Form
        {
            Text = "نيكسس — إعداد أول مرة", Width = 620, Height = 640,
            StartPosition = FormStartPosition.CenterParent, BackColor = Bg,
            Font = new Font("Segoe UI", 11), RightToLeft = RightToLeft.Yes,
            ForeColor = Bone, FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false
        };
        var title = Lbl("أهلًا بيك في نيكسس — Nexus", 16, true, Amber); title.SetBounds(20, 16, 560, 36);
        var sub = Lbl("إعداد سريع أول مرة: اسم شركتك، مزوّد الذكاء، والإدارات اللي هتشتغل.", 10, false, Muted);
        sub.SetBounds(20, 54, 560, 28);

        var compLbl = Lbl("اسم الشركة", 11, true); compLbl.SetBounds(420, 96, 160, 30);
        var comp = new TextBox { Text = data.CompanyName, Font = new Font("Segoe UI", 11) };
        comp.SetBounds(20, 96, 390, 34);

        string? codex = FindInPath("codex"), claude = FindInPath("claude");
        var detect = Lbl(
            $"اكتشاف على جهازك: Codex CLI {(codex != null ? "✔ موجود" : "✖ مش موجود")} · Claude Code CLI {(claude != null ? "✔ موجود" : "✖ مش موجود")}",
            10, true, Amber);
        detect.SetBounds(20, 142, 560, 30);

        var provLbl = Lbl("مزوّد الذكاء", 11, true); provLbl.SetBounds(420, 182, 160, 30);
        var prov = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 11) };
        prov.SetBounds(20, 182, 390, 34);
        prov.Items.AddRange(new object[] { "Groq", "Gemini", "OpenAI", "Claude API", "Codex CLI", "Claude Code CLI" });
        prov.SelectedItem = prov.Items.Contains(data.AiProvider) ? data.AiProvider
            : codex != null ? "Codex CLI" : claude != null ? "Claude Code CLI" : "Groq";

        var keyLbl = Lbl("مفتاح API (لو المزوّد محتاجه)", 11, true); keyLbl.SetBounds(360, 228, 220, 30);
        var key = new TextBox { Font = new Font("Segoe UI", 11), UseSystemPasswordChar = true, PlaceholderText = "يتحفظ مشفّر على جهازك بس" };
        key.SetBounds(20, 228, 330, 34);

        var deptLbl = Lbl("الإدارات اللي هتشتغل", 11, true); deptLbl.SetBounds(20, 276, 560, 30);
        var checks = new List<CheckBox>();
        int y = 310;
        foreach (var d in data.Departments)
        {
            var cb = new CheckBox { Text = $"{d.Name} — {d.Agent}", Checked = true, RightToLeft = RightToLeft.Yes, Font = new Font("Segoe UI", 11), ForeColor = Bone };
            cb.SetBounds(300, y, 280, 28);
            checks.Add(cb); form.Controls.Add(cb);
            y += 30;
            if (y > 540) break;
        }
        var finish = Btn("ابدأ الشغل في نيكسس"); finish.Width = 220; finish.Location = new Point(360, 556);
        finish.Click += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(comp.Text)) data.CompanyName = comp.Text.Trim();
            data.AiProvider = prov.Text;
            if (!string.IsNullOrWhiteSpace(key.Text)) SaveProviderKey(prov.Text, key.Text.Trim());
            var keep = checks.Where(c => c.Checked).Select(c => c.Text.Split(" — ")[0]).ToHashSet();
            if (keep.Count > 0 && keep.Count < data.Departments.Count)
                data.Departments = data.Departments.Where(d => keep.Contains(d.Name)).ToList();
            data.SetupDone = true;
            SaveData();
            LogActivity("الإدارة العامة", "اكتمل إعداد نيكسس أول مرة");
            form.Close();
            ShowOfficeV2();
        };
        var skip = Btn("تخطي دلوقتي", Navy2); skip.Width = 150; skip.Location = new Point(190, 556);
        skip.Click += (_, _) => { data.SetupDone = true; SaveData(); form.Close(); };
        form.Controls.AddRange(new Control[] { title, sub, compLbl, comp, detect, provLbl, prov, keyLbl, key, deptLbl, finish, skip });
        ThemeTree(form);
        form.ShowDialog(this);
    }

    void SetView(string title)
    {
        titleLabel.Text = title;
        content.Controls.Clear();
    }

    Label Lbl(string text, float size = 10, bool bold = false, Color? color = null) => new()
    {
        Text = text, AutoSize = false, TextAlign = ContentAlignment.MiddleRight,
        Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
        ForeColor = color ?? Bone
    };

    Button Btn(string text, Color? bg = null)
    {
        var b = new Button
        {
            Text = text, Height = 38, FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
            BackColor = bg ?? Green, ForeColor = Color.White,
            Font = new Font("Segoe UI", 10, FontStyle.Bold)
        };
        b.FlatAppearance.BorderSize = 0;
        return b;
    }

    void ShowOffice()
    {
        SetView("المكتب الافتراضي — إدارات الشركة");
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoScroll = true, RightToLeft = RightToLeft.Yes };
        foreach (var d in data.Departments)
        {
            int open = data.Tasks.Count(t => t.Department == d.Name && (t.Status == "جاي" || t.Status == "شغال" || t.Status == "مستني موافقتك"));
            int waiting = data.Approvals.Count(a => a.Department == d.Name && a.Status == "منتظرة موافقة");
            var card = new Panel { Width = 330, Height = 196, BackColor = Surface, Margin = new Padding(10), BorderStyle = BorderStyle.FixedSingle };
            var head = new Panel { Dock = DockStyle.Top, Height = 44, BackColor = Navy };
            head.Controls.Add(new Label { Text = d.Name, Dock = DockStyle.Fill, ForeColor = Color.White, Font = new Font("Segoe UI", 12, FontStyle.Bold), TextAlign = ContentAlignment.MiddleRight, Padding = new Padding(0, 0, 14, 0) });
            var body = new Label
            {
                Dock = DockStyle.Fill, TextAlign = ContentAlignment.TopRight, Padding = new Padding(14),
                Font = new Font("Segoe UI", 10), ForeColor = Bone,
                Text = $"{d.Agent}\n{d.Role}\n\nالحالة: {d.Status}   |   مهام مفتوحة: {open}   |   موافقات منتظرة: {waiting}\nالمؤشر: {d.Kpi}"
            };
            card.Controls.Add(body);
            card.Controls.Add(head);
            flow.Controls.Add(card);
        }
        content.Controls.Add(flow);
    }

    DataGridView Grid()
    {
        var g = new DataGridView
        {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, MultiSelect = false,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, RightToLeft = RightToLeft.Yes,
            BackgroundColor = Color.White, Font = new Font("Segoe UI", 10), RowHeadersVisible = false
        };
        g.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 10, FontStyle.Bold);
        g.ColumnHeadersDefaultCellStyle.BackColor = Navy;
        g.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
        g.EnableHeadersVisualStyles = false;
        return g;
    }

    void ShowTasks()
    {
        SetView("المهام");
        var grid = Grid();
        grid.Columns.Add("Title", "المهمة"); grid.Columns.Add("Dept", "الإدارة");
        grid.Columns.Add("Priority", "الأولوية"); grid.Columns.Add("Status", "الحالة"); grid.Columns.Add("Created", "اتعملت");
        foreach (var t in data.Tasks) grid.Rows.Add(t.Title, t.Department, t.Priority, t.Status, t.Created);

        var bar = new Panel { Dock = DockStyle.Bottom, Height = 112, BackColor = Surface, Padding = new Padding(12) };
        var txt = new TextBox { Width = 420, Height = 36, Font = new Font("Segoe UI", 11), PlaceholderText = "اكتب مهمة جديدة...", RightToLeft = RightToLeft.Yes };
        var dept = new ComboBox { Width = 240, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 11) };
        dept.Items.AddRange(data.Departments.Select(d => d.Name).Cast<object>().ToArray());
        if (dept.Items.Count > 0) dept.SelectedIndex = 0;
        var add = Btn("إضافة مهمة"); add.Width = 140;
        add.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(txt.Text)) return;
            data.Tasks.Insert(0, new WorkTask { Title = txt.Text.Trim(), Department = dept.Text });
            SaveData(); ShowTasks();
        };
        var done = Btn("إنهاء المحددة", Navy); done.Width = 150;
        done.Click += (_, _) =>
        {
            if (grid.CurrentRow == null) return;
            int i = grid.CurrentRow.Index;
            if (i >= 0 && i < data.Tasks.Count) { data.Tasks[i].Status = "منتهية"; SaveData(); ShowTasks(); }
        };
        txt.Location = new Point(560, 14); dept.Location = new Point(300, 14);
        add.Location = new Point(140, 12); done.Location = new Point(560, 60);
        bar.Controls.AddRange(new Control[] { txt, dept, add, done });
        content.Controls.Add(grid);
        content.Controls.Add(bar);
    }

    void ShowApprovals()
    {
        SetView("الموافقات — مفيش تنفيذ من غير موافقتك");
        var grid = Grid();
        grid.Columns.Add("Title", "الطلب"); grid.Columns.Add("Dept", "الإدارة");
        grid.Columns.Add("Details", "التفاصيل"); grid.Columns.Add("Status", "الحالة"); grid.Columns.Add("Created", "اتعمل");
        foreach (var a in data.Approvals) grid.Rows.Add(a.Title, a.Department, a.Details, a.Status, a.Created);

        var bar = new Panel { Dock = DockStyle.Bottom, Height = 64, BackColor = Surface, Padding = new Padding(12) };
        var ok = Btn("موافقة"); ok.Width = 140;
        var no = Btn("رفض", Color.FromArgb(178, 44, 44)); no.Width = 140;
        ok.Click += (_, _) => Decide(grid, "تمت الموافقة");
        no.Click += (_, _) => Decide(grid, "مرفوضة");
        ok.Location = new Point(820, 12); no.Location = new Point(660, 12);
        bar.Controls.AddRange(new Control[] { ok, no });
        content.Controls.Add(grid);
        content.Controls.Add(bar);
    }

    async void Decide(DataGridView grid, string status)
    {
        if (grid.CurrentRow == null) return;
        int i = grid.CurrentRow.Index;
        if (i < 0 || i >= data.Approvals.Count) return;
        var a = data.Approvals[i];
        a.Status = status; SaveData();
        if (status == "تمت الموافقة" && !string.IsNullOrWhiteSpace(a.ActionType))
        {
            try { await ExecuteApprovedActionAsync(a); MessageBox.Show("اتنفذ الفعل المعتمد واتسجل في آخر حركة."); }
            catch (Exception ex) { MessageBox.Show("الموافقة اتسجلت بس التنفيذ فشل: " + ex.Message); }
        }
        else LogActivity(a.Department, $"قرار موافقة: {a.Title} ← {status}");
        ShowApprovals();
    }

    string BuildReport() => BuildReportText(data);

    public static string BuildReportText(AppData data)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"التقرير الصباحي — {data.CompanyName} — {DateTime.Now:yyyy-MM-dd}");
        sb.AppendLine(new string('=', 48));
        foreach (var d in data.Departments)
        {
            int open = data.Tasks.Count(t => t.Department == d.Name && (t.Status == "جاي" || t.Status == "شغال" || t.Status == "مستني موافقتك"));
            int waiting = data.Approvals.Count(a => a.Department == d.Name && a.Status == "منتظرة موافقة");
            sb.AppendLine($"• {d.Name} ({d.Agent}): الحالة {d.Status}، مهام مفتوحة {open}، موافقات منتظرة {waiting}. المؤشر: {d.Kpi}");
        }
        sb.AppendLine();
        sb.AppendLine("أهم المهام المفتوحة:");
        foreach (var t in data.Tasks.Where(t => (t.Status == "جاي" || t.Status == "شغال" || t.Status == "مستني موافقتك")).Take(10))
            sb.AppendLine($"- [{t.Priority}] {t.Title} — {t.Department}");
        sb.AppendLine();
        sb.AppendLine("قرارات منتظرة موافقتك:");
        var waitingApprovals = data.Approvals.Where(a => a.Status == "منتظرة موافقة").ToList();
        if (waitingApprovals.Count == 0) sb.AppendLine("- مفيش قرارات منتظرة.");
        foreach (var a in waitingApprovals) sb.AppendLine($"- {a.Title} — {a.Department}: {a.Details}");
        return sb.ToString();
    }

    void ShowReport()
    {
        SetView("التقرير الصباحي");
        var box = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
            Font = new Font("Segoe UI", 11), RightToLeft = RightToLeft.Yes, Text = BuildReport(), BackColor = Surface
        };
        var bar = new Panel { Dock = DockStyle.Bottom, Height = 64, BackColor = Surface, Padding = new Padding(12) };
        var copy = Btn("نسخ التقرير"); copy.Width = 150;
        copy.Click += (_, _) => { Clipboard.SetText(box.Text); MessageBox.Show("اتنسخ التقرير."); };
        var save = Btn("حفظ كملف نصي", Navy); save.Width = 170;
        save.Click += (_, _) =>
        {
            string path = Path.Combine(dataDir, $"report-{DateTime.Now:yyyy-MM-dd}.txt");
            File.WriteAllText(path, box.Text, Encoding.UTF8);
            MessageBox.Show("اتحفظ في:\n" + path);
        };
        copy.Location = new Point(820, 12); save.Location = new Point(630, 12);
        bar.Controls.AddRange(new Control[] { copy, save });
        content.Controls.Add(box);
        content.Controls.Add(bar);
    }

    void ShowAgents()
    {
        SetView("الوكلاء وتعليماتهم — جاهزة للتركيب في OpenBot");
        var list = new ListBox { Dock = DockStyle.Right, Width = 280, Font = new Font("Segoe UI", 11), RightToLeft = RightToLeft.Yes };
        foreach (var d in data.Departments) list.Items.Add($"{d.Name} — {d.Agent}");
        var box = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical,
            Font = new Font("Segoe UI", 11), RightToLeft = RightToLeft.Yes, BackColor = Surface
        };
        list.SelectedIndexChanged += (_, _) =>
        {
            if (list.SelectedIndex >= 0) box.Text = data.Departments[list.SelectedIndex].Instructions;
        };
        if (list.Items.Count > 0) list.SelectedIndex = 0;

        var bar = new Panel { Dock = DockStyle.Bottom, Height = 64, BackColor = Surface, Padding = new Padding(12) };
        var saveBtn = Btn("حفظ التعليمات"); saveBtn.Width = 160;
        saveBtn.Click += (_, _) =>
        {
            if (list.SelectedIndex < 0) return;
            data.Departments[list.SelectedIndex].Instructions = box.Text;
            SaveData(); MessageBox.Show("اتحفظت التعليمات.");
        };
        var export = Btn("تصدير ملفات الوكلاء", Navy); export.Width = 200;
        export.Click += (_, _) =>
        {
            string dir = Path.Combine(dataDir, "agents");
            Directory.CreateDirectory(dir);
            foreach (var d in data.Departments)
                File.WriteAllText(Path.Combine(dir, d.Agent + ".md"),
                    $"# {d.Agent} — {d.Name}\n\nالدور: {d.Role}\nالمؤشر: {d.Kpi}\n\n## التعليمات\n{d.Instructions}\n", Encoding.UTF8);
            MessageBox.Show("اتصدّرت ملفات الوكلاء في:\n" + dir);
        };
        saveBtn.Location = new Point(820, 12); export.Location = new Point(600, 12);
        bar.Controls.AddRange(new Control[] { saveBtn, export });
        content.Controls.Add(box);
        content.Controls.Add(list);
        content.Controls.Add(bar);
    }

    static string ProviderBaseUrl(string provider) => provider switch
    {
        "Gemini" => "https://generativelanguage.googleapis.com/v1beta/openai",
        "OpenAI" => "https://api.openai.com/v1",
        _ => "https://api.groq.com/openai/v1",
    };

    static string ProviderDefaultModel(string provider) => provider switch
    {
        "Gemini" => "gemini-2.5-flash",
        "OpenAI" => "gpt-4o-mini",
        "Claude API" => "claude-sonnet-4-5",
        "Codex CLI" => "افتراضي الحساب",
        "Claude Code CLI" => "افتراضي الحساب",
        _ => "openai/gpt-oss-120b",
    };

    string LoadApiKey()
    {
        if (string.IsNullOrWhiteSpace(data.AiKeyProtected)) return "";
        try
        {
            byte[] plain = ProtectedData.Unprotect(
                Convert.FromBase64String(data.AiKeyProtected), null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(plain);
        }
        catch { return ""; }
    }

    void SaveApiKey(string key)
    {
        if (string.IsNullOrWhiteSpace(key)) { data.AiKeyProtected = ""; SaveData(); return; }
        byte[] cipher = ProtectedData.Protect(
            Encoding.UTF8.GetBytes(key.Trim()), null, DataProtectionScope.CurrentUser);
        data.AiKeyProtected = Convert.ToBase64String(cipher);
        SaveData();
    }

    void ShowAgentChat()
    {
        SetView("تشغيل وكيل AI — محرك الوكلاء (MVP-1)");
        var panel = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Padding = new Padding(20), AutoScroll = true };

        var deptLbl = Lbl("الإدارة / الوكيل", 11, true); deptLbl.SetBounds(700, 8, 240, 30);
        var dept = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 11) };
        dept.SetBounds(420, 8, 270, 34);
        dept.Items.AddRange(data.Departments.Select(d => $"{d.Name} — {d.Agent}").Cast<object>().ToArray());
        if (dept.Items.Count > 0) dept.SelectedIndex = 0;

        var provLbl = Lbl("المزوّد", 11, true); provLbl.SetBounds(280, 8, 120, 30);
        var provider = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 11) };
        provider.SetBounds(150, 8, 120, 34);
        provider.Items.AddRange(new object[] { "Groq", "Gemini", "OpenAI", "Claude API", "Codex CLI", "Claude Code CLI" });
        provider.SelectedItem = provider.Items.Contains(data.AiProvider) ? data.AiProvider : "Groq";

        var modelLbl = Lbl("الموديل (قابل للتعديل)", 11, true); modelLbl.SetBounds(700, 56, 240, 30);
        var model = new TextBox { Text = data.AiModel, Font = new Font("Segoe UI", 11) };
        model.SetBounds(420, 56, 270, 34);

        var keyLbl = Lbl("مفتاح API (يتحفظ مشفّر على جهازك)", 11, true); keyLbl.SetBounds(150, 56, 260, 30);
        var key = new TextBox { Font = new Font("Segoe UI", 11), UseSystemPasswordChar = true };
        key.SetBounds(20, 88, 390, 34);
        string savedKey = LoadProviderKey(provider.Text);
        if (!string.IsNullOrEmpty(savedKey)) key.Text = savedKey;

        provider.SelectedIndexChanged += (_, _) =>
        {
            key.Text = LoadProviderKey(provider.Text);
            key.Enabled = !provider.Text.EndsWith("CLI");
            if (provider.Text.EndsWith("CLI"))
            {
                string cli = provider.Text.StartsWith("Codex") ? "codex" : "claude";
                keyLbl.Text = FindInPath(cli) != null
                    ? $"✔ {provider.Text} موجود — بيشتغل بحسابك المحلي"
                    : $"✖ {provider.Text} مش في PATH — ثبّته وسجّل دخول";
            }
            // Only swap the model if it is still a known default, never overwrite a custom one.
            string[] defaults = { "openai/gpt-oss-120b", "gemini-2.5-flash", "gpt-4o-mini", "claude-sonnet-4-5", "افتراضي الحساب", "" };
            if (defaults.Contains(model.Text.Trim()))
                model.Text = ProviderDefaultModel(provider.Text);
        };

        var promptLbl = Lbl("المهمة / الرسالة للوكيل", 11, true); promptLbl.SetBounds(700, 130, 240, 30);
        var prompt = new TextBox
        {
            Multiline = true, ScrollBars = ScrollBars.Vertical, RightToLeft = RightToLeft.Yes,
            Font = new Font("Segoe UI", 11), BackColor = Bg
        };
        prompt.SetBounds(20, 164, 920, 110);

        var outputLbl = Lbl("رد الوكيل", 11, true); outputLbl.SetBounds(700, 330, 240, 30);
        var output = new TextBox
        {
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, RightToLeft = RightToLeft.Yes,
            Font = new Font("Segoe UI", 11), BackColor = Surface,
            Text = "اختار الإدارة واكتب المهمة واضغط «تشغيل الوكيل». الوكيل بيشتغل بتعليمات إدارته، وأي صرف أو إرسال لعميل أو نشر لسه محتاج موافقتك من صفحة الموافقات."
        };
        output.SetBounds(20, 364, 920, 190);

        var mcpCheck = new CheckBox
        {
            Text = "تفعيل أدوات MCP للوكيل (Groq/OpenAI)",
            Checked = data.McpToolsEnabled, RightToLeft = RightToLeft.Yes,
            Font = new Font("Segoe UI", 11), ForeColor = Bone
        };
        mcpCheck.SetBounds(20, 288, 340, 30);
        var send = Btn("تشغيل الوكيل"); send.Width = 170; send.Location = new Point(770, 284);
        var reportBtn = Btn("تقرير صباحي بالذكاء", Navy); reportBtn.Width = 210; reportBtn.Location = new Point(545, 284);
        reportBtn.Click += (_, _) =>
        {
            if (dept.Items.Count > 0) dept.SelectedIndex = 0;
            prompt.Text = "ده تقرير الشركة الصباحي من بيانات التطبيق. لخّصه في نقاط قصيرة، وطلّع أهم 3 قرارات محتاجة موافقة صاحب الشركة، من غير ما تخترع أرقام مش موجودة:\n\n" + BuildReport();
        };

        send.Click += async (_, _) =>
        {
            if (dept.SelectedIndex < 0) return;
            bool isCli = provider.Text.EndsWith("CLI");
            if (!isCli && string.IsNullOrWhiteSpace(key.Text))
            {
                MessageBox.Show("حط مفتاح API للمزوّد المختار الأول. المفتاح بيتحفظ مشفّر على جهازك بس، ومش بيتبعت لأي حد غير المزوّد نفسه.");
                return;
            }
            if (string.IsNullOrWhiteSpace(prompt.Text)) { MessageBox.Show("اكتب المهمة الأول."); return; }
            data.AiProvider = provider.Text;
            data.AiModel = model.Text.Trim();
            data.McpToolsEnabled = mcpCheck.Checked;
            SaveProviderKey(provider.Text, key.Text);
            var d = data.Departments[dept.SelectedIndex];
            send.Enabled = false; send.Text = "الوكيل شغال...";
            output.Text = "جاري التشغيل...";
            try
            {
                string reply = await RunAgentUnifiedAsync(provider.Text, model.Text.Trim(), key.Text.Trim(), d, prompt.Text.Trim(),
                    mcpCheck.Checked, log => output.AppendText(log + "\r\n"));
                output.Text = reply;
                d.Status = "اشتغل " + DateTime.Now.ToString("HH:mm");
                SaveData();
            }
            catch (Exception ex)
            {
                output.Text = "الوكيل ما اشتغلش:\n" + ex.Message +
                    "\n\nاتأكد من المفتاح والموديل والنت، وحاول تاني. مفيش حاجة اتنفذت.";
            }
            finally { send.Enabled = true; send.Text = "تشغيل الوكيل"; }
        };

        panel.Controls.AddRange(new Control[]
        {
            deptLbl, dept, provLbl, provider, modelLbl, model, keyLbl, key,
            promptLbl, prompt, mcpCheck, send, reportBtn, outputLbl, output
        });
        content.Controls.Add(panel);
    }

    async Task<string> RunAgentAsync(string provider, string model, string apiKey, Department d, string prompt,
        bool useMcpTools = false, Action<string>? log = null)
    {
        using var http = new HttpClient();
        http.Timeout = TimeSpan.FromSeconds(180);
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey);

        var clients = new List<McpClient>();
        var toolMap = new Dictionary<string, (McpClient client, string toolName)>();
        var toolsArray = new JsonArray();
        try
        {
            if (useMcpTools && provider == "Gemini")
                log?.Invoke("⚠ أدوات MCP مش مفعّلة مع Gemini في النسخة دي — الوكيل هيشتغل نصيًا بس. فعّلها مع Groq أو OpenAI.");
            else if (useMcpTools)
            {
                foreach (var cfg in data.McpServers.Where(m => m.Enabled))
                {
                    var client = new McpClient(cfg);
                    try
                    {
                        log?.Invoke($"🔌 بيتصل بسيرفر MCP «{cfg.Name}»...");
                        await client.ConnectAsync();
                        clients.Add(client);
                        foreach (var tool in client.Tools)
                        {
                            string fn = SanitizeFunctionName(cfg.Name + "__" + tool.Name);
                            if (toolMap.ContainsKey(fn)) continue;
                            toolMap[fn] = (client, tool.Name);
                            JsonNode? schema;
                            try { schema = JsonNode.Parse(tool.InputSchemaJson); }
                            catch { schema = new JsonObject { ["type"] = "object", ["properties"] = new JsonObject() }; }
                            toolsArray.Add(new JsonObject
                            {
                                ["type"] = "function",
                                ["function"] = new JsonObject
                                {
                                    ["name"] = fn,
                                    ["description"] = tool.Description,
                                    ["parameters"] = schema
                                }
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
                if (toolsArray.Count == 0)
                    log?.Invoke("⚠ مفيش أدوات MCP متاحة — الوكيل هيكمل من غير أدوات. ضيف سيرفر من صفحة MCP.");
            }

            var messages = new JsonArray
            {
                new JsonObject
                {
                    ["role"] = "system",
                    ["content"] = d.Instructions +
                        "\n\nقواعد ثابتة: رد بالعربية. ما تخترعش أرقام أو أسعار. أي صرف إعلانات أو إرسال لعميل أو نشر أو تغيير سعر محتاج موافقة بشرية صريحة قبل التنفيذ — اقترح بس." +
                        (toolsArray.Count > 0 ? "\nعندك أدوات MCP متاحة، استخدمها لما تحتاج بيانات أو تنفيذ فعلي." : "")
                },
                new JsonObject { ["role"] = "user", ["content"] = prompt }
            };

            const int maxSteps = 6;
            for (int step = 0; step <= maxSteps; step++)
            {
                var payload = new JsonObject { ["model"] = model, ["messages"] = messages.DeepClone() };
                if (toolsArray.Count > 0)
                {
                    payload["tools"] = toolsArray.DeepClone();
                    payload["tool_choice"] = "auto";
                }
                using var req = new StringContent(payload.ToJsonString(), Encoding.UTF8, "application/json");
                using var resp = await http.PostAsync(ProviderBaseUrl(provider) + "/chat/completions", req);
                string text = await resp.Content.ReadAsStringAsync();
                if (!resp.IsSuccessStatusCode)
                    throw new Exception($"المزوّد {provider} رد بـ {(int)resp.StatusCode}: " +
                        (text.Length > 400 ? text[..400] : text));
                var doc = JsonNode.Parse(text) as JsonObject;
                var message = doc?["choices"]?[0]?["message"] as JsonObject
                    ?? throw new Exception("المزوّد رد بشكل غير متوقع.");
                var toolCalls = message["tool_calls"] as JsonArray;
                if (toolCalls == null || toolCalls.Count == 0)
                {
                    string reply = message["content"]?.GetValue<string>() ?? "";
                    if (string.IsNullOrWhiteSpace(reply)) throw new Exception("المزوّد رد من غير محتوى.");
                    return reply;
                }
                if (step == maxSteps)
                    return "الوكيل وصل لحد خطوات الأدوات (" + maxSteps + ") من غير رد نهائي. راجع سجل استدعاءات الأدوات فوق.";
                messages.Add(message.DeepClone());
                foreach (var call in toolCalls.OfType<JsonObject>())
                {
                    string callId = call["id"]?.GetValue<string>() ?? "";
                    string fn = call["function"]?["name"]?.GetValue<string>() ?? "";
                    string argsJson = call["function"]?["arguments"]?.GetValue<string>() ?? "{}";
                    string resultText;
                    if (!toolMap.TryGetValue(fn, out var target))
                    {
                        resultText = $"أداة غير معروفة: {fn}";
                        log?.Invoke($"🛠 {fn} ← {resultText}");
                    }
                    else
                    {
                        log?.Invoke($"🛠 استدعاء أداة {target.client.ServerName}/{target.toolName} بوسائط: {Truncate(argsJson, 300)}");
                        try
                        {
                            var argsObj = JsonNode.Parse(string.IsNullOrWhiteSpace(argsJson) ? "{}" : argsJson) as JsonObject
                                ?? new JsonObject();
                            resultText = await target.client.CallToolAsync(target.toolName, argsObj);
                            log?.Invoke($"✔ نتيجة {target.toolName}: {Truncate(resultText, 500)}");
                        }
                        catch (Exception ex)
                        {
                            resultText = "خطأ في تنفيذ الأداة: " + ex.Message;
                            log?.Invoke($"✖ {resultText}");
                        }
                    }
                    messages.Add(new JsonObject
                    {
                        ["role"] = "tool",
                        ["tool_call_id"] = callId,
                        ["content"] = Truncate(resultText, 8000)
                    });
                }
            }
            return "";
        }
        finally
        {
            foreach (var c in clients) c.Dispose();
        }
    }

    static string SanitizeFunctionName(string name)
    {
        var sb = new StringBuilder();
        foreach (char ch in name)
            sb.Append(char.IsLetterOrDigit(ch) || ch == '_' || ch == '-' ? ch : '_');
        string result = sb.ToString();
        return result.Length > 64 ? result[..64] : result;
    }

    static string Truncate(string text, int max) =>
        text.Length <= max ? text : text[..max] + "...";

    void ShowMcp()
    {
        SetView("MCP — سيرفرات أدوات للوكلاء + سيرفر الشركة");
        var panel = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Padding = new Padding(20), AutoScroll = true };

        var listLbl = Lbl("سيرفرات MCP المحفوظة", 11, true); listLbl.SetBounds(700, 8, 240, 30);
        var list = new ListBox { Font = new Font("Segoe UI", 11), RightToLeft = RightToLeft.Yes };
        list.SetBounds(640, 42, 300, 150);
        void RefreshList()
        {
            list.Items.Clear();
            foreach (var m in data.McpServers)
                list.Items.Add((m.Enabled ? "✔ " : "✖ ") + m.Name);
        }
        RefreshList();

        var nameLbl = Lbl("الاسم", 11, true); nameLbl.SetBounds(480, 8, 140, 30);
        var name = new TextBox { Font = new Font("Segoe UI", 11) }; name.SetBounds(300, 8, 170, 34);
        var cmdLbl = Lbl("أمر التشغيل", 11, true); cmdLbl.SetBounds(480, 52, 140, 30);
        var cmd = new TextBox { Font = new Font("Segoe UI", 11), PlaceholderText = "مثال: npx.cmd" };
        cmd.SetBounds(20, 52, 450, 34);
        var argsLbl = Lbl("الوسائط", 11, true); argsLbl.SetBounds(480, 96, 140, 30);
        var args = new TextBox { Font = new Font("Segoe UI", 11), PlaceholderText = "مثال: -y @modelcontextprotocol/server-filesystem C:\\data" };
        args.SetBounds(20, 96, 450, 34);
        var enabled = new CheckBox
        {
            Text = "مفعّل للوكلاء", Checked = true, RightToLeft = RightToLeft.Yes,
            Font = new Font("Segoe UI", 11), ForeColor = Bone
        };
        enabled.SetBounds(480, 140, 140, 30);

        list.SelectedIndexChanged += (_, _) =>
        {
            if (list.SelectedIndex < 0 || list.SelectedIndex >= data.McpServers.Count) return;
            var m = data.McpServers[list.SelectedIndex];
            name.Text = m.Name; cmd.Text = m.Command; args.Text = m.Args; enabled.Checked = m.Enabled;
        };

        var saveBtn = Btn("حفظ السيرفر"); saveBtn.Width = 140; saveBtn.Location = new Point(330, 140);
        saveBtn.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(name.Text) || string.IsNullOrWhiteSpace(cmd.Text))
            { MessageBox.Show("الاسم وأمر التشغيل مطلوبين."); return; }
            var cfg = new McpServerConfig
            {
                Name = name.Text.Trim(), Command = cmd.Text.Trim(),
                Args = args.Text.Trim(), Enabled = enabled.Checked
            };
            int existing = data.McpServers.FindIndex(m => m.Name == cfg.Name);
            if (existing >= 0) data.McpServers[existing] = cfg;
            else data.McpServers.Add(cfg);
            SaveData(); RefreshList();
            MessageBox.Show("اتحفظ سيرفر MCP «" + cfg.Name + "».");
        };
        var delBtn = Btn("حذف", Color.FromArgb(178, 44, 44)); delBtn.Width = 100; delBtn.Location = new Point(215, 140);
        delBtn.Click += (_, _) =>
        {
            if (list.SelectedIndex < 0 || list.SelectedIndex >= data.McpServers.Count) return;
            data.McpServers.RemoveAt(list.SelectedIndex);
            SaveData(); RefreshList();
        };

        var toolsLbl = Lbl("أدوات السيرفر المتصل", 11, true); toolsLbl.SetBounds(700, 202, 240, 30);
        var tools = new ListBox { Font = new Font("Segoe UI", 11) };
        tools.SetBounds(640, 236, 300, 150);

        var outputLbl = Lbl("النتيجة / السجل", 11, true); outputLbl.SetBounds(300, 202, 320, 30);
        var output = new TextBox
        {
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, RightToLeft = RightToLeft.Yes,
            Font = new Font("Segoe UI", 11), BackColor = Bg,
            Text = "ضيف سيرفر MCP واضغط «اتصال واختبار» عشان تشوف أدواته، أو انسخ إعداد سيرفر الشركة تحت عشان تربطه بـ Claude Code أو OpenBot."
        };
        output.SetBounds(20, 236, 600, 150);

        var connectBtn = Btn("اتصال واختبار", Navy); connectBtn.Width = 160; connectBtn.Location = new Point(20, 140);
        connectBtn.Click += async (_, _) =>
        {
            if (list.SelectedIndex < 0 || list.SelectedIndex >= data.McpServers.Count)
            { MessageBox.Show("اختار سيرفر من القائمة الأول (واحفظه لو جديد)."); return; }
            var cfg = data.McpServers[list.SelectedIndex];
            connectBtn.Enabled = false; connectBtn.Text = "بيتصل...";
            output.Text = $"بيتصل بـ «{cfg.Name}» ({cfg.Command} {cfg.Args})...";
            try
            {
                mcpTestClient?.Dispose();
                mcpTestClient = new McpClient(cfg);
                await mcpTestClient.ConnectAsync();
                mcpTestTools = mcpTestClient.Tools;
                tools.Items.Clear();
                foreach (var t in mcpTestTools) tools.Items.Add(t.Name);
                output.Text = $"✔ اتصل بـ «{cfg.Name}» — {mcpTestTools.Count} أداة:\r\n" +
                    string.Join("\r\n", mcpTestTools.Select(t => $"• {t.Name}: {t.Description}"));
            }
            catch (Exception ex)
            {
                output.Text = "الاتصال فشل:\r\n" + ex.Message +
                    "\r\n\r\nاتأكد إن الأمر شغال على جهازك (على ويندوز جرّب npx.cmd بدل npx) وإن الوسائط صح.";
                mcpTestClient?.Dispose(); mcpTestClient = null; mcpTestTools = new();
                tools.Items.Clear();
            }
            finally { connectBtn.Enabled = true; connectBtn.Text = "اتصال واختبار"; }
        };

        var callArgsLbl = Lbl("وسائط الأداة (JSON)", 11, true); callArgsLbl.SetBounds(300, 396, 320, 30);
        var callArgs = new TextBox { Text = "{}", Font = new Font("Consolas", 11) };
        callArgs.SetBounds(20, 430, 600, 34);
        var callBtn = Btn("استدعاء الأداة المختارة"); callBtn.Width = 210; callBtn.Location = new Point(730, 396);
        callBtn.Click += async (_, _) =>
        {
            if (mcpTestClient == null || tools.SelectedIndex < 0 || tools.SelectedIndex >= mcpTestTools.Count)
            { MessageBox.Show("اتصل بسيرفر واختار أداة الأول."); return; }
            JsonObject argsObj;
            try { argsObj = JsonNode.Parse(callArgs.Text) as JsonObject ?? new JsonObject(); }
            catch { MessageBox.Show("الوسائط مش JSON صح. مثال: {\"path\": \"C:\\\\data\"}"); return; }
            var tool = mcpTestTools[tools.SelectedIndex];
            callBtn.Enabled = false;
            output.Text = $"بيستدعي {tool.Name}...";
            try
            {
                string result = await mcpTestClient.CallToolAsync(tool.Name, argsObj);
                output.Text = $"✔ {tool.Name}:\r\n{result}";
            }
            catch (Exception ex) { output.Text = "الاستدعاء فشل:\r\n" + ex.Message; }
            finally { callBtn.Enabled = true; }
        };

        var copyCfg = Btn("نسخ إعداد سيرفر الشركة (JSON)", Navy); copyCfg.Width = 290; copyCfg.Location = new Point(650, 474);
        copyCfg.Click += (_, _) =>
        {
            string exe = Environment.ProcessPath ?? Application.ExecutablePath;
            var cfgJson = new JsonObject
            {
                ["mcpServers"] = new JsonObject
                {
                    ["virtual-company"] = new JsonObject
                    {
                        ["command"] = exe,
                        ["args"] = new JsonArray { "--mcp-server" }
                    }
                }
            };
            Clipboard.SetText(cfgJson.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            MessageBox.Show("اتنسخ الإعداد. الصقه في إعدادات MCP بتاعة Claude Code أو OpenBot، وهيشوفوا أدوات الشركة: list_departments, list_tasks, add_task, list_approvals, request_approval, morning_report.");
        };

        var note = Lbl("سيرفر الشركة: نفس ملف البرنامج بيشتغل كسيرفر MCP لما يتنادى بـ --mcp-server، وبيقرأ ويكتب نفس بيانات VirtualCompanyData. وأدوات السيرفرات اللي تضيفها هنا يقدر الوكيل يستخدمها من صفحة «تشغيل وكيل AI» لما تفعّل خيار أدوات MCP.", 10, false, Muted);
        note.SetBounds(20, 474, 610, 80);

        panel.Controls.AddRange(new Control[]
        {
            listLbl, list, nameLbl, name, cmdLbl, cmd, argsLbl, args, enabled,
            saveBtn, delBtn, connectBtn, toolsLbl, tools, outputLbl, output,
            callArgsLbl, callArgs, callBtn, copyCfg, note
        });
        content.Controls.Add(panel);
    }

    void ShowSettings()
    {
        SetView("الإعدادات والربط بأنظمة الشركة الحقيقية");
        var panel = new Panel { Dock = DockStyle.Fill, BackColor = Surface, Padding = new Padding(24), AutoScroll = true };
        int y = 10;
        TextBox Field(string label, string value)
        {
            var l = Lbl(label, 11, true); l.SetBounds(620, y, 320, 30); panel.Controls.Add(l);
            var t = new TextBox { Text = value, Font = new Font("Segoe UI", 11) };
            t.SetBounds(60, y, 540, 34); panel.Controls.Add(t);
            y += 52; return t;
        }
        var company = Field("اسم الشركة", data.CompanyName);
        var openBot = Field("مسار OpenBot على الجهاز (اختياري)", data.OpenBotPath);
        var urls = new List<(Department d, TextBox t)>();
        foreach (var d in data.Departments.Where(d => !string.IsNullOrWhiteSpace(d.SystemUrl)))
            urls.Add((d, Field("رابط نظام: " + d.Name, d.SystemUrl)));

        var saveBtn = Btn("حفظ الإعدادات"); saveBtn.Width = 170; saveBtn.Location = new Point(770, y + 8);
        saveBtn.Click += (_, _) =>
        {
            data.CompanyName = company.Text.Trim();
            data.OpenBotPath = openBot.Text.Trim();
            foreach (var (d, t) in urls) d.SystemUrl = t.Text.Trim();
            SaveData(); MessageBox.Show("اتحفظت الإعدادات.");
        };
        panel.Controls.Add(saveBtn);
        var updateBtn = Btn("التحقق من التحديثات", Navy); updateBtn.Width = 200; updateBtn.Location = new Point(550, y + 8);
        updateBtn.Click += async (_, _) => await CheckForUpdatesAsync(manual: true);
        panel.Controls.Add(updateBtn);

        var note = Lbl("ملحوظة: التطبيق ده هو مقر إدارة الشركة الافتراضية على ويندوز — الإدارات والمهام والموافقات والتقارير وتعليمات الوكلاء، وبياناته بتتحفظ في مجلد VirtualCompanyData جنب ملف البرنامج. المزوّدون: Groq وGemini وOpenAI وClaude API بمفاتيح مشفّرة على جهازك، وCodex CLI وClaude Code CLI من حساباتك المحلية لو مثبتين. ملحوظة Muse: مفيش API أو MCP endpoint لربط Muse الشخصي كمزوّد جوه التطبيق، فمش هنوعد بكده — لكن التطبيق نفسه MCP server (--mcp-server) وأي عميل MCP يقدر يتصل بيه ويشوف أدوات الشركة.", 10, false, Muted);
        note.SetBounds(60, y + 64, 880, 90);
        panel.Controls.Add(note);
        content.Controls.Add(panel);
    }

    async Task CheckForUpdatesAsync(bool manual)
    {
        try
        {
            using var http = new HttpClient();
            http.DefaultRequestHeaders.UserAgent.ParseAdd("Nexus");
            http.Timeout = TimeSpan.FromSeconds(20);
            string json = await http.GetStringAsync($"https://api.github.com/repos/{GitHubRepo}/releases/latest");
            using var doc = JsonDocument.Parse(json);
            string tag = doc.RootElement.GetProperty("tag_name").GetString() ?? "";
            string latest = tag.TrimStart('v', 'V');
            if (!IsNewer(latest, AppVersion))
            {
                if (manual) MessageBox.Show($"إنت على أحدث نسخة v{AppVersion}.");
                return;
            }
            string? url = null;
            foreach (var asset in doc.RootElement.GetProperty("assets").EnumerateArray())
            {
                string name = asset.GetProperty("name").GetString() ?? "";
                if (name.Equals("VirtualCompanyHQ.exe", StringComparison.OrdinalIgnoreCase))
                    url = asset.GetProperty("browser_download_url").GetString();
            }
            if (url == null) { if (manual) MessageBox.Show("فيه نسخة جديدة بس ملف التحديث مش موجود في الإصدار."); return; }
            var answer = MessageBox.Show(
                $"فيه تحديث جديد v{latest} (نسختك v{AppVersion}).\nينزّل ويتثبّت دلوقتي؟ البرنامج هيقفل ويفتح تاني لوحده.",
                "تحديث متاح", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
            if (answer != DialogResult.Yes) return;

            string tempExe = Path.Combine(Path.GetTempPath(), "VirtualCompanyHQ-update.exe");
            using (var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead))
            {
                resp.EnsureSuccessStatusCode();
                await using var fs = File.Create(tempExe);
                await resp.Content.CopyToAsync(fs);
            }
            string currentExe = Environment.ProcessPath ?? Application.ExecutablePath;
            string bat = Path.Combine(Path.GetTempPath(), "virtual-company-update.bat");
            File.WriteAllText(bat,
                "@echo off\r\n" +
                "timeout /t 2 /nobreak >nul\r\n" +
                $"copy /y \"{tempExe}\" \"{currentExe}\" >nul\r\n" +
                $"start \"\" \"{currentExe}\"\r\n" +
                "del \"%~f0\"\r\n", Encoding.ASCII);
            Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"{bat}\"") { CreateNoWindow = true, UseShellExecute = false });
            Application.Exit();
        }
        catch (Exception ex)
        {
            if (manual) MessageBox.Show("معرفتش أتحقق من التحديثات. اتأكد من النت وحاول تاني.\n" + ex.Message);
        }
    }

    static bool IsNewer(string latest, string current)
    {
        static int[] Parts(string v) => v.Split('.').Select(x => int.TryParse(x, out int n) ? n : 0).ToArray();
        var a = Parts(latest); var b = Parts(current);
        for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
        {
            int x = i < a.Length ? a[i] : 0, y = i < b.Length ? b[i] : 0;
            if (x != y) return x > y;
        }
        return false;
    }
}
