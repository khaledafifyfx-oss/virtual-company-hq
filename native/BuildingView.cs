using System.Drawing.Drawing2D;

namespace VirtualCompany;

/// <summary>
/// Interactive isometric glass-building scene (GDI+ custom drawing).
/// Rooms = departments, people = agents with live status.
/// Drag to pan, wheel to zoom, hover highlights, click selects.
/// </summary>
public class BuildingView : Panel
{
    public class Room
    {
        public string Title = "";
        public string? DeptName;
        public float X, Y, W, D;
        public int Floor;
        public Color Color = Color.Teal;
        public string Status = "";
        public int OpenTasks;
        public int WaitingApprovals;
        public bool IsHireDesk;
        public PointF[] ScreenPoly = Array.Empty<PointF>();
        public PointF PersonCenter;
    }

    readonly List<Room> rooms = new();
    float zoom = 1f;
    PointF pan = new(0, 0);
    bool dragging;
    Point dragStart;
    PointF panStart;
    Room? hover;
    Point mousePos;
    int phase;
    readonly System.Windows.Forms.Timer anim;
    public bool Night;

    public event Action<Room>? RoomClicked;
    public event Action? HireClicked;

    public BuildingView()
    {
        DoubleBuffered = true;
        BackColor = Color.FromArgb(238, 242, 245);
        Cursor = Cursors.Hand;
        anim = new System.Windows.Forms.Timer { Interval = 140 };
        anim.Tick += (_, _) => { phase++; if (Visible) Invalidate(); };
        anim.Start();
        MouseDown += (_, e) =>
        {
            if (e.Button == MouseButtons.Left) { dragging = true; dragStart = e.Location; panStart = pan; }
        };
        MouseMove += (_, e) =>
        {
            mousePos = e.Location;
            if (dragging)
            {
                pan = new PointF(panStart.X + e.X - dragStart.X, panStart.Y + e.Y - dragStart.Y);
                Invalidate();
            }
            else
            {
                var hit = HitTest(e.Location);
                if (hit != hover) { hover = hit; Invalidate(); }
            }
        };
        MouseUp += (_, e) =>
        {
            bool wasDrag = dragging && (Math.Abs(e.X - dragStart.X) + Math.Abs(e.Y - dragStart.Y) > 6);
            dragging = false;
            if (wasDrag || e.Button != MouseButtons.Left) return;
            var hit = HitTest(e.Location);
            if (hit == null) return;
            if (hit.IsHireDesk) HireClicked?.Invoke();
            else RoomClicked?.Invoke(hit);
        };
        MouseWheel += (_, e) =>
        {
            zoom = Math.Clamp(zoom * (e.Delta > 0 ? 1.1f : 0.9f), 0.45f, 2.4f);
            Invalidate();
        };
    }

    public void ResetCamera() { zoom = 1f; pan = new PointF(0, 0); Invalidate(); }

