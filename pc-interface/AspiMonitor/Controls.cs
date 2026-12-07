using System.Drawing.Drawing2D;

namespace AspiMonitor;

/// <summary>Couleurs communes à toute l'interface (style "application mobile claire").</summary>
internal static class Palette
{
    public static readonly Color AppBg     = Color.FromArgb(234, 242, 238);   // fond vert très pâle
    public static readonly Color Card      = Color.White;
    public static readonly Color Off       = Color.FromArgb(136, 135, 128);
    public static readonly Color Eco       = Color.FromArgb(29, 158, 117);
    public static readonly Color EcoDark   = Color.FromArgb(15, 110, 86);
    public static readonly Color LowBat    = Color.FromArgb(239, 159, 39);
    public static readonly Color Boost     = Color.FromArgb(55, 138, 221);
    public static readonly Color Fault     = Color.FromArgb(226, 75, 74);
    public static readonly Color Ok        = Color.FromArgb(99, 153, 34);
    public static readonly Color Border    = Color.FromArgb(211, 209, 199);
    public static readonly Color Track     = Color.FromArgb(222, 220, 212);   // cadres des graphiques
    public static readonly Color TextMain  = Color.FromArgb(44, 44, 42);
    public static readonly Color TextMuted = Color.FromArgb(95, 94, 90);

    /// <summary>Couleur principale de chaque état de la machine à états.</summary>
    public static Color ForState(string state) => state switch
    {
        "ECO"            => Eco,
        "LOW_BAT"        => LowBat,
        "BOOST" or "MAX" => Boost,
        "FAULT"          => Fault,
        _                => Off
    };

    /// <summary>Version très claire d'une couleur (mélange avec du blanc).</summary>
    public static Color Tint(Color c, float amount = 0.82f) => Color.FromArgb(
        (int)(c.R + (255 - c.R) * amount),
        (int)(c.G + (255 - c.G) * amount),
        (int)(c.B + (255 - c.B) * amount));
}

/// <summary>Petits outils de dessin.</summary>
internal static class Gfx
{
    public static GraphicsPath RoundRect(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { path.AddRectangle(r); return path; }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    public static void DrawCentered(Graphics g, string text, Font font, RectangleF r, Color color) =>
        TextRenderer.DrawText(g, text, font, Rectangle.Round(r), color,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
}

/// <summary>Carte blanche aux coins arrondis.</summary>
internal sealed class RoundedCard : Panel
{
    public int Radius { get; set; } = 16;

    public RoundedCard()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        BackColor = Palette.Card;   // les contrôles enfants héritent de ce fond blanc
    }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.Clear(Parent?.BackColor ?? Palette.AppBg);       // coins = couleur du parent
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using var brush = new SolidBrush(BackColor);
        using var path = Gfx.RoundRect(new RectangleF(0, 0, Width - 1, Height - 1), Radius);
        g.FillPath(brush, path);
    }
}

/// <summary>Bouton arrondi en forme de pilule (principal = vert plein, sinon contour).</summary>
internal sealed class PillButton : Control
{
    private bool _hover;
    public bool Primary { get; set; }

    public PillButton()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        Cursor = Cursors.Hand;
        Height = 34;
        Font = new Font("Segoe UI", 9.5f);
        Margin = new Padding(4, 7, 4, 0);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Width = TextRenderer.MeasureText(Text, Font).Width + 30;   // largeur adaptée au texte
        Invalidate();
    }

    protected override void OnMouseEnter(EventArgs e) { _hover = true;  Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaintBackground(PaintEventArgs e)
    {
        e.Graphics.Clear(Parent?.BackColor ?? Palette.Card);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
        using var path = Gfx.RoundRect(r, Height / 2f);

        Color fill = Primary ? (_hover ? Palette.EcoDark : Palette.Eco)
                             : (_hover ? Color.FromArgb(242, 246, 244) : Color.White);
        using (var brush = new SolidBrush(Enabled ? fill : Color.FromArgb(240, 240, 238)))
            g.FillPath(brush, path);
        if (!Primary)
        {
            using var pen = new Pen(Palette.Border, 1);
            g.DrawPath(pen, path);
        }

        Color text = !Enabled ? Palette.Off : Primary ? Color.White : Palette.TextMain;
        Gfx.DrawCentered(g, Text, Font, r, text);
    }
}

/// <summary>Pastille d'état de la connexion (point coloré + texte).</summary>
internal sealed class StatusPill : Control
{
    private Color _fg = Palette.TextMuted, _bg = Color.FromArgb(241, 239, 232);

    public StatusPill()
    {
        DoubleBuffered = true;
        Height = 30;
        Font = new Font("Segoe UI", 9f);
        Margin = new Padding(4, 9, 8, 0);
    }

    public void SetStatus(string text, Color fg, Color bg)
    {
        _fg = fg; _bg = bg;
        Text = text;
        Width = TextRenderer.MeasureText(text, Font).Width + 36;
        Invalidate();
    }

