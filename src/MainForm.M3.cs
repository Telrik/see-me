using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace SeeMe;

// ============================================================================
//  Material 3 design system for See Me (dark scheme).
//  Tonal palette generated from the See Me indigo seed #6366F1, the M3 type
//  scale, shape scale and state layers. Segoe UI Variable stands in for Roboto
//  (M3 allows swapping the plain/brand typeface); glyphs are Material Icons.
// ============================================================================
internal static class M3
{
    static Color Hex(int rgb) => Color.FromArgb(255, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);

    // ---- color roles ----
    public static readonly Color Primary = Hex(0xBFC2FF);
    public static readonly Color OnPrimary = Hex(0x272B7A);
    public static readonly Color PrimaryContainer = Hex(0x3E4492);
    public static readonly Color OnPrimaryContainer = Hex(0xE0E0FF);
    public static readonly Color SecondaryContainer = Hex(0x44465C);
    public static readonly Color OnSecondaryContainer = Hex(0xE0E1F9);
    public static readonly Color Surface = Hex(0x121318);
    public static readonly Color SurfaceContainerLow = Hex(0x1A1B21);
    public static readonly Color SurfaceContainer = Hex(0x1F1F25);
    public static readonly Color SurfaceContainerHigh = Hex(0x292A2F);
    public static readonly Color SurfaceContainerHighest = Hex(0x34343A);
    public static readonly Color OnSurface = Hex(0xE3E1E9);
    public static readonly Color OnSurfaceVariant = Hex(0xC6C5D0);
    public static readonly Color Outline = Hex(0x90909A);
    public static readonly Color OutlineVariant = Hex(0x46464F);

    // ---- status colors (M3 extended colors: color / container / on-container) ----
    public static readonly Color Watch = Hex(0x7ADB9A), WatchContainer = Hex(0x0E5130), OnWatchContainer = Hex(0x96F7B5);
    public static readonly Color Away = Hex(0xE9C349), AwayContainer = Hex(0x544300), OnAwayContainer = Hex(0xFFE08A);
    public static readonly Color Side = Hex(0xFFB68D), SideContainer = Hex(0x723400), OnSideContainer = Hex(0xFFDBC9);
    public static readonly Color Off = Hex(0x8F8F99);

    public static (Color container, Color on, string glyph) StatusStyle(Color status)
    {
        int a = status.ToArgb();
        if (a == Watch.ToArgb()) return (WatchContainer, OnWatchContainer, IcVisibility);
        if (a == Away.ToArgb()) return (AwayContainer, OnAwayContainer, IcFace);
        if (a == Side.ToArgb()) return (SideContainer, OnSideContainer, IcPerson);
        if (a == Primary.ToArgb()) return (PrimaryContainer, OnPrimaryContainer, IcFocus);
        return (SurfaceContainerHighest, OnSurface, IcVisibilityOff);
    }

    // ---- state layers ----
    public const double HoverLayer = 0.08, PressLayer = 0.12, DisabledContainer = 0.12, DisabledContent = 0.38;

    public static Color Blend(Color bottom, Color top, double amount) => Color.FromArgb(255,
        (int)Math.Round(bottom.R + (top.R - bottom.R) * amount),
        (int)Math.Round(bottom.G + (top.G - bottom.G) * amount),
        (int)Math.Round(bottom.B + (top.B - bottom.B) * amount));

    // ---- shape scale ----
    public const float ShapeXS = 4, ShapeS = 8, ShapeM = 12, ShapeL = 16;

    // ---- type scale (px sizes, so text and pixel layout scale together) ----
    static readonly HashSet<string> Installed = LoadInstalled();

    static HashSet<string> LoadInstalled()
    {
        try
        {
            using var fc = new InstalledFontCollection();
            return fc.Families.Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        }
        catch { return new HashSet<string>(StringComparer.OrdinalIgnoreCase); }
    }

    static Font Type(float px, bool medium, bool display = false)
    {
        string family = medium ? "Segoe UI Variable Text Semibold"
                      : display ? "Segoe UI Variable Display" : "Segoe UI Variable Text";
        string fallback = medium ? "Segoe UI Semibold" : "Segoe UI";
        return new Font(Installed.Contains(family) ? family : fallback, px, FontStyle.Regular, GraphicsUnit.Pixel);
    }

    public static readonly Font TitleLarge = Type(22, medium: false, display: true);
    public static readonly Font TitleMedium = Type(16, medium: true);
    public static readonly Font TitleSmall = Type(14, medium: true);
    public static readonly Font BodyLarge = Type(16, medium: false);
    public static readonly Font BodyMedium = Type(14, medium: false);
    public static readonly Font BodySmall = Type(12, medium: false);
    public static readonly Font LabelLarge = Type(14, medium: true);
    public static readonly Font LabelMedium = Type(12, medium: true);

