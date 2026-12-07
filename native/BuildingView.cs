using System.Drawing.Drawing2D;
using System.Reflection;

namespace VirtualCompany;

/// <summary>
/// Nexus loft HQ scene: a high-quality cutaway building image with sharp
/// program-drawn employee markers, Arabic nameplates and live status dots.
/// Drag to pan, mouse wheel to zoom, click an employee to open their panel.
/// </summary>
public class BuildingView : Panel
{
    public class Room
    {
        public string Title = "";
        public string? DeptName;
        public string Agent = "";
        public Color Color = Color.Teal;
        public string Status = "";
        public int OpenTasks;
        public int WaitingApprovals;
        public bool IsHireDesk;
        public float RelX, RelY;
        public RectangleF PlateRect;
        public PointF MarkerCenter;
    }

    readonly List<Room> rooms = new();
    readonly Image? buildingImage;
    Room? hover;
    float zoom = 1f;
    PointF pan = new(0, 0);
    Point dragStart;
    PointF panStart;
    bool dragging, moved;
    readonly System.Windows.Forms.Timer pulseTimer = new() { Interval = 120 };
    float pulse;

    public bool Night;
    public event Action<Room>? RoomClicked;
    public event Action? HireClicked;

    static readonly (float x, float y)[] Spots =
    {
        (0.735f, 0.415f), (0.255f, 0.545f), (0.560f, 0.540f), (0.615f, 0.225f),
        (0.300f, 0.680f), (0.730f, 0.675f), (0.265f, 0.850f), (0.665f, 0.850f),
        (0.430f, 0.400f), (0.300f, 0.240f), (0.440f, 0.680f), (0.440f, 0.545f),
    };

    public BuildingView()
    {
        DoubleBuffered = true;
        BackColor = Color.FromArgb(16, 18, 22);
        Cursor = Cursors.Hand;
        try
        {
            var asm = Assembly.GetExecutingAssembly();
            string? name = asm.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith("nexus-building.jpg", StringComparison.OrdinalIgnoreCase));
            if (name != null)
            {
                using var stream = asm.GetManifestResourceStream(name);
                if (stream != null) buildingImage = Image.FromStream(stream);
            }
        }
        catch { buildingImage = null; }

        pulseTimer.Tick += (_, _) => { pulse += 0.35f; if (Visible) Invalidate(); };
        pulseTimer.Start();

        MouseDown += (_, e) => { dragging = true; moved = false; dragStart = e.Location; panStart = pan; };
        MouseMove += (_, e) =>
        {
            if (dragging)
            {
                float dx = e.X - dragStart.X, dy = e.Y - dragStart.Y;
                if (Math.Abs(dx) + Math.Abs(dy) > 4) moved = true;
                pan = new PointF(panStart.X + dx, panStart.Y + dy);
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
            dragging = false;
            if (moved) return;
            var hit = HitTest(e.Location);
            if (hit == null) return;
            if (hit.IsHireDesk) HireClicked?.Invoke();
            else RoomClicked?.Invoke(hit);
        };
        MouseWheel += (_, e) =>
        {
            float old = zoom;
            zoom = Math.Clamp(zoom * (e.Delta > 0 ? 1.12f : 0.89f), 0.7f, 3.2f);
            pan = new PointF(e.X - (e.X - pan.X) * zoom / old, e.Y - (e.Y - pan.Y) * zoom / old);
            Invalidate();
        };
        MouseLeave += (_, _) => { hover = null; Invalidate(); };
    }

    public void ResetCamera() { zoom = 1f; pan = new PointF(0, 0); Invalidate(); }

    public void RefreshRooms(AppData data)
    {
        rooms.Clear();
        for (int i = 0; i < data.Departments.Count; i++)
        {
            var d = data.Departments[i];
            int waiting = data.Approvals.Count(a => a.Department == d.Name && a.Status == "منتظرة موافقة");
            int running = data.Tasks.Count(t => t.Department == d.Name && t.Status == "شغال");
            int open = data.Tasks.Count(t => t.Department == d.Name && t.Status != "خلص");
            string status =
                d.Status.Contains("مشكلة") || d.Status.Contains("خطأ") ? "مشكلة" :
                waiting > 0 ? "مستني موافقتك" :
                running > 0 ? "شغال" :
                string.IsNullOrWhiteSpace(d.Status) ? "جاهز" : d.Status;
            Color c;
            try { c = ColorTranslator.FromHtml(d.ColorHex); } catch { c = Color.Teal; }
            var spot = Spots[Math.Min(i, Spots.Length - 1)];
            rooms.Add(new Room
            {
                Title = d.Name, DeptName = d.Name, Agent = d.Agent, Color = c,
                Status = status, OpenTasks = open, WaitingApprovals = waiting,
                RelX = spot.x, RelY = spot.y
            });
        }
        rooms.Add(new Room
        {
            Title = "+ وظّف موظف", Agent = "مكتب فاضي", IsHireDesk = true,
            Color = Color.FromArgb(232, 163, 61), Status = "توظيف",
            RelX = 0.455f, RelY = 0.855f
        });
        Invalidate();
    }

    RectangleF ImageRect()
    {
        if (buildingImage == null) return ClientRectangle;
        float scale = Math.Min((float)Width / buildingImage.Width, (float)Height / buildingImage.Height) * zoom;
        float w = buildingImage.Width * scale, h = buildingImage.Height * scale;
        return new RectangleF((Width - w) / 2 + pan.X, (Height - h) / 2 + pan.Y, w, h);
    }