    protected override void OnPaintBackground(PaintEventArgs e) => e.Graphics.Clear(Parent?.BackColor ?? Palette.Card);

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(_bg))
        using (var path = Gfx.RoundRect(new RectangleF(0, 0, Width - 1, Height - 1), Height / 2f))
            g.FillPath(bg, path);
        using (var dot = new SolidBrush(_fg))
            g.FillEllipse(dot, 12, Height / 2f - 4, 8, 8);
        TextRenderer.DrawText(g, Text, Font, new Rectangle(26, 0, Width - 30, Height), _fg,
            TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
    }
}

/// <summary>Logo de l'application : carré vert arrondi avec une petite hélice.</summary>
internal sealed class LogoBadge : Control
{
    public LogoBadge()
    {
        DoubleBuffered = true;
        Size = new Size(40, 40);
        Margin = new Padding(0, 4, 10, 0);
    }

    protected override void OnPaintBackground(PaintEventArgs e) => e.Graphics.Clear(Parent?.BackColor ?? Palette.Card);

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(Palette.Eco))
        using (var path = Gfx.RoundRect(new RectangleF(0, 0, Width - 1, Height - 1), 10))
            g.FillPath(bg, path);

        GraphicsState s = g.Save();
        g.TranslateTransform(Width / 2f, Height / 2f);
        using (var blade = new SolidBrush(Color.FromArgb(225, 245, 238)))
        {
            for (int i = 0; i < 3; i++)
            {
                g.FillEllipse(blade, -4, -14, 8, 14);
                g.RotateTransform(120);
            }
        }
        g.Restore(s);
        using var hub = new SolidBrush(Palette.EcoDark);
        g.FillEllipse(hub, Width / 2f - 3, Height / 2f - 3, 6, 6);
    }
}

/// <summary>Icône éclair dans un rond (carte courant).</summary>
internal sealed class BoltIcon : Control
{
    public BoltIcon()
    {
        DoubleBuffered = true;
        Size = new Size(42, 42);
        Margin = new Padding(0, 4, 10, 0);
    }

    protected override void OnPaintBackground(PaintEventArgs e) => e.Graphics.Clear(Parent?.BackColor ?? Palette.Card);

    protected override void OnPaint(PaintEventArgs e)
    {
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = new SolidBrush(Color.FromArgb(250, 238, 218)))
            g.FillEllipse(bg, 0, 0, Width - 1, Height - 1);

        float w = Width, h = Height;
        PointF[] bolt =
        {
            new(w * 0.56f, h * 0.18f), new(w * 0.32f, h * 0.55f), new(w * 0.48f, h * 0.55f),
            new(w * 0.42f, h * 0.84f), new(w * 0.70f, h * 0.44f), new(w * 0.53f, h * 0.44f)
        };
        using var brush = new SolidBrush(Color.FromArgb(186, 117, 23));
        g.FillPolygon(brush, bolt);
    }
}

/// <summary>Grande icône de batterie remplie selon le niveau, avec le pourcentage au milieu.</summary>
internal sealed class BatteryIndicator : Control
{
    private int _percent;
    private Color _fill = Palette.Ok;

    public BatteryIndicator()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        Size = new Size(230, 86);
    }

    public void SetLevel(int percent, Color color)
    {
        _percent = Math.Clamp(percent, 0, 100);
        _fill = color;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        float h = Height - 4;
        float tipW = h * 0.13f;
        var body = new RectangleF(2, 2, Width - tipW - 6, h);
        var tip  = new RectangleF(body.Right + 1, body.Y + h * 0.32f, tipW, h * 0.36f);
        float pad = h * 0.09f;
        Color border = _percent == 0 ? Palette.Fault : Palette.TextMuted;

        // Remplissage proportionnel au niveau
        if (_percent > 0)
        {
            float innerW = body.Width - 2 * pad;
            var fillRect = new RectangleF(body.X + pad, body.Y + pad, innerW * _percent / 100f, body.Height - 2 * pad);
            using var brush = new SolidBrush(_fill);
            using var fillPath = Gfx.RoundRect(fillRect, h * 0.10f);
            g.FillPath(brush, fillPath);
        }

        // Contour + borne
        using (var pen = new Pen(border, 3))
        using (var bodyPath = Gfx.RoundRect(body, h * 0.18f))
            g.DrawPath(pen, bodyPath);
        using (var tipBrush = new SolidBrush(border))
        using (var tipPath = Gfx.RoundRect(tip, 3))
            g.FillPath(tipBrush, tipPath);

        // Pourcentage au centre
        using var font = new Font("Segoe UI", h * 0.32f, FontStyle.Bold, GraphicsUnit.Pixel);
        Gfx.DrawCentered(g, $"{_percent} %", font, body, _percent == 0 ? Palette.Fault : Palette.TextMain);
    }
}