    // ---- Material Icons ----
    public const string IcPlay = "", IcStop = "", IcFocus = "", IcVideocam = "",
        IcCheck = "", IcDropDown = "", IcHistory = "", IcMusic = "",
        IcVisibility = "", IcVisibilityOff = "", IcFace = "", IcPerson = "",
        IcRotation = "", IcTune = "";

    static PrivateFontCollection? _iconFonts;
    static readonly FontFamily? IconFamily = LoadIconFamily();
    static readonly Dictionary<float, Font> IconCache = new();

    static FontFamily? LoadIconFamily()
    {
        try
        {
            // the font is compiled into the exe; GDI+ needs it in memory that never moves
            // or frees, so it gets an unmanaged copy for the life of the process
            using var s = AppPaths.Resource("MaterialIcons-Regular.ttf");
            if (s == null) return null;
            var bytes = new byte[s.Length];
            s.ReadExactly(bytes);
            IntPtr mem = System.Runtime.InteropServices.Marshal.AllocCoTaskMem(bytes.Length);
            System.Runtime.InteropServices.Marshal.Copy(bytes, 0, mem, bytes.Length);
            _iconFonts = new PrivateFontCollection();
            _iconFonts.AddMemoryFont(mem, bytes.Length);
            return _iconFonts.Families.Length > 0 ? _iconFonts.Families[0] : null;
        }
        catch { return null; }
    }

    public static Font? IconFont(float px)
    {
        if (IconFamily == null) return null;
        lock (IconCache)
        {
            if (!IconCache.TryGetValue(px, out var font))
                IconCache[px] = font = new Font(IconFamily, px, FontStyle.Regular, GraphicsUnit.Pixel);
            return font;
        }
    }

    // ---- drawing helpers ----
    public static void Prepare(Graphics g)
    {
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
    }

    public static GraphicsPath Round(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        if (r.Width <= 0 || r.Height <= 0) return path;   // collapsed (window shrunk) → safe no-op
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d < 1) { path.AddRectangle(r); return path; }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void Fill(Graphics g, RectangleF r, float radius, Color c)
    {
        using var path = Round(r, radius);
        using var brush = new SolidBrush(c);
        g.FillPath(brush, path);
    }

    public static void Stroke(Graphics g, RectangleF r, float radius, Color c, float width = 1f)
    {
        var inset = RectangleF.Inflate(r, -width / 2, -width / 2);
        using var path = Round(inset, radius - width / 2);
        using var pen = new Pen(c, width);
        g.DrawPath(pen, path);
    }

    public static SizeF Measure(Graphics g, string s, Font f) =>
        string.IsNullOrEmpty(s) ? SizeF.Empty : g.MeasureString(s, f, PointF.Empty, StringFormat.GenericTypographic);

    public static void Text(Graphics g, string s, Font f, Color c, RectangleF r,
        StringAlignment h = StringAlignment.Near, StringAlignment v = StringAlignment.Center, bool wrap = false)
    {
        if (string.IsNullOrEmpty(s) || r.Width <= 0 || r.Height <= 0) return;
        using var brush = new SolidBrush(c);
        using var sf = new StringFormat(StringFormat.GenericTypographic)
        {
            Alignment = h, LineAlignment = v, Trimming = StringTrimming.EllipsisCharacter,
        };
        sf.FormatFlags &= ~StringFormatFlags.NoClip;
        if (!wrap) sf.FormatFlags |= StringFormatFlags.NoWrap;
        g.DrawString(s, f, brush, r, sf);
    }

    public static void Glyph(Graphics g, string glyph, float px, Color c, RectangleF r)
    {
        var font = IconFont(px);
        if (font == null || r.Width <= 0 || r.Height <= 0) return;
        var old = g.TextRenderingHint;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        using var brush = new SolidBrush(c);
        using var sf = new StringFormat(StringFormat.GenericTypographic)
        {
            Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center,
        };
        sf.FormatFlags |= StringFormatFlags.NoWrap;
        g.DrawString(glyph, font, brush, r, sf);
        g.TextRenderingHint = old;
    }

    // ---- window chrome (Windows 11 DWM) ----
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    static void Dwm(IntPtr hwnd, int attr, int value)
    {
        try { DwmSetWindowAttribute(hwnd, attr, ref value, sizeof(int)); } catch { }
    }

    static int ColorRef(Color c) => c.R | (c.G << 8) | (c.B << 16);

    public static void StyleWindow(IntPtr hwnd)
    {
        Dwm(hwnd, 20, 1);                               // DWMWA_USE_IMMERSIVE_DARK_MODE
        Dwm(hwnd, 35, ColorRef(Surface));               // DWMWA_CAPTION_COLOR
        Dwm(hwnd, 36, ColorRef(OnSurface));             // DWMWA_TEXT_COLOR
        Dwm(hwnd, 34, ColorRef(SurfaceContainerHigh));  // DWMWA_BORDER_COLOR
    }