    public void RefreshRooms(AppData data)
    {
        rooms.Clear();
        Night = data.NightMode;
        Department? Dept(int i) => i < data.Departments.Count ? data.Departments[i] : null;
        Room Make(string title, Department? d, float x, float y, int floor, float w, float dep)
        {
            var r = new Room
            {
                Title = title, DeptName = d?.Name, X = x, Y = y, Floor = floor, W = w, D = dep,
                Color = d != null ? ParseColor(d.ColorHex) : Color.FromArgb(120, 135, 150),
                Status = d?.Status ?? "",
                OpenTasks = d == null ? 0 : data.Tasks.Count(t => t.Department == d.Name && t.Status != "خلص"),
                WaitingApprovals = d == null ? 0 : data.Approvals.Count(a => a.Department == d.Name && a.Status == "منتظرة موافقة"),
            };
            rooms.Add(r);
            return r;
        }
        // Ground floor
        Make("الاستقبال", null, 0.2f, 3.4f, 0, 2.6f, 1.8f);
        Make("خدمة العملاء", Dept(6), 5.2f, 3.4f, 0, 2.6f, 1.8f);
        Make("العمليات والموارد البشرية", Dept(4), 0.2f, 0.2f, 0, 2.6f, 3f);
        Make("المبيعات ومتابعة الليدز", Dept(2), 5.2f, 0.2f, 0, 2.6f, 3f);
        // Second floor
        Make("المالية والتقارير", Dept(5), 0.2f, 0.2f, 1, 2.6f, 1.8f);
        Make("البحث والمنافسين", Dept(7), 0.2f, 2.2f, 1, 2.6f, 3f);
        Make("التسويق والإعلانات", Dept(1), 5.2f, 0.2f, 1, 2.6f, 1.8f);
        Make("المحتوى وSEO", Dept(3), 5.2f, 2.2f, 1, 2.6f, 3f);
        // Third floor
        Make("مكتب المدير", Dept(0), 0.2f, 0.2f, 2, 3.4f, 3.4f);
        Make("غرفة الاجتماعات", null, 4.4f, 0.2f, 2, 3.4f, 3.4f);
        var hire = Make("+ وظّف موظف", null, 4.4f, 3.8f, 2, 3.4f, 1.4f);
        hire.IsHireDesk = true;
        hire.Color = Color.FromArgb(31, 122, 92);
        // Extra departments beyond the first 8 get annex rooms
        for (int i = 8; i < data.Departments.Count; i++)
            Make(data.Departments[i].Name, data.Departments[i], 0.2f + (i - 8) * 2.8f, 5.6f, 0, 2.6f, 1.8f);
        Invalidate();
    }

    static Color ParseColor(string hex)
    {
        try { return ColorTranslator.FromHtml(hex); }
        catch { return Color.Teal; }
    }

    const float TileW = 52f, TileH = 26f, FloorH = 78f;

    PointF Project(float x, float y, float z)
    {
        float sx = (x - y) * TileW / 2f;
        float sy = (x + y) * TileH / 2f - z * FloorH;
        return new PointF(Width / 2f + pan.X + sx * zoom, Height * 0.62f + pan.Y + sy * zoom);
    }

    Room? HitTest(Point p)
    {
        // topmost first: reverse draw order
        for (int i = rooms.Count - 1; i >= 0; i--)
        {
            var r = rooms[i];
            if (r.ScreenPoly.Length >= 3 && PointInPolygon(p, r.ScreenPoly)) return r;
            if (r.DeptName != null && Distance(p, r.PersonCenter) < 26 * zoom) return r;
        }
        return null;
    }

