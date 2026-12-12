using System.Drawing.Drawing2D;

namespace ImbotechConsulting.PiExplorer;

/// <summary>
/// The About box. Every time it opens, one small π easter egg is hidden in it, picked at random
/// (on March 14 it is always π Day).
/// </summary>
internal sealed class AboutDialog : Form
{
    internal enum Egg { Digits, IconSecret, Challenge, PiDay, Circles, HiddenMessage }

    /// <summary>The first 200 decimals of π (checked against Machin's formula).</summary>
    private const string PiDecimals =
        "14159265358979323846264338327950288419716939937510" +
        "58209749445923078164062862089986280348253421170679" +
        "82148086513282306647093844609550582231725359408128" +
        "48111745028410270193852110555964462294895493038196";

    private const string Url = "https://github.com/pimboden/PiExplorer";
    private const int Pad = 16, ContentWidth = 520, IconSize = 96;

    private readonly IconView _icon = new() { Size = new Size(IconSize, IconSize + IconView.HatRoom) };
    private readonly Button _ok = new() { Text = "OK", DialogResult = DialogResult.OK, Size = new Size(75, 30) };
    private readonly List<System.Windows.Forms.Timer> _timers = new();
    private readonly List<IDisposable> _owned = new();

    /// <param name="egg">Which egg to hide; null = today's choice (π Day on March 14, else random).</param>
    public AboutDialog(Egg? egg = null)
    {
        Text = Loc.T("menu.about").TrimEnd('…');
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterParent;
        MaximizeBox = MinimizeBox = false;
        ShowInTaskbar = false;

        _icon.Image = LoadAppImage();
        if (_icon.Image != null) _owned.Add(_icon.Image);
        _icon.Location = new Point(Pad, Pad - IconView.HatRoom / 2);

        // text column right of the icon
        var x = _icon.Right + Pad;
        var w = Pad + ContentWidth - x;
        var y = Pad;
        AddLabel(this, "PiExplorer", x, ref y, w, Own(new Font(Font.FontFamily, 14f, FontStyle.Bold)), gap: 4);
        AddLabel(this, Loc.T("about.version", Updater.Current.ToString(3)), x, ref y, w, gap: 8);
        AddLabel(this, Loc.T("about.text"), x, ref y, w, gap: 8);
        var link = new LinkLabel { Text = Url, AutoSize = true, Location = new Point(x, y) };
        link.LinkClicked += (_, _) =>
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Url) { UseShellExecute = true }); } catch { }
        };
        Controls.Add(link);
        y = Math.Max(link.Bottom, _icon.Bottom) + Pad;

        Controls.Add(new Label { BorderStyle = BorderStyle.Fixed3D, AutoSize = false, Bounds = new Rectangle(Pad, y, ContentWidth, 2) });
        y += 2 + Pad;

        var panel = (egg ?? Pick()) switch
        {
            Egg.Digits => DigitsEgg(),
            Egg.IconSecret => IconSecretEgg(),
            Egg.Challenge => ChallengeEgg(),
            Egg.PiDay => PiDayEgg(),
            Egg.Circles => CirclesEgg(),
            _ => HiddenMessageEgg(),
        };
        panel.Location = new Point(Pad, y);
        Controls.Add(panel);

        _ok.Location = new Point(Pad + ContentWidth - _ok.Width, panel.Bottom + Pad);
        Controls.Add(_ok);
        Controls.Add(_icon);
        AcceptButton = CancelButton = _ok;
        ClientSize = new Size(ContentWidth + 2 * Pad, _ok.Bottom + Pad);
    }

    private static Egg Pick() => DateTime.Today is { Month: 3, Day: 14 }
        ? Egg.PiDay
        : new[] { Egg.Digits, Egg.IconSecret, Egg.Challenge, Egg.Circles, Egg.HiddenMessage }[Random.Shared.Next(5)];

    // ---------------------------------------------------------------- the eggs

    /// <summary>π to 20 decimals; "More digits" adds a chunk per click until π (playfully) never ends.</summary>
    private Panel DigitsEgg()
    {
        var p = new Panel { Width = ContentWidth };
        // the button sits top right, next to the heading, so it never moves while the digits grow below it
        var more = MakeButton(Loc.T("egg.digits.more"), 0, 0);
        more.Left = ContentWidth - more.Width;
        var y = 7;
        AddLabel(p, Loc.T("egg.digits.head"), 0, ref y, more.Left - 8);
        y = more.Bottom + 6;
        var mono = Own(new Font("Consolas", 10.5f));
        static string Show(int n) => "3." + string.Join(" ",
            Enumerable.Range(0, (n + 9) / 10).Select(i => PiDecimals.Substring(i * 10, Math.Min(10, n - i * 10))));
        // sized for all 200 decimals up front, so nothing jumps while it grows
        var digits = new Label { AutoSize = false, Font = mono, UseMnemonic = false, Location = new Point(0, y) };
        digits.Size = Measure(Show(PiDecimals.Length), mono, ContentWidth);
        digits.Text = Show(20);
        p.Controls.Add(digits);
        var note = new Label { AutoSize = true, UseMnemonic = false, Location = new Point(0, digits.Bottom + 6) };
        var shown = 20;
        more.Click += (_, _) =>
        {
            shown = Math.Min(PiDecimals.Length, shown + 30);
            digits.Text = Show(shown);
            if (shown < PiDecimals.Length) return;
            more.Enabled = false;
            note.Text = Loc.T("egg.digits.end");
        };
        p.Controls.Add(more);
        p.Controls.Add(note);
        p.Height = note.Top + Measure("X", Font, ContentWidth).Height;
        return p;
    }

    /// <summary>Click the π icon three times and it admits how much of itself it remembers.</summary>
    private Panel IconSecretEgg()
    {
        var p = new Panel { Width = ContentWidth };
        var y = 0;
        var hint = AddLabel(p, Loc.T("egg.icon.hint"), 0, ref y, ContentWidth, color: SystemColors.GrayText);
        var text = Loc.T("egg.icon.secret");
        var size = Measure(text, Font, ContentWidth - 24);
        var bubble = new Label
        {
            Text = text, UseMnemonic = false, Visible = false, AutoSize = false, BorderStyle = BorderStyle.FixedSingle,
            BackColor = SystemColors.Info, ForeColor = SystemColors.InfoText, Padding = new Padding(10, 6, 10, 6),
            TextAlign = ContentAlignment.MiddleLeft, Location = new Point(0, 0),
            Size = new Size(Math.Min(ContentWidth, TextRenderer.MeasureText(text, Font).Width + 24), size.Height + 14),
        };
        p.Controls.Add(bubble);
        p.Height = Math.Max(hint.Bottom, bubble.Bottom);

        var hop = NewTimer(110, (t, _) => { ((System.Windows.Forms.Timer)t!).Stop(); _icon.Lift = 0; });
        var clicks = 0;
        _icon.Cursor = Cursors.Hand;
        _icon.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left) return;
            _icon.Lift = 6; // a little hop on every poke
            hop.Stop();
            hop.Start();
            if (++clicks < 3) return;
            hint.Visible = false;
            bubble.Visible = true;
        };
        return p;
    }

    /// <summary>"How many digits of π can you recite?" – a number or the digits themselves; always a friendly answer.</summary>
    private Panel ChallengeEgg()
    {
        var p = new Panel { Width = ContentWidth };
        var y = 0;
        AddLabel(p, Loc.T("egg.recite.q"), 0, ref y, ContentWidth, gap: 2);
        AddLabel(p, Loc.T("egg.recite.sub"), 0, ref y, ContentWidth, color: SystemColors.GrayText, gap: 6);
        var box = new TextBox { Location = new Point(0, y + 2), Width = 320 };
        var go = MakeButton(Loc.T("egg.recite.go"), box.Right + 8, y);
        y = go.Bottom + 10;
        var reply = new Label
        {
            AutoSize = false, UseMnemonic = false, Location = new Point(0, y),
            Size = Measure("X\nX", Font, ContentWidth),
        };
        go.Click += (_, _) => { reply.Text = Judge(box.Text); box.Focus(); box.SelectAll(); };
        // Enter in the box answers instead of closing the dialog
        box.Enter += (_, _) => AcceptButton = go;
        box.Leave += (_, _) => AcceptButton = _ok;
        p.Controls.AddRange(new Control[] { box, go, reply });
        p.Height = reply.Bottom;
        return p;
    }

    internal static string Judge(string input)
    {
        var t = new string(input.Where(c => !char.IsWhiteSpace(c)).ToArray());
        if (t.Length == 0) return "";
        var recited = t.Length > 3 && (t[..2] is "3." or "3," || t.StartsWith("31") && t.All(char.IsDigit));
        if (recited)
        {
            var dec = t[1] is '.' or ',' ? t[2..] : t[1..];
            var ok = 0;
            while (ok < dec.Length && ok < PiDecimals.Length && dec[ok] == PiDecimals[ok]) ok++;
            if (ok >= PiDecimals.Length) return Loc.T("egg.recite.all", PiDecimals.Length);
            return Loc.T(ok == dec.Length ? "egg.recite.right" : "egg.recite.wrong", ok) + " " + Comment(ok);
        }
        return int.TryParse(t, out var n) && n >= 0 ? Comment(n) : Loc.T("egg.recite.huh");
    }

    private static string Comment(int n) => Loc.T(n switch
    {
        0 => "egg.c.0",
        <= 3 => "egg.c.3",
        <= 10 => "egg.c.10",
        <= 39 => "egg.c.39",
        <= 199 => "egg.c.199",
        _ => "egg.c.max",
    });

    /// <summary>March 14: the π icon wears a party hat and there is confetti.</summary>
    private Panel PiDayEgg()
    {
        _icon.PartyHat = true;
        var p = new ConfettiPanel { Width = ContentWidth, Height = 84 };
        var big = Own(new Font(Font.FontFamily, 20f, FontStyle.Bold));
        var head = Loc.T("egg.piday");
        var sub = Loc.T("egg.piday.sub");
        var hs = TextRenderer.MeasureText(head, big);
        var ss = TextRenderer.MeasureText(sub, Font);
        var top = (p.Height - hs.Height - ss.Height - 2) / 2;
        var l1 = new Label
        {
            Text = head, Font = big, AutoSize = false, Size = hs, UseMnemonic = false, BackColor = Color.Transparent,
            ForeColor = Color.FromArgb(214, 51, 132), Location = new Point((ContentWidth - hs.Width) / 2, top),
        };
        var l2 = new Label
        {
            Text = sub, AutoSize = false, Size = ss, UseMnemonic = false, BackColor = Color.Transparent,
            Location = new Point((ContentWidth - ss.Width) / 2, l1.Bottom + 2),
        };
        p.Controls.Add(l1);
        p.Controls.Add(l2);
        var keepClear = Rectangle.Union(l1.Bounds, l2.Bounds);
        keepClear.Inflate(14, 4);
        p.Scatter(keepClear);
        return p;
    }

    /// <summary>"Take me in circles": the π icon leaves its spot, travels once around a circle and comes back.</summary>
    private Panel CirclesEgg()
    {
        const int trackSize = 150;
        var p = new Panel { Width = ContentWidth, Height = trackSize };
        var go = MakeButton(Loc.T("egg.circle.go"), 0, 0);
        var textWidth = ContentWidth - trackSize - 16;
        var done = new Label { AutoSize = false, UseMnemonic = false, Location = new Point(0, go.Bottom + 14), Size = Measure("X\nX", Font, textWidth) };
        var track = new CircleTrack { Bounds = new Rectangle(ContentWidth - trackSize, 0, trackSize, trackSize), Image = _icon.Image };
        p.Controls.AddRange(new Control[] { go, done, track });

        long start = 0;
        const int duration = 2600;
        var anim = NewTimer(15, (t, _) =>
        {
            var f = Math.Min(1.0, (Environment.TickCount64 - start) / (double)duration);
            track.Progress = (float)((1 - Math.Cos(Math.PI * f)) / 2); // ease in and out
            if (f < 1) return;
            ((System.Windows.Forms.Timer)t!).Stop();
            track.Travelling = false;
            _icon.Visible = true;
            done.Text = Loc.T("egg.circle.done");
            go.Enabled = true;
        });
        go.Click += (_, _) =>
        {
            go.Enabled = false;
            done.Text = "";
            _icon.Visible = false; // it is out on the trip
            track.Travelling = true;
            track.Progress = 0;
            start = Environment.TickCount64;
            anim.Start();
        };
        return p;
    }

    /// <summary>A short message hidden as two-digit letter codes "in" π, with a hint and an optional reveal.</summary>
    private Panel HiddenMessageEgg()
    {
        var p = new Panel { Width = ContentWidth };
        var y = 0;
        AddLabel(p, Loc.T("egg.secret.head"), 0, ref y, ContentWidth, gap: 6);
        var msg = new string(Loc.T("egg.secret.msg").ToUpperInvariant().Where(c => c is ' ' or (>= 'A' and <= 'Z')).ToArray());
        var code = string.Join(" ", msg.Select(c => c == ' ' ? "00" : (c - 'A' + 1).ToString("00")));
        var mono = Own(new Font("Consolas", 10.5f));
        AddLabel(p, "3.14159 26535 89793 … " + code, 0, ref y, ContentWidth, mono, gap: 6);
        AddLabel(p, Loc.T("egg.secret.hint"), 0, ref y, ContentWidth, color: SystemColors.GrayText, gap: 8);

        var reveal = new LinkLabel { Text = Loc.T("egg.secret.reveal"), AutoSize = true, Location = new Point(0, y) };
        var decoded = new Label
        {
            AutoSize = false, UseMnemonic = false, Font = Own(new Font("Consolas", 10.5f, FontStyle.Bold)),
            Location = new Point(0, y), Size = Measure("→ " + msg, mono, ContentWidth), Visible = false,
        };
        var shown = 0;
        var typing = NewTimer(90, (t, _) =>
        {
            decoded.Text = "→ " + msg[..++shown];
            if (shown >= msg.Length) ((System.Windows.Forms.Timer)t!).Stop();
        });
        reveal.LinkClicked += (_, _) => { reveal.Visible = false; decoded.Visible = true; typing.Start(); };
        p.Controls.Add(reveal);
        p.Controls.Add(decoded);
        p.Height = Math.Max(reveal.Bottom, decoded.Bottom);
        return p;
    }

    // ---------------------------------------------------------------- helpers

    private T Own<T>(T item) where T : IDisposable { _owned.Add(item); return item; }

    private System.Windows.Forms.Timer NewTimer(int ms, EventHandler tick)
    {
        var t = new System.Windows.Forms.Timer { Interval = ms };
        t.Tick += tick;
        _timers.Add(t);
        return t;
    }

    private static Size Measure(string text, Font font, int width)
    {
        var s = TextRenderer.MeasureText(text, font, new Size(width, int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        return new Size(width, s.Height + 2);
    }

    /// <summary>Adds a word-wrapping label at (x, y) and moves y below it.</summary>
    private Label AddLabel(Control parent, string text, int x, ref int y, int width, Font? font = null, Color? color = null, int gap = 0)
    {
        var l = new Label { Text = text, AutoSize = false, UseMnemonic = false, Location = new Point(x, y) };
        if (font != null) l.Font = font;
        if (color != null) l.ForeColor = color.Value;
        l.Size = Measure(text, font ?? Font, width);
        parent.Controls.Add(l);
        y = l.Bottom + gap;
        return l;
    }

    private Button MakeButton(string text, int x, int y) => new()
    {
        Text = text, UseMnemonic = false, Location = new Point(x, y),
        Size = new Size(Math.Max(110, TextRenderer.MeasureText(text, Font).Width + 28), 30),
    };

    private static Bitmap? LoadAppImage()
    {
        try
        {
            using var s = typeof(AboutDialog).Assembly.GetManifestResourceStream("app.ico");
            if (s != null) { using var ico = new Icon(s, 256, 256); return ico.ToBitmap(); }
        }
        catch { /* fall back to the exe's icon below */ }
        try { return Icon.ExtractAssociatedIcon(Application.ExecutablePath)?.ToBitmap(); }
        catch { return null; }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        foreach (var t in _timers) { t.Stop(); t.Dispose(); }
        base.OnFormClosed(e);
        foreach (var d in _owned) d.Dispose();
    }

    // ---------------------------------------------------------------- custom-drawn bits

    /// <summary>The π icon; can hop (<see cref="Lift"/>) and wear a party hat (drawn in the room above it).</summary>
    private sealed class IconView : Control
    {
        public const int HatRoom = 24;
        private bool _hat;
        private int _lift;

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public Image? Image { get; set; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool PartyHat { get => _hat; set { _hat = value; Invalidate(); } }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public int Lift { get => _lift; set { _lift = value; Invalidate(); } }

        public IconView()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Image == null) return;
            var g = e.Graphics;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var s = Width;
            var r = new Rectangle(0, Height - s - _lift, s, s);
            g.DrawImage(Image, r);
            if (_hat) DrawHat(g, r);
        }

        private static void DrawHat(Graphics g, Rectangle r)
        {
            var s = r.Width;
            var state = g.Save();
            g.TranslateTransform(r.X + 0.64f * s, r.Y + 0.24f * s); // sits on the folder's back flap
            g.RotateTransform(14);
            float half = 0.15f * s, h = 0.36f * s;
            using var cone = new GraphicsPath();
            cone.AddPolygon(new[] { new PointF(-half, 0), new PointF(half, 0), new PointF(0, -h) });
            using (var fill = new SolidBrush(Color.FromArgb(214, 51, 132))) g.FillPath(fill, cone);
            g.SetClip(cone);
            using (var stripe = new SolidBrush(Color.FromArgb(255, 214, 64)))
                for (var i = 1; i <= 3; i++) g.FillRectangle(stripe, -half, -h * i / 4f - 0.03f * s, 2 * half, 0.05f * s);
            g.ResetClip();
            using (var edge = new Pen(Color.FromArgb(120, 20, 70), 1.2f)) g.DrawPath(edge, cone);
            using (var pom = new SolidBrush(Color.White)) g.FillEllipse(pom, -0.05f * s, -h - 0.05f * s, 0.1f * s, 0.1f * s);
            using (var pomEdge = new Pen(Color.FromArgb(255, 214, 64), 1.5f)) g.DrawEllipse(pomEdge, -0.05f * s, -h - 0.05f * s, 0.1f * s, 0.1f * s);
            g.Restore(state);
        }
    }

    /// <summary>A circle the π icon travels around; the path it has covered is traced, and "2π" appears at the end.</summary>
    private sealed class CircleTrack : Control
    {
        private float _progress;
        private bool _travelling, _finished;

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public Image? Image { get; set; }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public float Progress { get => _progress; set { _progress = value; Invalidate(); } }
        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public bool Travelling
        {
            get => _travelling;
            set { _travelling = value; if (!value) _finished = true; else _finished = false; Invalidate(); }
        }

        public CircleTrack()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            const int icon = 34;
            var c = new PointF(Width / 2f, Height / 2f);
            var rad = Math.Min(Width, Height) / 2f - icon / 2f - 2;
            var box = new RectangleF(c.X - rad, c.Y - rad, 2 * rad, 2 * rad);

            using (var dashed = new Pen(SystemColors.GrayText, 1.5f) { DashStyle = DashStyle.Dash }) g.DrawEllipse(dashed, box);
            if (_progress > 0)
                using (var trace = new Pen(SystemColors.Highlight, 3f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(trace, box, -90, 360 * _progress);

            if (_finished)
            {
                using var f = new Font(Font.FontFamily, 18f, FontStyle.Bold);
                TextRenderer.DrawText(g, "2π", f, Rectangle.Round(box), SystemColors.Highlight,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            }

            var a = (-90 + 360 * _progress) * Math.PI / 180;
            var pos = new PointF(c.X + rad * (float)Math.Cos(a), c.Y + rad * (float)Math.Sin(a));
            if (_travelling && Image != null)
                g.DrawImage(Image, pos.X - icon / 2f, pos.Y - icon / 2f, icon, icon);
            else
                using (var dot = new SolidBrush(SystemColors.Highlight)) g.FillEllipse(dot, pos.X - 4, pos.Y - 4, 8, 8);
        }
    }

    /// <summary>Panel with a sprinkle of confetti, kept clear of the greeting.</summary>
    private sealed class ConfettiPanel : Panel
    {
        private readonly List<(RectangleF Rect, float Angle, Color Color)> _bits = new();

        public ConfettiPanel() => DoubleBuffered = true;

        public void Scatter(Rectangle keepClear)
        {
            var rnd = new Random(314);
            Color[] colours = { Color.FromArgb(214, 51, 132), Color.FromArgb(255, 193, 7), Color.FromArgb(0, 150, 136), Color.FromArgb(63, 81, 181), Color.FromArgb(244, 81, 30) };
            for (var tries = 0; _bits.Count < 70 && tries < 2000; tries++)
            {
                var r = new RectangleF(rnd.Next(4, Width - 12), rnd.Next(4, Height - 10), rnd.Next(4, 9), rnd.Next(3, 6));
                if (r.IntersectsWith(keepClear)) continue;
                _bits.Add((r, rnd.Next(0, 180), colours[rnd.Next(colours.Length)]));
            }
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            foreach (var (r, angle, colour) in _bits)
            {
                var state = g.Save();
                g.TranslateTransform(r.X + r.Width / 2, r.Y + r.Height / 2);
                g.RotateTransform(angle);
                using var b = new SolidBrush(colour);
                g.FillRectangle(b, -r.Width / 2, -r.Height / 2, r.Width, r.Height);
                g.Restore(state);
            }
        }
    }
}