    // ---- M3 menu (tray + dropdowns) ----
    public static ContextMenuStrip Menu()
    {
        var menu = new ContextMenuStrip
        {
            Renderer = new MenuRenderer(),
            BackColor = SurfaceContainer,
            ForeColor = OnSurface,
            Font = BodyMedium,
            ShowImageMargin = false,
            ShowCheckMargin = true,
            Padding = new Padding(0, 6, 0, 6),
        };
        menu.ItemAdded += (_, e) =>
        {
            if (e.Item is ToolStripMenuItem) e.Item.Padding = new Padding(4, 8, 12, 8);
            if (e.Item != null) e.Item.ForeColor = OnSurface;
        };
        menu.Opened += (_, _) => Dwm(menu.Handle, 33, 2);   // DWMWA_WINDOW_CORNER_PREFERENCE = round
        return menu;
    }

    sealed class MenuRenderer : ToolStripProfessionalRenderer
    {
        public MenuRenderer() : base(new MenuColors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? OnSurface : Blend(SurfaceContainer, OnSurface, DisabledContent);
            base.OnRenderItemText(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            if (IconFont(18) == null) { base.OnRenderItemCheck(e); return; }
            var r = e.ImageRectangle;
            Glyph(e.Graphics, IcCheck, 18, Primary, new RectangleF(r.X - 3, r.Y - 3, r.Width + 6, r.Height + 6));
        }
    }

    sealed class MenuColors : ProfessionalColorTable
    {
        static readonly Color Hover = Blend(SurfaceContainer, OnSurface, HoverLayer);
        public override Color ToolStripDropDownBackground => SurfaceContainer;
        public override Color ImageMarginGradientBegin => SurfaceContainer;
        public override Color ImageMarginGradientMiddle => SurfaceContainer;
        public override Color ImageMarginGradientEnd => SurfaceContainer;
        public override Color MenuBorder => SurfaceContainer;
        public override Color MenuItemBorder => Hover;
        public override Color MenuItemSelected => Hover;
        public override Color SeparatorDark => OutlineVariant;
        public override Color SeparatorLight => SurfaceContainer;
        public override Color CheckBackground => SurfaceContainer;
        public override Color CheckSelectedBackground => Hover;
        public override Color CheckPressedBackground => Hover;
    }
}

// ============================================================================
//  Base control: flicker-free custom painting + M3 hover/pressed state layers
// ============================================================================
internal abstract class M3Control : Control
{
    protected bool Hovered, Pressed;

    protected M3Control(bool interactive)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = M3.Surface;
        ForeColor = M3.OnSurface;
        if (interactive) Cursor = Cursors.Hand;
    }

    protected double StateLayer => !Enabled ? 0 : Pressed ? M3.PressLayer : Hovered ? M3.HoverLayer : 0;

    protected override void OnMouseEnter(EventArgs e) { Hovered = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { Hovered = Pressed = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) { Pressed = true; Invalidate(); }
        base.OnMouseDown(e);
    }
    protected override void OnMouseUp(MouseEventArgs e) { Pressed = false; Invalidate(); base.OnMouseUp(e); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
}

// ---- common buttons: filled / tonal / outlined, 40 px, full (pill) shape ----
internal sealed class M3Button : M3Control
{
    public enum Kind { Filled, Tonal, Outlined }
    public Kind Style = Kind.Filled;
    public string Caption = "";
    public string? Glyph;

    public M3Button() : base(interactive: true) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        M3.Prepare(g);
        const float h = 40;
        var r = new RectangleF(0, (Height - h) / 2f, Width, h);

        Color container = Style switch
        {
            Kind.Filled => M3.Primary,
            Kind.Tonal => M3.SecondaryContainer,
            _ => M3.Surface,
        };
        Color content = Style switch
        {
            Kind.Filled => M3.OnPrimary,
            Kind.Tonal => M3.OnSecondaryContainer,
            _ => M3.Primary,
        };
        if (!Enabled)
        {
            container = Style == Kind.Outlined ? M3.Surface : M3.Blend(M3.Surface, M3.OnSurface, M3.DisabledContainer);
            content = M3.Blend(M3.Surface, M3.OnSurface, M3.DisabledContent);
        }

        M3.Fill(g, r, h / 2, M3.Blend(container, content, StateLayer));
        if (Style == Kind.Outlined)
            M3.Stroke(g, r, h / 2, Enabled ? M3.Outline : M3.Blend(M3.Surface, M3.OnSurface, M3.DisabledContainer));

        // icon (18) + 8 px gap + label, centred as one group
        bool icon = Glyph != null && M3.IconFont(18) != null;
        float labelW = M3.Measure(g, Caption, M3.LabelLarge).Width;
        float groupW = labelW + (icon ? 26 : 0);
        float x = r.X + (r.Width - groupW) / 2;
        if (icon)
        {
            M3.Glyph(g, Glyph!, 18, content, new RectangleF(x - 3, r.Y, 24, h));
            x += 26;
        }
        M3.Text(g, Caption, M3.LabelLarge, content, new RectangleF(x, r.Y, Math.Max(labelW + 4, r.Right - x), h));
    }
}

