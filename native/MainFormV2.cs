namespace VirtualCompany;

public partial class MainForm
{
    BuildingView? building;
    Label? kpiLabel;
    ListBox? activityList;
    Panel? agentPanel;
    Department? selectedDept;

    void RefreshHeaderKpis()
    {
        if (kpiLabel == null || kpiLabel.IsDisposed) return;
        int open = data.Tasks.Count(t => t.Status != "خلص");
        int waiting = data.Approvals.Count(a => a.Status == "منتظرة موافقة");
        int running = data.Tasks.Count(t => t.Status == "شغال");
        kpiLabel.Text = $"{data.CompanyName} · {DateTime.Now:dddd d MMMM HH:mm} · مهام مفتوحة {open} · شغالة {running} · موافقات منتظرة {waiting} · حد الصرف اليومي {data.DailySpendLimit}";
    }

    void RefreshBuilding()
    {
        if (building != null && !building.IsDisposed) building.RefreshRooms(data);
    }

    void RefreshActivityPanel()
    {
        if (activityList == null || activityList.IsDisposed) return;
        activityList.Items.Clear();
        foreach (var a in data.ActivityLog.Take(30))
            activityList.Items.Add($"{a.Time} · {a.Department}: {a.Text}");
    }

    Button Capsule(string text, Color bg)
    {
        var b = Btn(text, bg);
        b.Width = Math.Max(110, text.Length * 9 + 30);
        return b;
    }

    void ShowOfficeV2()
    {
        SetView("الشركة الافتراضية — المبنى");
        var root = new Panel { Dock = DockStyle.Fill, BackColor = data.NightMode ? Color.FromArgb(16, 20, 30) : Bg };

        // header capsules
        var bar = new Panel { Dock = DockStyle.Top, Height = 56, BackColor = Color.Transparent, Padding = new Padding(8) };
        kpiLabel = new Label
        {
            Dock = DockStyle.Right, Width = 620, TextAlign = ContentAlignment.MiddleRight,
            Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
            ForeColor = data.NightMode ? Color.White : Navy
        };
        var toggleCompany = Capsule(data.CompanyRunning ? "■ الشركة شغالة — وقّف" : "▶ الشركة واقفة — شغّل",
            data.CompanyRunning ? Color.FromArgb(31, 122, 92) : Color.FromArgb(178, 44, 44));
        toggleCompany.Dock = DockStyle.Left;
        toggleCompany.Click += (_, _) =>
        {
            data.CompanyRunning = !data.CompanyRunning;
            SaveData();
            LogActivity("الإدارة العامة", data.CompanyRunning ? "الشركة اشتغلت" : "الشركة وقفت");
            ShowOfficeV2();
        };
        var nightBtn = Capsule(data.NightMode ? "نهار" : "ليل", Navy);
        nightBtn.Dock = DockStyle.Left;
        nightBtn.Click += (_, _) => { data.NightMode = !data.NightMode; SaveData(); ShowOfficeV2(); };
        var resetBtn = Capsule("إعادة ضبط الكاميرا", Navy2);
        resetBtn.Dock = DockStyle.Left;
        resetBtn.Click += (_, _) => building?.ResetCamera();
        var collapseBtn = Capsule(sidebarCollapsed ? "القائمة »" : "« طي القائمة", Navy2);
        collapseBtn.Dock = DockStyle.Left;
        collapseBtn.Click += (_, _) =>
        {
            sidebarCollapsed = !sidebarCollapsed;
            sidebarPanel.Width = sidebarCollapsed ? 64 : 240;
            foreach (var b in navButtons)
            {
                string full = b.Tag?.ToString() ?? b.Text;
                b.Text = sidebarCollapsed ? full[..1] : full;
                b.TextAlign = sidebarCollapsed ? ContentAlignment.MiddleCenter : ContentAlignment.MiddleRight;
            }
            collapseBtn.Text = sidebarCollapsed ? "القائمة »" : "« طي القائمة";
        };
        bar.Controls.AddRange(new Control[] { kpiLabel, toggleCompany, nightBtn, resetBtn, collapseBtn });

        // activity strip
        var bottom = new Panel { Dock = DockStyle.Bottom, Height = 118, BackColor = Color.Transparent, Padding = new Padding(8) };
        var actTitle = Lbl("آخر حركة في الشركة", 11, true, data.NightMode ? Color.White : Navy);
        actTitle.Dock = DockStyle.Top; actTitle.Height = 26;
        activityList = new ListBox
        {
            Dock = DockStyle.Fill, Font = new Font("Segoe UI", 10), RightToLeft = RightToLeft.Yes,
            BackColor = data.NightMode ? Color.FromArgb(24, 30, 44) : Color.White,
            ForeColor = data.NightMode ? Color.White : Navy, BorderStyle = BorderStyle.FixedSingle
        };
        var hint = Lbl("اسحب بالماوس للتحريك · عجلة الماوس للزووم · دوس على أي موظف أو غرفة تشوف شغله", 9, false,
            data.NightMode ? Color.FromArgb(170, 180, 195) : Muted);
        hint.Dock = DockStyle.Bottom; hint.Height = 22;
        bottom.Controls.AddRange(new Control[] { activityList, actTitle, hint });

        // agent side panel (hidden until a room/agent is clicked)
        agentPanel = new Panel
        {
            Dock = DockStyle.Left, Width = 0, BackColor = Color.White,
            Padding = new Padding(14), AutoScroll = true
        };

        building = new BuildingView { Dock = DockStyle.Fill };
        building.RefreshRooms(data);
        building.RoomClicked += room =>
        {
            if (room.DeptName == null)
            {
                MessageBox.Show(room.Title == "غرفة الاجتماعات"
                    ? "غرفة الاجتماعات: اجمع الوكلاء من صفحة المهام بتعيين مهمة للمدير العام يوزعها عليهم."
                    : "الاستقبال: أول نقطة تواصل — خدمة العملاء والمبيعات في الدور الأرضي.");
                return;
            }
            var d = data.Departments.FirstOrDefault(x => x.Name == room.DeptName);
            if (d != null) ShowAgentPanel(d);
        };
        building.HireClicked += ShowHireDialog;

        root.Controls.Add(building);
        root.Controls.Add(agentPanel);
        root.Controls.Add(bottom);
        root.Controls.Add(bar);
        content.Controls.Add(root);
        RefreshHeaderKpis();
        RefreshActivityPanel();
        if (selectedDept != null) ShowAgentPanel(selectedDept, keepWidth: true);
    }