/// <summary>Sélecteur en pilules « Éteint / Éco / Max » qui montre le mode choisi avec la gâchette.</summary>
internal sealed class ModeSelector : Control
{
    private static readonly string[] Labels = { "Éteint", "Éco", "Max" };
    private int _active;
    private Color _activeColor = Palette.Off;
    private string? _activeLabel;
    private bool _fault;

    private readonly Font _fontNormal = new("Segoe UI", 10.5f);
    private readonly Font _fontBold   = new("Segoe UI", 10.5f, FontStyle.Bold);

    public ModeSelector()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        Height = 46;
    }

    public void SetState(string state)
    {
        _fault = state == "FAULT";
        _activeLabel = null;
        switch (state)
        {
            case "ECO":               _active = 1; _activeColor = Palette.Eco;    break;
            case "LOW_BAT":           _active = 1; _activeColor = Palette.LowBat; _activeLabel = "Éco (réduit)"; break;
            case "BOOST": case "MAX": _active = 2; _activeColor = Palette.Boost;  break;
            default:                  _active = 0; _activeColor = Palette.Off;    break;
        }
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        var outer = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
        using (var bg = new SolidBrush(Palette.AppBg))
        using (var path = Gfx.RoundRect(outer, outer.Height / 2f))
            g.FillPath(bg, path);

        if (_fault)
        {
            var inner = RectangleF.Inflate(outer, -4, -4);
            using var red = new SolidBrush(Palette.Fault);
            using var path = Gfx.RoundRect(inner, inner.Height / 2f);
            g.FillPath(red, path);
            Gfx.DrawCentered(g, "Défaut – moteur coupé", _fontBold, inner, Color.White);
            return;
        }

        float segW = (Width - 8) / 3f;
        for (int i = 0; i < 3; i++)
        {
            var seg = new RectangleF(4 + i * segW, 4, segW, Height - 8);
            string text = (i == _active && _activeLabel != null) ? _activeLabel : Labels[i];

            if (i == _active)
            {
                using var brush = new SolidBrush(_activeColor);
                using var path = Gfx.RoundRect(seg, seg.Height / 2f);
                g.FillPath(brush, path);
                Gfx.DrawCentered(g, text, _fontBold, seg, Color.White);
            }
            else
            {
                Gfx.DrawCentered(g, text, _fontNormal, seg, Palette.TextMuted);
            }
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _fontNormal.Dispose(); _fontBold.Dispose(); }
        base.Dispose(disposing);
    }
}

/// <summary>
/// Anneau de la PWM avec une hélice qui tourne
/// à une vitesse proportionnelle à la PWM (arrêtée en défaut).
/// </summary>
internal sealed class MotorGauge : Control
{
    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 30 };
    private float _angle;
    private int _pwm;
    private bool _blocked;
    private Color _color = Palette.Off;

    public MotorGauge()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        _anim.Tick += (_, _) =>
        {
            if (_blocked || _pwm == 0) return;
            _angle = (_angle + _pwm * 0.3f) % 360f;   // 100 % → 30° toutes les 30 ms
            Invalidate();
        };
        _anim.Start();
    }

    public void SetState(string state, int pwm)
    {
        _pwm = Math.Clamp(pwm, 0, 100);
        _blocked = state == "FAULT";
        _color = Palette.ForState(state);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        float size = Math.Min(Width, Height) - 20;
        if (size < 40) return;
        float cx = Width / 2f, cy = Height / 2f, r = size / 2f;
        var ring = new RectangleF(cx - r, cy - r, 2 * r, 2 * r);
        float thickness = Math.Max(10, r * 0.16f);

        // Anneau de fond (teinte claire de l'état) + arc proportionnel à la PWM
        using (var track = new Pen(Palette.Tint(_color, 0.85f), thickness))
            g.DrawEllipse(track, ring);
        if (_pwm > 0)
        {
            using var arc = new Pen(_color, thickness) { StartCap = LineCap.Round, EndCap = LineCap.Round };
            g.DrawArc(arc, ring, -90, 360f * _pwm / 100f);
        }

        // Hélice (3 pales)
        Color bladeColor = _blocked ? Palette.Fault
                         : _pwm > 0 ? Palette.Tint(_color, 0.35f)
                         : Palette.Tint(Palette.Off, 0.6f);
        GraphicsState saved = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform(_angle);
        float bladeLen = r * 0.62f, bladeW = r * 0.30f;
        using (var blade = new SolidBrush(bladeColor))
        {
            for (int i = 0; i < 3; i++)
            {
                g.FillEllipse(blade, -bladeW / 2, -bladeLen, bladeW, bladeLen);
                g.RotateTransform(120);
            }
        }
        g.Restore(saved);

        // Moyeu central
        Color hub = _blocked ? Palette.Fault : _pwm > 0 ? _color : Palette.Off;
        using var hubBrush = new SolidBrush(hub);
        g.FillEllipse(hubBrush, cx - r * 0.12f, cy - r * 0.12f, r * 0.24f, r * 0.24f);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _anim.Stop(); _anim.Dispose(); }
        base.Dispose(disposing);
    }
}