// ---- switch: 52×32 track, handle grows when selected / pressed, check icon ----
internal sealed class M3Switch : M3Control
{
    public string Caption = "";
    bool _checked;

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => _checked;
        set { if (_checked != value) { _checked = value; Invalidate(); CheckedChanged?.Invoke(); } }
    }
    public event Action? CheckedChanged;

    public M3Switch() : base(interactive: true) { Click += (_, _) => Checked = !Checked; }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        M3.Prepare(g);
        const float tw = 52, th = 32;
        float tx = 6, ty = (Height - th) / 2f;
        var track = new RectangleF(tx, ty, tw, th);

        if (_checked) M3.Fill(g, track, th / 2, M3.Primary);
        else
        {
            M3.Fill(g, track, th / 2, M3.SurfaceContainerHighest);
            M3.Stroke(g, track, th / 2, M3.Outline, 2f);
        }

        float cx = _checked ? tx + tw - th / 2 : tx + th / 2;
        float cy = ty + th / 2;

        if (StateLayer > 0)   // 40 px state-layer halo around the handle
        {
            using var halo = new SolidBrush(Color.FromArgb((int)(255 * StateLayer), _checked ? M3.Primary : M3.OnSurface));
            g.FillEllipse(halo, cx - 20, cy - 20, 40, 40);
        }

        float d = Pressed ? 28 : _checked ? 24 : 16;
        var handle = _checked ? M3.OnPrimary : Hovered ? M3.OnSurfaceVariant : M3.Outline;
        using (var b = new SolidBrush(handle))
            g.FillEllipse(b, cx - d / 2, cy - d / 2, d, d);
        if (_checked)
            M3.Glyph(g, M3.IcCheck, 16, M3.OnPrimaryContainer, new RectangleF(cx - 10, cy - 10, 20, 20));

        float lx = tx + tw + 14;
        M3.Text(g, Caption, M3.BodyLarge, M3.OnSurface, new RectangleF(lx, 0, Width - lx, Height));
    }
}

// ---- outlined select (exposed dropdown menu) ----
internal sealed class M3Select : M3Control
{
    public string Label = "";
    public readonly List<string> Items = new();
    int _selected = -1;
    bool _open;

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public int SelectedIndex
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            Invalidate();
            SelectedIndexChanged?.Invoke(this, EventArgs.Empty);
        }
    }
    public event EventHandler? SelectedIndexChanged;

    public M3Select() : base(interactive: true) { }

    protected override void OnClick(EventArgs e)
    {
        base.OnClick(e);
        if (Items.Count == 0) return;
        var menu = M3.Menu();
        for (int i = 0; i < Items.Count; i++)
        {
            int idx = i;
            var item = new ToolStripMenuItem(Items[i]) { Checked = i == _selected };
            item.Click += (_, _) => SelectedIndex = idx;
            menu.Items.Add(item);
        }
        menu.MinimumSize = new Size(Width, 0);
        menu.Closed += (_, _) =>
        {
            _open = false;
            Invalidate();
            BeginInvoke(menu.Dispose);
        };
        _open = true;
        Invalidate();
        menu.Show(this, new Point(0, Height - 2));
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        M3.Prepare(g);
        const float fh = 44;
        var field = new RectangleF(1, (Height - fh) / 2f + 3, Width - 2, fh);
        var border = _open ? M3.Primary : Hovered ? M3.OnSurface : M3.Outline;
        M3.Stroke(g, field, M3.ShapeXS, border, _open ? 2f : 1f);

        if (!string.IsNullOrEmpty(Label))   // floating label notched into the outline
        {
            float lw = M3.Measure(g, Label, M3.BodySmall).Width;
            var notch = new RectangleF(field.X + 12, field.Y - 8, lw + 8, 16);
            using (var bg = new SolidBrush(BackColor)) g.FillRectangle(bg, notch);
            M3.Text(g, Label, M3.BodySmall, _open ? M3.Primary : M3.OnSurfaceVariant,
                new RectangleF(notch.X + 4, notch.Y, lw + 4, notch.Height));
        }

        string value = _selected >= 0 && _selected < Items.Count ? Items[_selected] : "—";
        M3.Text(g, value, M3.BodyLarge, M3.OnSurface, new RectangleF(field.X + 16, field.Y, field.Width - 56, field.Height));
        M3.Glyph(g, M3.IcDropDown, 24, M3.OnSurfaceVariant, new RectangleF(field.Right - 40, field.Y, 32, field.Height));
    }
}