    void ShowAgentPanel(Department d, bool keepWidth = false)
    {
        if (agentPanel == null || agentPanel.IsDisposed) return;
        selectedDept = d;
        agentPanel.Controls.Clear();
        agentPanel.Width = 350;
        Color deptColor;
        try { deptColor = ColorTranslator.FromHtml(d.ColorHex); } catch { deptColor = Green; }

        var close = Btn("✕", Color.FromArgb(178, 44, 44));
        close.Width = 42; close.Location = new Point(14, 10);
        close.Click += (_, _) => { agentPanel.Width = 0; selectedDept = null; };

        var title = Lbl($"{d.Agent}\n{d.Name}", 14, true, deptColor);
        title.SetBounds(60, 8, 260, 56);
        var info = Lbl($"الحالة: {d.Status} · الموديل: {data.AiProvider} / {data.AiModel}\n{d.Role}\nالمؤشر: {d.Kpi}", 10, false, Muted);
        info.SetBounds(14, 70, 322, 64);

        var tasksLbl = Lbl("مهام الإدارة", 11, true); tasksLbl.SetBounds(14, 140, 322, 26);
        var tasks = new ListBox { Font = new Font("Segoe UI", 10), RightToLeft = RightToLeft.Yes };
        tasks.SetBounds(14, 168, 322, 110);
        var deptTasks = data.Tasks.Where(t => t.Department == d.Name).ToList();
        foreach (var t in deptTasks) tasks.Items.Add($"[{t.Status}] {t.Title}");
        if (deptTasks.Count == 0) tasks.Items.Add("مفيش مهام.");

        var memLbl = Lbl($"الذاكرة ({d.Memory.Count})", 11, true); memLbl.SetBounds(14, 284, 322, 26);
        var memory = new TextBox
        {
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, RightToLeft = RightToLeft.Yes,
            Font = new Font("Segoe UI", 10), BackColor = Bg,
            Text = d.Memory.Count == 0 ? "لسه مفيش ذاكرة محفوظة." : string.Join("\r\n", d.Memory.Select(m => "• " + m))
        };
        memory.SetBounds(14, 312, 322, 80);

        var chatLbl = Lbl($"محادثة مع {d.Agent}", 11, true); chatLbl.SetBounds(14, 398, 322, 26);
        var chatOut = new TextBox
        {
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, RightToLeft = RightToLeft.Yes,
            Font = new Font("Segoe UI", 10), BackColor = Color.White,
            Text = "اكتب للوكيل تحت، أو نفّذ مهمته الجاية من الزر."
        };
        chatOut.SetBounds(14, 426, 322, 130);
        var chatIn = new TextBox { Font = new Font("Segoe UI", 11), RightToLeft = RightToLeft.Yes, PlaceholderText = $"اكتب لـ{d.Agent}..." };
        chatIn.SetBounds(14, 562, 230, 36);
        var sendBtn = Btn("إرسال"); sendBtn.Width = 82; sendBtn.Location = new Point(254, 562);
        sendBtn.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(chatIn.Text)) return;
            string msg = chatIn.Text.Trim();
            chatIn.Clear();
            sendBtn.Enabled = false;
            chatOut.AppendText($"\r\nإنت: {msg}\r\n{d.Agent} بيكتب...");
            try
            {
                string provider = data.AiProvider;
                string key = provider.EndsWith("CLI") ? "" : LoadProviderKey(provider);
                if (!provider.EndsWith("CLI") && string.IsNullOrWhiteSpace(key))
                    throw new Exception($"مفيش مفتاح محفوظ للمزوّد {provider}. حطه من صفحة «تشغيل وكيل AI».");
                string reply = await RunAgentUnifiedAsync(provider, data.AiModel, key, d, msg,
                    data.McpToolsEnabled, line => chatOut.AppendText("\r\n" + line));
                chatOut.AppendText($"\r\n{d.Agent}: {reply}");
                LogActivity(d.Name, "محادثة مع صاحب الشركة");
            }
            catch (Exception ex) { chatOut.AppendText("\r\n✖ " + ex.Message); }
            finally { sendBtn.Enabled = true; }
        };

        var execBtn = Btn("نفّذ المهمة الجاية"); execBtn.Width = 160; execBtn.Location = new Point(176, 606);
        execBtn.Click += async (_, _) =>
        {
            var next = data.Tasks.FirstOrDefault(t => t.Department == d.Name && t.Status == "جاي");
            if (next == null) { MessageBox.Show("مفيش مهام جاية للإدارة دي."); return; }
            execBtn.Enabled = false;
            chatOut.Text = $"بينفّذ: {next.Title}...";
            try
            {
                await ExecuteTaskAsync(next, line => chatOut.AppendText("\r\n" + line));
                chatOut.AppendText($"\r\n✔ الحالة: {next.Status}\r\n{next.Result}");
            }
            catch (Exception ex) { chatOut.AppendText("\r\n✖ " + ex.Message); }
            finally { execBtn.Enabled = true; ShowAgentPanel(d, keepWidth: true); }
        };
        var gmBtn = Btn("عند المدير", Navy); gmBtn.Width = 110; gmBtn.Location = new Point(58, 606);
        gmBtn.Click += (_, _) =>
        {
            var gm = data.Departments[0];
            data.Tasks.Insert(0, new WorkTask
            {
                Title = $"راجع شغل {d.Name} وقرر الخطوة الجاية",
                Department = gm.Name, Priority = "متوسطة"
            });
            LogActivity(d.Name, "اتطلب عند المدير العام");
            MessageBox.Show("اتعملت مهمة عند المدير العام لمراجعة شغل الإدارة.");
        };
        var platformBtn = Btn("اربط بمنصة", Navy2); platformBtn.Width = 150; platformBtn.Location = new Point(186, 650);
        platformBtn.Click += (_, _) => ShowSettings();

        agentPanel.Controls.AddRange(new Control[]
        {
            close, title, info, tasksLbl, tasks, memLbl, memory,
            chatLbl, chatOut, chatIn, sendBtn, execBtn, gmBtn, platformBtn
        });
    }

    void ShowHireDialog()
    {
        using var form = new Form
        {
            Text = "وظّف موظف جديد", Width = 460, Height = 420,
            StartPosition = FormStartPosition.CenterParent, BackColor = Color.White,
            Font = new Font("Segoe UI", 11), RightToLeft = RightToLeft.Yes
        };
        var nameLbl = Lbl("اسم الإدارة الجديدة", 11, true); nameLbl.SetBounds(240, 16, 190, 28);
        var name = new TextBox { Font = new Font("Segoe UI", 11) }; name.SetBounds(20, 16, 210, 34);
        var agentLbl = Lbl("اسم الوكيل", 11, true); agentLbl.SetBounds(240, 62, 190, 28);
        var agent = new TextBox { Font = new Font("Segoe UI", 11), PlaceholderText = "مثال: وكيل المشتريات" }; agent.SetBounds(20, 62, 210, 34);
        var roleLbl = Lbl("الدور", 11, true); roleLbl.SetBounds(240, 108, 190, 28);
        var role = new TextBox { Font = new Font("Segoe UI", 11), Multiline = true }; role.SetBounds(20, 108, 410, 70);
        var modelNote = Lbl($"هيشتغل بالمزوّد الحالي: {data.AiProvider} / {data.AiModel} (يتغير من صفحة تشغيل وكيل AI)", 10, false, Muted);
        modelNote.SetBounds(20, 190, 410, 44);
        var hire = Btn("وظّف"); hire.Width = 140; hire.Location = new Point(290, 250);
        hire.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(name.Text) || string.IsNullOrWhiteSpace(agent.Text))
            { MessageBox.Show("اسم الإدارة والوكيل مطلوبين."); return; }
            if (data.Departments.Any(d => d.Name == name.Text.Trim()))
            { MessageBox.Show("فيه إدارة بنفس الاسم."); return; }
            string[] colors = { "#B5651D", "#4A6FA5", "#6B8E23", "#9457A8", "#C2557A" };
            var d = new Department
            {
                Name = name.Text.Trim(), Agent = agent.Text.Trim(),
                Role = role.Text.Trim(), Kpi = "يُحدد بعد أول أسبوع",
                ColorHex = colors[data.Departments.Count % colors.Length],
                Instructions = $"أنت {agent.Text.Trim()} في إدارة {name.Text.Trim()}. دورك: {role.Text.Trim()}. اشتغل بأرقام موثقة، وسلّم اللي مش تخصصك للإدارة المختصة، وأي صرف أو إرسال أو نشر محتاج موافقة صاحب الشركة."
            };
            data.Departments.Add(d);
            LogActivity(d.Name, $"اتوظّف {d.Agent}");
            form.Close();
            ShowOfficeV2();
            ShowAgentPanel(d);
        };
        form.Controls.AddRange(new Control[] { nameLbl, name, agentLbl, agent, roleLbl, role, modelNote, hire });
        form.ShowDialog(this);
    }

    // ---------- Kanban tasks + routines ----------
    void ShowTasksV2()
    {
        SetView("المهام والروتينات — كانبان التنفيذ");
        var root = new Panel { Dock = DockStyle.Fill, BackColor = Bg };

        var addBar = new Panel { Dock = DockStyle.Top, Height = 56, BackColor = Color.White, Padding = new Padding(10) };
        var txt = new TextBox { Width = 430, Font = new Font("Segoe UI", 11), PlaceholderText = "مهمة جديدة...", RightToLeft = RightToLeft.Yes };
        txt.Location = new Point(520, 10);
        var dept = new ComboBox { Width = 220, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 11) };
        dept.Location = new Point(290, 10);
        dept.Items.AddRange(data.Departments.Select(d => d.Name).Cast<object>().ToArray());
        if (dept.Items.Count > 0) dept.SelectedIndex = 0;
        var add = Btn("ضيف"); add.Width = 100; add.Location = new Point(180, 8);
        add.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(txt.Text)) return;
            data.Tasks.Insert(0, new WorkTask { Title = txt.Text.Trim(), Department = dept.Text });
            LogActivity(dept.Text, $"مهمة جديدة: {Truncate(txt.Text.Trim(), 70)}");
            ShowTasksV2();
        };
        addBar.Controls.AddRange(new Control[] { txt, dept, add });

        var board = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, Padding = new Padding(6) };
        for (int i = 0; i < 4; i++) board.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 25));
        string[] columns = { "جاي", "مستني موافقتك", "شغال", "خلص" };
        Color[] colColors = { Muted, Color.FromArgb(59, 130, 196), Color.FromArgb(232, 163, 61), Green };
        var columnLists = new List<(ListBox list, List<WorkTask> tasks)>();
        for (int c = 0; c < 4; c++)
        {
            string status = columns[c];
            var colTasks = data.Tasks.Where(t => t.Status == status).ToList();
            var colPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Margin = new Padding(5), Padding = new Padding(8) };
            var head = Lbl($"{status} ({colTasks.Count})", 12, true, colColors[c]);
            head.Dock = DockStyle.Top; head.Height = 30;
            var list = new ListBox
            {
                Dock = DockStyle.Fill, Font = new Font("Segoe UI", 10), RightToLeft = RightToLeft.Yes,
                BorderStyle = BorderStyle.None, ItemHeight = 38
            };
            foreach (var t in colTasks)
                list.Items.Add($"[{t.Priority}] {t.Title}\n{t.Department}");
            list.DoubleClick += (_, _) =>
            {
                if (list.SelectedIndex < 0 || list.SelectedIndex >= colTasks.Count) return;
                var t = colTasks[list.SelectedIndex];
                MessageBox.Show($"{t.Title}\nالإدارة: {t.Department} · الحالة: {t.Status} · {t.Created}" +
                    (string.IsNullOrWhiteSpace(t.Result) ? "" : $"\n\nالنتيجة:\n{t.Result}") +
                    (string.IsNullOrWhiteSpace(t.Log) ? "" : $"\n\nالسجل:\n{t.Log}"),
                    "تفاصيل المهمة");
            };
            colPanel.Controls.Add(list);
            colPanel.Controls.Add(head);
            board.Controls.Add(colPanel, c, 0);
            columnLists.Add((list, colTasks));
        }

        var actions = new Panel { Dock = DockStyle.Bottom, Height = 58, BackColor = Color.White, Padding = new Padding(10) };
        WorkTask? Selected()
        {
            foreach (var (list, tasks) in columnLists)
                if (list.SelectedIndex >= 0 && list.SelectedIndex < tasks.Count) return tasks[list.SelectedIndex];
            return null;
        }
        var execBtn = Btn("نفّذ المحددة بالوكيل"); execBtn.Width = 210; execBtn.Location = new Point(740, 10);
        execBtn.Click += async (_, _) =>
        {
            var t = Selected();
            if (t == null) { MessageBox.Show("اختار مهمة الأول."); return; }
            execBtn.Enabled = false; execBtn.Text = "الوكيل شغال...";
            try { await ExecuteTaskAsync(t); MessageBox.Show($"الحالة: {t.Status}\n\n{t.Result}"); }
            catch (Exception ex) { MessageBox.Show("التنفيذ فشل:\n" + ex.Message); }
            finally { ShowTasksV2(); }
        };
        var doneBtn = Btn("علّم خلص", Navy); doneBtn.Width = 130; doneBtn.Location = new Point(600, 10);
        doneBtn.Click += (_, _) =>
        {
            var t = Selected(); if (t == null) return;
            t.Status = "خلص"; LogActivity(t.Department, $"اتعلّمت خلص: {Truncate(t.Title, 70)}"); ShowTasksV2();
        };
        var delBtn = Btn("احذف", Color.FromArgb(178, 44, 44)); delBtn.Width = 100; delBtn.Location = new Point(490, 10);
        delBtn.Click += (_, _) =>
        {
            var t = Selected(); if (t == null) return;
            data.Tasks.Remove(t); SaveData(); ShowTasksV2();
        };
        actions.Controls.AddRange(new Control[] { execBtn, doneBtn, delBtn });

        // routines strip
        var routines = new Panel { Dock = DockStyle.Bottom, Height = 150, BackColor = Color.White, Padding = new Padding(10) };
        var rTitle = Lbl("الروتينات المجدولة (بتتنفذ والتطبيق مفتوح)", 11, true);
        rTitle.SetBounds(560, 6, 400, 26);
        var morningLbl = Lbl("وقت التقرير الصباحي اليومي", 10, true); morningLbl.SetBounds(760, 38, 200, 26);
        var morningTime = new TextBox { Text = data.MorningReportTime, Font = new Font("Segoe UI", 11), Width = 80 };
        morningTime.Location = new Point(670, 38);
        var saveMorning = Btn("حفظ الوقت", Navy); saveMorning.Width = 110; saveMorning.Location = new Point(550, 36);
        saveMorning.Click += (_, _) =>
        {
            if (!TimeSpan.TryParse(morningTime.Text, out _)) { MessageBox.Show("الوقت بصيغة HH:mm مثال 09:00"); return; }
            data.MorningReportTime = morningTime.Text.Trim(); SaveData();
            MessageBox.Show("اتحفظ وقت التقرير الصباحي.");
        };
        var rList = new ListBox { Font = new Font("Segoe UI", 10), RightToLeft = RightToLeft.Yes };
        rList.SetBounds(560, 72, 400, 66);
        foreach (var r in data.Routines)
            rList.Items.Add($"{(r.Enabled ? "✔" : "✖")} {r.Time} · {r.Title} — {r.Department}");
        var rName = new TextBox { Font = new Font("Segoe UI", 11), PlaceholderText = "اسم الروتين", RightToLeft = RightToLeft.Yes };
        rName.SetBounds(330, 38, 200, 34);
        var rInstr = new TextBox { Font = new Font("Segoe UI", 11), PlaceholderText = "تعليمات الروتين", RightToLeft = RightToLeft.Yes };
        rInstr.SetBounds(20, 38, 300, 34);
        var rDept = new ComboBox { Width = 200, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 11) };
        rDept.Location = new Point(330, 82);
        rDept.Items.AddRange(data.Departments.Select(d => d.Name).Cast<object>().ToArray());
        if (rDept.Items.Count > 0) rDept.SelectedIndex = 0;
        var rTime = new TextBox { Text = "10:00", Font = new Font("Segoe UI", 11), Width = 80 };
        rTime.Location = new Point(240, 82);
        var rAdd = Btn("ضيف روتين"); rAdd.Width = 130; rAdd.Location = new Point(100, 80);
        rAdd.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(rName.Text) || string.IsNullOrWhiteSpace(rInstr.Text))
            { MessageBox.Show("اسم الروتين وتعليماته مطلوبين."); return; }
            if (!TimeSpan.TryParse(rTime.Text, out _)) { MessageBox.Show("الوقت بصيغة HH:mm"); return; }
            data.Routines.Add(new Routine
            {
                Title = rName.Text.Trim(), Instructions = rInstr.Text.Trim(),
                Department = rDept.Text, Time = rTime.Text.Trim()
            });
            SaveData(); ShowTasksV2();
        };
        routines.Controls.AddRange(new Control[]
            { rTitle, morningLbl, morningTime, saveMorning, rList, rName, rInstr, rDept, rTime, rAdd });

        root.Controls.Add(board);
        root.Controls.Add(actions);
        root.Controls.Add(routines);
        root.Controls.Add(addBar);
        content.Controls.Add(root);
    }
}