    static float Distance(Point a, PointF b) =>
        (float)Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));

    static bool PointInPolygon(Point p, PointF[] poly)
    {
        bool inside = false;
        for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
        {
            if ((poly[i].Y > p.Y) != (poly[j].Y > p.Y) &&
                p.X < (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X)
                inside = !inside;
        }
        return inside;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        BackColor = Night ? Color.FromArgb(16, 20, 30) : Color.FromArgb(238, 242, 245);
        using (var bg = new SolidBrush(BackColor)) g.FillRectangle(bg, ClientRectangle);
        if (Night) DrawStars(g);
        // ground shadow / plaza
        var plaza = new[]
        {
            Project(-0.6f, -0.6f, 0), Project(8.6f, -0.6f, 0),
            Project(8.6f, 6.2f, 0), Project(-0.6f, 6.2f, 0)
        };
        using (var b = new SolidBrush(Night ? Color.FromArgb(28, 36, 50) : Color.FromArgb(214, 222, 226)))
            g.FillPolygon(b, plaza);

        foreach (var room in rooms.OrderBy(r => r.Floor).ThenBy(r => r.X + r.Y))
            DrawRoom(g, room);

        if (hover != null) DrawHoverCard(g, hover);
    }

    void DrawStars(Graphics g)
    {
        var rnd = new Random(42);
        using var b = new SolidBrush(Color.FromArgb(180, 255, 255, 220));
        for (int i = 0; i < 70; i++)
            g.FillEllipse(b, rnd.Next(Width), rnd.Next(Math.Max(1, Height / 2)), 2, 2);
    }

    void DrawRoom(Graphics g, Room r)
    {
        float z = r.Floor;
        var c1 = Project(r.X, r.Y, z);
        var c2 = Project(r.X + r.W, r.Y, z);
        var c3 = Project(r.X + r.W, r.Y + r.D, z);
        var c4 = Project(r.X, r.Y + r.D, z);
        var t1 = Project(r.X, r.Y, z + 1);
        var t2 = Project(r.X + r.W, r.Y, z + 1);
        var t3 = Project(r.X + r.W, r.Y + r.D, z + 1);
        var t4 = Project(r.X, r.Y + r.D, z + 1);
        r.ScreenPoly = new[] { t1, t2, t3, c3, c4, t4 };

        bool isHover = hover == r;
        // floor + carpet in department color
        using (var b = new SolidBrush(Night ? Color.FromArgb(52, 58, 70) : Color.FromArgb(232, 228, 218)))
            g.FillPolygon(b, new[] { c1, c2, c3, c4 });
        float inset = 0.28f;
        var carpet = new[]
        {
            Project(r.X + inset, r.Y + inset, z), Project(r.X + r.W - inset, r.Y + inset, z),
            Project(r.X + r.W - inset, r.Y + r.D - inset, z), Project(r.X + inset, r.Y + r.D - inset, z)
        };
        using (var b = new SolidBrush(Color.FromArgb(Night ? 150 : 110, r.Color)))
            g.FillPolygon(b, carpet);

        // back glass walls
        using (var glass = new SolidBrush(Color.FromArgb(Night ? 70 : 46, 140, 190, 220)))
        {
            g.FillPolygon(glass, new[] { c1, c2, t2, t1 });
            g.FillPolygon(glass, new[] { c1, c4, t4, t1 });
        }
        if (Night)
        {
            using var glow = new SolidBrush(Color.FromArgb(120, 255, 214, 120));
            for (int i = 1; i <= 3; i++)
            {
                var p = Project(r.X + r.W * i / 4f, r.Y, z + 0.55f);
                g.FillRectangle(glow, p.X - 5 * zoom, p.Y - 7 * zoom, 10 * zoom, 14 * zoom);
            }
        }

        DrawFurniture(g, r, z);

        // front glass (lighter) + frame
        using (var glass = new SolidBrush(Color.FromArgb(Night ? 34 : 26, 160, 205, 235)))
        {
            g.FillPolygon(glass, new[] { c2, c3, t3, t2 });
            g.FillPolygon(glass, new[] { c4, c3, t3, t4 });
        }
        using var frame = new Pen(isHover ? Color.FromArgb(255, 170, 40) : Color.FromArgb(52, 44, 38), isHover ? 3.2f : 1.8f);
        foreach (var (a, b2) in new[] { (c1, c2), (c2, c3), (c3, c4), (c4, c1), (t1, t2), (t2, t3), (t3, t4), (t4, t1),
                                        (c1, t1), (c2, t2), (c3, t3), (c4, t4) })
            g.DrawLine(frame, a, b2);
        // mullions
        using var thin = new Pen(Color.FromArgb(120, 52, 44, 38), 1f);
        for (int i = 1; i < 3; i++)
        {
            g.DrawLine(thin, Project(r.X + r.W * i / 3f, r.Y + r.D, z), Project(r.X + r.W * i / 3f, r.Y + r.D, z + 1));
            g.DrawLine(thin, Project(r.X + r.W, r.Y + r.D * i / 3f, z), Project(r.X + r.W, r.Y + r.D * i / 3f, z + 1));
        }

        // navy roof slab on top floor
        if (r.Floor == 2)
        {
            float o = 0.16f;
            var roof = new[]
            {
                Project(r.X - o, r.Y - o, z + 1.06f), Project(r.X + r.W + o, r.Y - o, z + 1.06f),
                Project(r.X + r.W + o, r.Y + r.D + o, z + 1.06f), Project(r.X - o, r.Y + r.D + o, z + 1.06f)
            };
            using var rb = new SolidBrush(Night ? Color.FromArgb(24, 32, 52) : Color.FromArgb(38, 48, 72));
            g.FillPolygon(rb, roof);
            using var rp = new Pen(Color.FromArgb(20, 26, 40), 1.6f);
            g.DrawPolygon(rp, roof);
        }

        DrawNameplate(g, r);
    }

    void DrawFurniture(Graphics g, Room r, float z)
    {
        // two desks with screens
        for (int i = 0; i < 2; i++)
        {
            float dx = r.X + r.W * (0.28f + 0.44f * i);
            float dy = r.Y + r.D * 0.45f;
            DrawBox(g, dx - 0.42f, dy - 0.22f, z, 0.84f, 0.44f, 0.16f,
                Night ? Color.FromArgb(90, 96, 108) : Color.FromArgb(250, 248, 242));
            var screenBase = Project(dx, dy - 0.12f, z + 0.16f);
            bool working = r.Status.Contains("شغال");
            using var sb = new SolidBrush(working
                ? Color.FromArgb(120, 220, 255)
                : (Night ? Color.FromArgb(40, 48, 62) : Color.FromArgb(70, 80, 95)));
            float sw = 20 * zoom, sh = 14 * zoom;
            g.FillRectangle(sb, screenBase.X - sw / 2, screenBase.Y - sh, sw, sh);
            using var sp = new Pen(Color.FromArgb(40, 40, 46), 1.2f);
            g.DrawRectangle(sp, screenBase.X - sw / 2, screenBase.Y - sh, sw, sh);
        }
        // plant
        var plant = Project(r.X + 0.35f, r.Y + r.D - 0.35f, z);
        using (var pot = new SolidBrush(Color.White))
            g.FillEllipse(pot, plant.X - 6 * zoom, plant.Y - 5 * zoom, 12 * zoom, 8 * zoom);
        using (var leaf = new SolidBrush(Color.FromArgb(46, 140, 80)))
        {
            g.FillEllipse(leaf, plant.X - 9 * zoom, plant.Y - 24 * zoom, 18 * zoom, 20 * zoom);
        }
        // person (agent) at first desk
        if (r.DeptName != null)
        {
            float px = r.X + r.W * 0.28f, py = r.Y + r.D * 0.68f;
            bool working = r.Status.Contains("شغال");
            float bob = working ? (float)Math.Sin(phase * 0.9) * 2.2f * zoom : 0;
            var baseP = Project(px, py, z);
            r.PersonCenter = new PointF(baseP.X, baseP.Y - 26 * zoom + bob);
            using var body = new SolidBrush(r.Color);
            g.FillPolygon(body, new[]
            {
                new PointF(baseP.X - 10 * zoom, baseP.Y + bob),
                new PointF(baseP.X + 10 * zoom, baseP.Y + bob),
                new PointF(baseP.X + 6 * zoom, baseP.Y - 22 * zoom + bob),
                new PointF(baseP.X - 6 * zoom, baseP.Y - 22 * zoom + bob),
            });
            using var skin = new SolidBrush(Color.FromArgb(232, 190, 160));
            g.FillEllipse(skin, baseP.X - 7 * zoom, baseP.Y - 36 * zoom + bob, 14 * zoom, 14 * zoom);
            using var hair = new SolidBrush(Color.FromArgb(48, 38, 32));
            g.FillPie(hair, baseP.X - 7 * zoom, baseP.Y - 37 * zoom + bob, 14 * zoom, 12 * zoom, 180, 180);
        }
    }

    void DrawBox(Graphics g, float x, float y, float z, float w, float d, float h, Color top)
    {
        var a = Project(x, y, z + h); var b = Project(x + w, y, z + h);
        var c = Project(x + w, y + d, z + h); var e = Project(x, y + d, z + h);
        var c0 = Project(x + w, y + d, z); var e0 = Project(x, y + d, z); var b0 = Project(x + w, y, z);
        using var side = new SolidBrush(ControlPaint.Dark(top, 0.12f));
        g.FillPolygon(side, new[] { b, c, c0, b0 });
        g.FillPolygon(side, new[] { e, c, c0, e0 });
        using var topBrush = new SolidBrush(top);
        g.FillPolygon(topBrush, new[] { a, b, c, e });
    }

    void DrawNameplate(Graphics g, Room r)
    {
        var center = Project(r.X + r.W / 2f, r.Y + r.D / 2f, r.Floor + 1.02f);
        string text = r.IsHireDesk ? "+ وظّف موظف" : r.Title;
        using var font = new Font("Segoe UI", Math.Max(7f, 9f * zoom), FontStyle.Bold);
        var size = g.MeasureString(text, font);
        var rect = new RectangleF(center.X - size.Width / 2 - 8, center.Y - size.Height - 4, size.Width + 16, size.Height + 7);
        using var path = RoundedRect(rect, 8);
        using var bgBrush = new SolidBrush(r.IsHireDesk
            ? Color.FromArgb(225, 18, 70, 50)
            : Color.FromArgb(215, 18, 20, 26));
        g.FillPath(bgBrush, path);
        using var textBrush = new SolidBrush(r.IsHireDesk ? Color.FromArgb(120, 255, 190) : Color.White);
        g.DrawString(text, font, textBrush, rect, new StringFormat
        {
            Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center
        });
        // status dot
        if (r.DeptName != null)
        {
            Color dot = r.WaitingApprovals > 0 ? Color.FromArgb(255, 190, 40)
                : r.Status.Contains("مشكلة") ? Color.FromArgb(235, 70, 60)
                : r.Status.Contains("شغال") ? Color.FromArgb(70, 220, 130)
                : Color.FromArgb(160, 170, 180);
            float pulse = r.WaitingApprovals > 0 ? 1f + 0.35f * (float)Math.Sin(phase * 0.8) : 1f;
            float rad = 5 * zoom * pulse;
            using var db = new SolidBrush(dot);
            g.FillEllipse(db, rect.Right - rad, rect.Top - rad / 2, rad * 2, rad * 2);
        }
    }

    void DrawHoverCard(Graphics g, Room r)
    {
        string text = r.IsHireDesk
            ? "دوس هنا عشان توظّف وكيل جديد"
            : $"{r.Title}\nالحالة: {(r.Status == "" ? "—" : r.Status)} · مهام مفتوحة: {r.OpenTasks} · موافقات: {r.WaitingApprovals}";
        using var font = new Font("Segoe UI", 9.5f);
        var size = g.MeasureString(text, font);
        float x = Math.Min(mousePos.X + 16, Width - size.Width - 28);
        float y = Math.Max(8, mousePos.Y - size.Height - 22);
        var rect = new RectangleF(x, y, size.Width + 20, size.Height + 14);
        using var path = RoundedRect(rect, 9);
        using var bgBrush = new SolidBrush(Color.FromArgb(235, 20, 26, 38));
        g.FillPath(bgBrush, path);
        using var border = new Pen(r.Color, 1.6f);
        g.DrawPath(border, path);
        g.DrawString(text, font, Brushes.White, rect, new StringFormat
        {
            Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center
        });
    }

    static GraphicsPath RoundedRect(RectangleF rect, float radius)
    {
        var path = new GraphicsPath();
        path.AddArc(rect.X, rect.Y, radius * 2, radius * 2, 180, 90);
        path.AddArc(rect.Right - radius * 2, rect.Y, radius * 2, radius * 2, 270, 90);
        path.AddArc(rect.Right - radius * 2, rect.Bottom - radius * 2, radius * 2, radius * 2, 0, 90);
        path.AddArc(rect.X, rect.Bottom - radius * 2, radius * 2, radius * 2, 90, 90);
        path.CloseFigure();
        return path;
    }
}