// ---- small top app bar: logo, title, live dot, stats, media assist chip ----
internal sealed class M3AppBar : M3Control
{
    public string Title = "See Me", Subtitle = "";
    public string MediaText = "No media", Stats = "";
    public bool MediaPlaying;
    public Color Dot = M3.Off;
    Bitmap? _logo;

    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Icon? AppIcon
    {
        set { _logo?.Dispose(); _logo = value?.ToBitmap(); Invalidate(); }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _logo?.Dispose();
        base.Dispose(disposing);
    }

    public M3AppBar() : base(interactive: false) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        M3.Prepare(g);
        float cy = Height / 2f;
        float x = 0;

        if (_logo != null)
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(_logo, new RectangleF(x, cy - 20, 40, 40));
            x += 52;
        }

        float tw = M3.Measure(g, Title, M3.TitleLarge).Width;
        M3.Text(g, Title, M3.TitleLarge, M3.OnSurface, new RectangleF(x, 0, tw + 6, Height));
        x += tw + 10;
        float sw = M3.Measure(g, Subtitle, M3.TitleLarge).Width;
        M3.Text(g, Subtitle, M3.TitleLarge, M3.OnSurfaceVariant, new RectangleF(x, 0, sw + 6, Height));
        x += sw + 14;
        using (var dot = new SolidBrush(Dot)) g.FillEllipse(dot, x, cy - 4, 8, 8);

        // trailing: media assist chip at the far right, stats to its left
        float chipTextW = M3.Measure(g, MediaText, M3.LabelLarge).Width;
        float chipW = 8 + 18 + 8 + chipTextW + 16;
        var chip = new RectangleF(Width - chipW, cy - 16, chipW, 32);
        if (MediaPlaying) M3.Fill(g, chip, M3.ShapeS, M3.SecondaryContainer);
        else M3.Stroke(g, chip, M3.ShapeS, M3.OutlineVariant);
        M3.Glyph(g, M3.IcMusic, 18, MediaPlaying ? M3.OnSecondaryContainer : M3.Primary,
            new RectangleF(chip.X + 5, chip.Y, 24, chip.Height));
        M3.Text(g, MediaText, M3.LabelLarge, MediaPlaying ? M3.OnSecondaryContainer : M3.OnSurfaceVariant,
            new RectangleF(chip.X + 34, chip.Y, chipTextW + 6, chip.Height));

        float statsW = M3.Measure(g, Stats, M3.LabelLarge).Width;
        M3.Text(g, Stats, M3.LabelLarge, M3.OnSurfaceVariant,
            new RectangleF(chip.X - 20 - statsW - 4, 0, statsW + 6, Height));
    }
}

// ---- camera feed in an elevated card with rounded media corners ----
internal sealed class VideoView : M3Control
{
    Image? _image;
    [System.ComponentModel.DesignerSerializationVisibility(
        System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    public Image? Image
    {
        get => _image;
        set { _image = value; Invalidate(); }
    }
    public string Placeholder = "Starting camera…";

    public VideoView() : base(interactive: false) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        M3.Prepare(g);
        M3.Fill(g, new RectangleF(0, 0, Width, Height), M3.ShapeL, M3.SurfaceContainerLow);

        var img = _image;
        if (img == null)
        {
            float cx = Width / 2f, cy = Height / 2f - 34;
            using var center = new SolidBrush(M3.PrimaryContainer);
            using var orbit = new Pen(Color.FromArgb(52, M3.Primary), 1.5f);
            using var tick = new Pen(M3.Primary, 3f) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.FillEllipse(center, cx - 40, cy - 40, 80, 80);
            g.DrawEllipse(orbit, cx - 53, cy - 53, 106, 106);
            foreach (int angle in new[] { 15, 195 }) g.DrawArc(tick, cx - 53, cy - 53, 106, 106, angle, 55);
            M3.Glyph(g, M3.IcVideocam, 38, M3.OnPrimaryContainer, new RectangleF(0, cy - 26, Width, 52));
            M3.Text(g, Placeholder, M3.TitleMedium, M3.OnSurface,
                new RectangleF(0, cy + 77, Width, 24), StringAlignment.Center);
            M3.Text(g, "Frames are processed on this PC", M3.BodyMedium, M3.OnSurfaceVariant,
                new RectangleF(0, cy + 107, Width, 20), StringAlignment.Center);
            return;
        }

        const float inset = 12;
        float aw = Width - inset * 2, ah = Height - inset * 2;
        if (aw <= 0 || ah <= 0) return;
        RectangleF fit;
        try
        {
            float s = Math.Min(aw / img.Width, ah / img.Height);
            fit = new RectangleF(inset + (aw - img.Width * s) / 2, inset + (ah - img.Height * s) / 2,
                img.Width * s, img.Height * s);
            g.InterpolationMode = InterpolationMode.Bilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            g.DrawImage(img, fit);
        }
        catch { return; }   // frame was swapped/disposed mid-paint — next frame repaints

        // smooth rounded media corners: paint the card colour over the square corners
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        using var mask = new GraphicsPath(FillMode.Alternate);
        mask.AddRectangle(RectangleF.Inflate(fit, 1, 1));
        using (var round = M3.Round(fit, M3.ShapeM)) mask.AddPath(round, false);
        using var cardBrush = new SolidBrush(M3.SurfaceContainerLow);
        g.FillPath(cardBrush, mask);
    }
}

// ============================================================================
//  Status column: status card · head pose card (gaze pad + meters) · signal chips
// ============================================================================
internal sealed class Dashboard : M3Control
{
    public bool Running, Present, HaveAngles;
    public float Yaw, Pitch, Roll;
    public string Headline = "Starting…";
    public Color StateColor = M3.Off;
    public bool Watching, LookLeft, LookRight, Up, Down, Side, MouthOpen, Body;
    public int Gesture;   // 0 none, 1 fist, 2 V, 3 open