    Room? HitTest(Point p)
    {
        for (int i = rooms.Count - 1; i >= 0; i--)
        {
            var r = rooms[i];
            if (r.PlateRect.Contains(p)) return r;
            float dx = p.X - r.MarkerCenter.X, dy = p.Y - r.MarkerCenter.Y;
            if (dx * dx + dy * dy <= 22 * 22) return r;
        }
        return null;
    }

    static Color StatusColor(string status) => status switch
    {
        "شغال" => Color.FromArgb(52, 199, 123),
        "مستني موافقتك" => Color.FromArgb(245, 176, 65),
        "مشكلة" => Color.FromArgb(239, 83, 80),
        "توظيف" => Color.FromArgb(232, 163, 61),
        _ => Color.FromArgb(148, 163, 184),
    };

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
        g.Clear(Color.FromArgb(16, 18, 22));
        var rect = ImageRect();
        if (buildingImage != null)
        {
            g.DrawImage(buildingImage, rect);
            if (Night)
            {
                using var shade = new SolidBrush(Color.FromArgb(70, 8, 10, 18));
                g.FillRectangle(shade, rect);
            }
        }
        else
        {
            using var f = new Font("Segoe UI", 14, FontStyle.Bold);
            g.DrawString("Nexus — نيكسس", f, Brushes.White, 30, 30);
        }
        foreach (var r in rooms) DrawEmployee(g, r, rect);
        if (hover != null) DrawHoverCard(g, hover);
    }

    void DrawEmployee(Graphics g, Room r, RectangleF img)
    {
        float cx = img.X + r.RelX * img.Width;
        float cy = img.Y + r.RelY * img.Height;
        r.MarkerCenter = new PointF(cx, cy);
        bool isHover = r == hover;
        var statusColor = StatusColor(r.Status);

        if (r.Status is "شغال" or "مستني موافقتك")
        {
            float rad = 16 + (float)Math.Sin(pulse) * 4;
            using var halo = new Pen(Color.FromArgb(150, statusColor), 2.5f);
            g.DrawEllipse(halo, cx - rad, cy - rad, rad * 2, rad * 2);
        }

        float mr = isHover ? 15 : 13;
        using (var fill = new SolidBrush(r.Color))
            g.FillEllipse(fill, cx - mr, cy - mr, mr * 2, mr * 2);
        using (var ring = new Pen(isHover ? Color.FromArgb(245, 176, 65) : Color.FromArgb(230, 235, 240), isHover ? 3 : 2))
            g.DrawEllipse(ring, cx - mr, cy - mr, mr * 2, mr * 2);
        using (var head = new SolidBrush(Color.White))
        {
            g.FillEllipse(head, cx - 4, cy - 8, 8, 8);
            g.FillPie(head, cx - 7.5f, cy - 1, 15, 13, 180, 180);
        }
        using (var dot = new SolidBrush(statusColor))
            g.FillEllipse(dot, cx + mr - 5, cy + mr - 5, 10, 10);
        using (var dotRing = new Pen(Color.FromArgb(16, 18, 22), 1.6f))
            g.DrawEllipse(dotRing, cx + mr - 5, cy + mr - 5, 10, 10);

        string plate = r.IsHireDesk ? "+ وظّف موظف" : r.Agent;
        using var font = new Font("Segoe UI", isHover ? 11f : 10f, FontStyle.Bold);
        var size = g.MeasureString(plate, font);
        float pw = size.Width + 34, ph = 26;
        float px = Math.Clamp(cx - pw / 2, 4, Math.Max(4, Width - pw - 4));
        float py = cy - mr - ph - 8;
        r.PlateRect = new RectangleF(px, py, pw, ph);

        using var path = Rounded(r.PlateRect, 13);
        using (var bg = new SolidBrush(Color.FromArgb(isHover ? 245 : 225, 18, 20, 26)))
            g.FillPath(bg, path);
        using (var border = new Pen(isHover ? Color.FromArgb(245, 176, 65) : Color.FromArgb(90, 255, 255, 255), isHover ? 2 : 1))
            g.DrawPath(border, path);
        using (var dot = new SolidBrush(statusColor))
            g.FillEllipse(dot, px + pw - 20, py + ph / 2 - 5, 10, 10);
        var textRect = new RectangleF(px + 4, py, pw - 28, ph);
        using var sf = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.DirectionRightToLeft
        };
        g.DrawString(plate, font, Brushes.White, textRect, sf);
    }

    void DrawHoverCard(Graphics g, Room r)
    {
        string text = r.IsHireDesk
            ? "مكتب فاضي — دوس توظّف وكيل جديد"
            : $"{r.Agent} · {r.Title}\nالحالة: {r.Status} · مهام مفتوحة: {r.OpenTasks} · موافقات منتظرة: {r.WaitingApprovals}";
        using var font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
        var size = g.MeasureString(text, font);
        float w = size.Width + 28, h = size.Height + 20;
        float x = Math.Clamp(r.MarkerCenter.X - w / 2, 6, Math.Max(6, Width - w - 6));
        float y = Math.Min(Height - h - 6, r.MarkerCenter.Y + 24);
        var rect = new RectangleF(x, y, w, h);
        using var path = Rounded(rect, 12);
        using (var bg = new SolidBrush(Color.FromArgb(242, 24, 27, 34)))
            g.FillPath(bg, path);
        using (var border = new Pen(Color.FromArgb(245, 176, 65), 1.6f))
            g.DrawPath(border, path);
        using var sf = new StringFormat
        {
            Alignment = StringAlignment.Center,
            LineAlignment = StringAlignment.Center,
            FormatFlags = StringFormatFlags.DirectionRightToLeft
        };
        g.DrawString(text, font, Brushes.White, rect, sf);
    }

    static GraphicsPath Rounded(RectangleF r, float radius)
    {
        float d = radius * 2;
        var p = new GraphicsPath();
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}