    const float Gap = 12, Pad = 16, HeaderH = 24;

    public Dashboard() : base(interactive: false) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        M3.Prepare(g);
        float w = Width;

        // ---- status card: filled with the state's container colour ----
        var (container, onContainer, glyph) = M3.StatusStyle(StateColor);
        var status = new RectangleF(0, 0, w, 88);
        M3.Fill(g, status, M3.ShapeL, container);
        M3.Glyph(g, glyph, 24, onContainer, new RectangleF(Pad - 4, 0, 32, status.Height));
        float hx = Pad + 36;
        M3.Text(g, "Status", M3.LabelMedium, M3.Blend(container, onContainer, 0.75),
            new RectangleF(hx, 14, w - hx - Pad, 18));
        var headRect = new RectangleF(hx, 32, w - hx - Pad, 46);
        bool fits = M3.Measure(g, Headline, M3.TitleLarge).Width <= headRect.Width;
        M3.Text(g, Headline, fits ? M3.TitleLarge : M3.TitleMedium, onContainer, headRect,
            StringAlignment.Near, fits ? StringAlignment.Center : StringAlignment.Near, wrap: !fits);

        // ---- signal chips: lay out first so the pose card can take what's left ----
        var chips = new (string label, bool on)[]
        {
            ("Body", Body), ("Watching", Watching), ("Left", LookLeft), ("Right", LookRight),
            ("Up", Up), ("Down", Down), ("Side", Side), ("Mouth", MouthOpen),
            ("V sign", Gesture == 2), ("Palm", Gesture == 3),
        };
        float innerW = w - Pad * 2;
        var chipRects = new List<RectangleF>();
        float cx = 0;
        int row = 0;
        foreach (var (label, _) in chips)
        {
            float cw = M3.Measure(g, label, M3.LabelLarge).Width + 32;
            if (cx > 0 && cx + cw > innerW) { cx = 0; row++; }
            chipRects.Add(new RectangleF(cx, row * 40, cw, 32));
            cx += cw + 8;
        }
        float chipsH = (row + 1) * 40 - 8;
        float signalsH = Pad + HeaderH + 12 + chipsH + Pad;

        // ---- head pose card: gaze pad size adapts to the available height ----
        float poseTop = status.Bottom + Gap;
        float chrome = Pad + HeaderH + 12 + Pad;
        float pad = Math.Clamp(Height - poseTop - Gap - signalsH - chrome, 90, 132);
        var pose = new RectangleF(0, poseTop, w, chrome + pad);
        M3.Fill(g, pose, M3.ShapeL, M3.SurfaceContainerLow);
        CardHeader(g, pose, M3.IcRotation, "Head pose");
        var padRect = new RectangleF(Pad, pose.Y + Pad + HeaderH + 12, pad, pad);
        DrawGazePad(g, padRect);
        float mx = padRect.Right + 16, mw = pose.Right - Pad - mx;
        float rowH = pad / 3f;
        DrawMeter(g, "Yaw", Yaw, 60f, mx, padRect.Y, mw, rowH);
        DrawMeter(g, "Pitch", Pitch, 45f, mx, padRect.Y + rowH, mw, rowH);
        DrawMeter(g, "Roll", Roll, 45f, mx, padRect.Y + rowH * 2, mw, rowH);

        // ---- signals card ----
        var signals = new RectangleF(0, pose.Bottom + Gap, w, signalsH);
        M3.Fill(g, signals, M3.ShapeL, M3.SurfaceContainerLow);
        CardHeader(g, signals, M3.IcTune, "Signals");
        float ox = signals.X + Pad, oy = signals.Y + Pad + HeaderH + 12;
        for (int i = 0; i < chips.Length; i++)
        {
            var r = chipRects[i];
            r.Offset(ox, oy);
            DrawChip(g, r, chips[i].label, chips[i].on);
        }
    }

    static void CardHeader(Graphics g, RectangleF card, string glyph, string title)
    {
        M3.Glyph(g, glyph, 20, M3.OnSurfaceVariant, new RectangleF(card.X + Pad - 2, card.Y + Pad, 24, HeaderH));
        M3.Text(g, title, M3.TitleSmall, M3.OnSurface,
            new RectangleF(card.X + Pad + 30, card.Y + Pad, card.Width - Pad * 2 - 30, HeaderH));
    }

    void DrawGazePad(Graphics g, RectangleF r)
    {
        M3.Fill(g, r, M3.ShapeM, M3.SurfaceContainerHigh);
        float midX = r.X + r.Width / 2, midY = r.Y + r.Height / 2;
        using (var grid = new Pen(M3.OutlineVariant))
        {
            g.DrawLine(grid, r.X + 10, midY, r.Right - 10, midY);
            g.DrawLine(grid, midX, r.Y + 10, midX, r.Bottom - 10);
            float rr = r.Width * 0.30f;
            g.DrawEllipse(grid, midX - rr, midY - rr, rr * 2, rr * 2);
        }

        if (!HaveAngles)
        {
            string msg = Present ? "No pose" : "No signal";
            var size = M3.Measure(g, msg, M3.LabelMedium);
            var pill = new RectangleF(midX - (size.Width + 20) / 2, midY - 12, size.Width + 20, 24);
            M3.Fill(g, pill, 12, M3.SurfaceContainerHigh);
            M3.Text(g, msg, M3.LabelMedium, M3.OnSurfaceVariant, pill, StringAlignment.Center);
            return;
        }

        float nx = Math.Clamp(Yaw / 40f, -1f, 1f), ny = Math.Clamp(Pitch / 30f, -1f, 1f);
        float half = r.Width / 2 - 14;
        float dx = midX + nx * half, dy = midY + ny * half;
        var dotColor = StateColor.ToArgb() == M3.Off.ToArgb() ? M3.Primary : StateColor;
        using (var halo = new SolidBrush(Color.FromArgb(56, dotColor)))
            g.FillEllipse(halo, dx - 14, dy - 14, 28, 28);
        using (var dot = new SolidBrush(dotColor))
            g.FillEllipse(dot, dx - 7, dy - 7, 14, 14);
    }

    void DrawMeter(Graphics g, string label, float value, float range, float x, float y, float w, float h)
    {
        float top = y + (h - 28) / 2;
        M3.Text(g, label, M3.BodySmall, M3.OnSurfaceVariant, new RectangleF(x, top, w / 2, 18));
        string val = HaveAngles ? $"{value:+0;-0;0}°" : "—";
        M3.Text(g, val, M3.LabelLarge, HaveAngles ? M3.OnSurface : M3.OnSurfaceVariant,
            new RectangleF(x + w / 2, top, w / 2, 18), StringAlignment.Far);

        float ty = top + 22, mid = x + w / 2;
        M3.Fill(g, new RectangleF(x, ty, w, 4), 2, M3.SurfaceContainerHighest);
        if (HaveAngles)
        {
            float len = Math.Clamp(value / range, -1f, 1f) * (w / 2);
            var fill = len >= 0 ? new RectangleF(mid, ty, len, 4) : new RectangleF(mid + len, ty, -len, 4);
            if (fill.Width >= 1) M3.Fill(g, fill, 2, M3.Primary);
        }
        using var tick = new SolidBrush(M3.Outline);
        g.FillRectangle(tick, mid - 1, ty - 3, 2, 10);
    }

    static void DrawChip(Graphics g, RectangleF r, string label, bool selected)
    {
        if (selected) M3.Fill(g, r, M3.ShapeS, M3.SecondaryContainer);
        else M3.Stroke(g, r, M3.ShapeS, M3.OutlineVariant);
        M3.Text(g, label, M3.LabelLarge, selected ? M3.OnSecondaryContainer : M3.OnSurfaceVariant,
            r, StringAlignment.Center);
    }
}

// ============================================================================
//  Activity list card (newest on top): status dot · text · trailing time
// ============================================================================
internal sealed class EventLog : M3Control
{
    public string Title = "Activity";
    public string Glyph = M3.IcHistory;
    readonly LinkedList<(DateTime t, string text, Color color)> _items = new();
    const int Max = 100;

    public EventLog() : base(interactive: false) { }

    public void Add(string text, Color color)
    {
        _items.AddFirst((DateTime.Now, text, color));
        while (_items.Count > Max) _items.RemoveLast();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        M3.Prepare(g);
        M3.Fill(g, new RectangleF(0, 0, Width, Height), M3.ShapeL, M3.SurfaceContainerLow);

        const float pad = 16, rowH = 30;
        M3.Glyph(g, Glyph, 20, M3.OnSurfaceVariant, new RectangleF(pad - 2, 12, 24, 24));
        M3.Text(g, Title, M3.TitleSmall, M3.OnSurface, new RectangleF(pad + 30, 12, Width - pad * 2 - 30, 24));

        float y = 46, right = Width - pad;
        if (_items.Count == 0)
        {
            M3.Text(g, "Nothing yet", M3.BodyMedium, M3.OnSurfaceVariant, new RectangleF(pad, y, Width - pad * 2, rowH));
            return;
        }

        using var divider = new Pen(M3.OutlineVariant);
        bool first = true;
        foreach (var (t, text, color) in _items)
        {
            if (y + rowH > Height - 8) break;
            if (!first) g.DrawLine(divider, pad + 20, y, right, y);
            first = false;

            using (var dot = new SolidBrush(color))
                g.FillEllipse(dot, pad + 2, y + rowH / 2 - 4, 8, 8);
            string time = t.ToString("HH:mm:ss");
            float timeW = M3.Measure(g, time, M3.LabelMedium).Width + 4;
            M3.Text(g, time, M3.LabelMedium, M3.OnSurfaceVariant, new RectangleF(right - timeW, y, timeW, rowH), StringAlignment.Far);
            M3.Text(g, text, M3.BodyMedium, M3.OnSurface, new RectangleF(pad + 20, y, right - timeW - 12 - (pad + 20), rowH));
            y += rowH;
        }
    }
}

// ============================================================================
//  M3 layout for the main window
// ============================================================================
public sealed partial class MainForm
{
    void BuildUi()
    {
        // top app bar · body (video card + status column) · activity cards · action row.
        // Regions dock to three distinct edges, so the layout stays deterministic at any size.
        Padding = new Padding(16, 4, 16, 16);

        _appBar.Dock = DockStyle.Top;
        _appBar.Height = 68;
        using (var icon = LoadAppIcon(48)) _appBar.AppIcon = icon;

        // ---- action row ----
        var actions = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 4, RowCount = 1, BackColor = M3.Surface, Margin = Padding.Empty,
        };
        actions.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 124));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 204));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));

        _toggle.Dock = DockStyle.Fill;
        _toggle.Margin = new Padding(0, 0, 12, 0);
        _toggle.Click += async (_, _) => await ToggleAsync();
        actions.Controls.Add(_toggle, 0, 0);

        _learnBtn.Dock = DockStyle.Fill;
        _learnBtn.Margin = new Padding(0, 0, 12, 0);
        _learnBtn.Click += (_, _) => RequestLearnEmpty();
        actions.Controls.Add(_learnBtn, 1, 0);

        _autoMedia.Caption = "Auto-pause media when I leave";
        _autoMedia.Checked = _prefs.AutoMedia;
        _autoMedia.Dock = DockStyle.Fill;
        _autoMedia.Margin = new Padding(0, 0, 12, 0);
        _autoMedia.CheckedChanged += () => { _prefs.AutoMedia = _autoMedia.Checked; SavePreferences(); if (!_autoMedia.Checked) ResumeIfWePaused(); };
        actions.Controls.Add(_autoMedia, 2, 0);

        _cameraBox.Dock = DockStyle.Fill;
        _cameraBox.Margin = Padding.Empty;
        _cameraBox.SelectedIndexChanged += async (_, _) => await OnCameraChangedAsync();
        actions.Controls.Add(_cameraBox, 3, 0);

        // ---- activity + media cards ----
        var logs = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = M3.Surface, Margin = new Padding(0, 0, 0, 12),
        };
        logs.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        logs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60));
        logs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40));
        _log.Title = "Activity";
        _log.Glyph = M3.IcHistory;
        _log.Dock = DockStyle.Fill;
        _log.Margin = new Padding(0, 0, 6, 0);
        _mediaLog.Title = "Media";
        _mediaLog.Glyph = M3.IcMusic;
        _mediaLog.Dock = DockStyle.Fill;
        _mediaLog.Margin = new Padding(6, 0, 0, 0);
        logs.Controls.Add(_log, 0, 0);
        logs.Controls.Add(_mediaLog, 1, 0);

        // ---- body: video card + status column ----
        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = M3.Surface, Padding = new Padding(0, 4, 0, 12),
        };
        body.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 340));
        _video.Dock = DockStyle.Fill;
        _video.Margin = new Padding(0, 0, 12, 0);
        _dash.Dock = DockStyle.Fill;
        _dash.Margin = Padding.Empty;
        body.Controls.Add(_video, 0, 0);
        body.Controls.Add(_dash, 1, 0);

        var bottom = new TableLayoutPanel
        {
            Dock = DockStyle.Bottom, Height = 280, ColumnCount = 1, RowCount = 2, BackColor = M3.Surface,
        };
        bottom.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        bottom.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        bottom.Controls.Add(logs, 0, 0);
        bottom.Controls.Add(actions, 0, 1);

        // Fill region first so it sits behind the top and bottom regions
        Controls.Add(body);
        Controls.Add(_appBar);
        Controls.Add(bottom);
    }

    void SetToggleVisual(bool running)
    {
        _toggle.Caption = running ? "Stop" : "Start";
        _toggle.Glyph = running ? M3.IcStop : M3.IcPlay;
        _toggle.Invalidate();
    }
}
