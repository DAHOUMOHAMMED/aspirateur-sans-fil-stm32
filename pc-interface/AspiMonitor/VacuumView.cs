using System.Drawing.Drawing2D;

namespace AspiMonitor;

/// <summary>
/// Illustration animée d'un aspirateur balai (design générique) qui reflète l'état du firmware :
/// hélice du moteur et brosse qui tournent selon la PWM, barres de batterie, LEDs de la poignée,
/// gâchette allumée en marche, poussière aspirée, brosse rouge et bloquée en défaut.
///
/// Le dessin est fait dans un repère "virtuel" de 300 x 320, mis à l'échelle de la taille du contrôle.
/// </summary>
internal sealed class VacuumView : Control
{
    private const float W = 300f, H = 320f;   // taille du repère de dessin

    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 30 };
    private readonly float[] _dust = { 0f, 0.33f, 0.66f, 0.15f, 0.5f, 0.85f };   // position des grains (0 → 1)

    private string _state = "OFF";
    private int _pwm;
    private int _batPct = 100;
    private int _batLevel;            // 0 = OK, 1 = faible, 2 = vide
    private float _fanAngle, _rollAngle;
    private int _frame;

    public VacuumView()
    {
        DoubleBuffered = true;
        ResizeRedraw = true;
        _anim.Tick += OnTick;
        _anim.Start();
    }

    public void SetState(string state, int pwm)
    {
        _state = state;
        _pwm = Math.Clamp(pwm, 0, 100);
        Invalidate();
    }

    public void SetBattery(int percent, int level)
    {
        _batPct = Math.Clamp(percent, 0, 100);
        _batLevel = level;
        Invalidate();
    }

    private bool Fault   => _state == "FAULT";
    private bool Running => !Fault && _pwm > 0;

    private void OnTick(object? sender, EventArgs e)
    {
        _frame++;
        if (Running)
        {
            _fanAngle  = (_fanAngle  + _pwm * 0.45f) % 360f;   // vitesse proportionnelle à la PWM
            _rollAngle = (_rollAngle + _pwm * 0.35f) % 360f;
            float speed = 0.004f + _pwm * 0.00025f;
            for (int i = 0; i < _dust.Length; i++)
            {
                _dust[i] += speed;
                if (_dust[i] > 1f) _dust[i] -= 1f;
            }
            Invalidate();
        }
        else if (Fault && _frame % 12 == 0)
        {
            Invalidate();   // clignotement de la LED rouge
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        // Mise à l'échelle du repère 300 x 320 dans le contrôle, centré
        float s = Math.Min(Width / W, Height / H);
        if (s < 0.1f) return;
        g.TranslateTransform((Width - W * s) / 2f, (Height - H * s) / 2f);
        g.ScaleTransform(s, s);

        Color accent  = Palette.ForState(_state);
        Color ledOff  = C(211, 209, 199);

        // ---- Fond + sol ----
        FillRound(g, Fault ? C(252, 235, 235) : C(243, 248, 245), new RectangleF(0, 0, W, H), 14);
        using (var floor = new Pen(Fault ? C(240, 201, 201) : C(201, 216, 209), 2))
            g.DrawLine(floor, 20, 296, 280, 296);

        // ---- Poignée + gâchette ----
        FillRound(g, C(68, 68, 65), new RectangleF(200, 18, 22, 70), 11);
        bool triggerOn = _state != "OFF" && !Fault;
        FillRound(g, triggerOn ? accent : Palette.Off, new RectangleF(186, 66, 14, 22), 4);

        // ---- 3 LEDs (comme sur la breadboard) ----
        bool redOn = Fault ? (_frame / 12) % 2 == 0 : _batLevel == 2;
        FillCircle(g, !Fault && _batLevel == 0 ? C(151, 196, 89) : ledOff, 211, 36, 3.5f);
        FillCircle(g, !Fault && _batLevel == 1 ? Palette.LowBat  : ledOff, 211, 48, 3.5f);
        FillCircle(g, redOn ? Palette.Fault : ledOff, 211, 60, 3.5f);

        // ---- Pack batterie : 4 barres ----
        FillRound(g, C(95, 94, 90), new RectangleF(150, 88, 74, 40), 10);
        int bars = _batPct <= 0 ? 0 : (int)Math.Ceiling(_batPct / 25.0);
        Color barOn = _batLevel == 0 ? C(151, 196, 89) : _batLevel == 1 ? Palette.LowBat : Palette.Fault;
        for (int i = 0; i < 4; i++)
            FillRound(g, i < bars ? barOn : ledOff, new RectangleF(158 + i * 16, 96, 12, 24), 3);

        // ---- Tube ----
        using (var tube = new Pen(C(136, 135, 128), 10) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawLine(tube, 140, 192, 96, 270);

        // ---- Poussière aspirée (plus de grains à forte puissance) ----
        if (Running)
        {
            int n = _pwm >= 90 ? 6 : _pwm >= 40 ? 4 : 2;
            for (int i = 0; i < n; i++)
            {
                float t = _dust[i];
                float x = 96 + (140 - 96) * t - 9 + (float)Math.Sin((t + i) * 9) * 3;
                float y = 270 + (192 - 270) * t;
                int alpha = (int)(230 * Math.Sin(Math.PI * t));
                using var grain = new SolidBrush(Color.FromArgb(Math.Max(alpha, 0), 150, 148, 140));
                g.FillEllipse(grain, x - 2.5f, y - 2.5f, 5, 5);
            }
        }

        // ---- Bloc moteur + hélice ----
        FillRound(g, C(44, 44, 42), new RectangleF(118, 128, 84, 64), 22);
        Color disk = Fault ? Palette.Fault : Running ? accent : Palette.Off;
        FillCircle(g, disk, 160, 160, 24);

        Color bladeColor = Fault ? C(252, 235, 235) : Running ? C(225, 245, 238) : C(241, 239, 232);
        GraphicsState saved = g.Save();
        g.TranslateTransform(160, 160);
        g.RotateTransform(_fanAngle);
        using (var blade = new SolidBrush(bladeColor))
        {
            for (int i = 0; i < 3; i++)
            {
                g.FillEllipse(blade, -5, -21, 10, 20);
                g.RotateTransform(120);
            }
        }
        g.Restore(saved);
        FillCircle(g, ControlPaint.Dark(disk), 160, 160, 4);

        // ---- Tête de brosse + rouleaux ----
        FillRound(g, C(68, 68, 65), new RectangleF(40, 266, 104, 26), 8);
        Color roller = Fault ? Palette.Fault : Running ? Palette.Tint(accent, 0.35f) : C(180, 178, 169);
        DrawRoller(g, 66, 288, roller);
        DrawRoller(g, 118, 288, roller);

        // ---- Défaut : cheveux enroulés + message ----
        if (Fault)
        {
            using var hair = new Pen(C(44, 44, 42), 1.4f);
            g.DrawBezier(hair, 56, 282, 64, 272, 74, 280, 76, 286);
            g.DrawBezier(hair, 57, 292, 66, 284, 72, 294, 77, 290);
            g.DrawBezier(hair, 108, 284, 116, 276, 124, 284, 128, 290);

            using var font = new Font("Segoe UI", 13f, FontStyle.Bold, GraphicsUnit.Pixel);
            using var brush = new SolidBrush(C(163, 45, 45));
            using var center = new StringFormat { Alignment = StringAlignment.Center };
            g.DrawString("Brosse bloquée", font, brush, 150, 232, center);
        }
    }

    private void DrawRoller(Graphics g, float cx, float cy, Color color)
    {
        GraphicsState saved = g.Save();
        g.TranslateTransform(cx, cy);
        g.RotateTransform(Fault ? 0 : _rollAngle);
        using (var fill = new SolidBrush(color))
            g.FillEllipse(fill, -9, -9, 18, 18);
        using (var line = new Pen(ControlPaint.Dark(color), 2))
        {
            g.DrawLine(line, -9, 0, 9, 0);
            g.DrawLine(line, 0, -9, 0, 9);
        }
        g.Restore(saved);
    }

    // ---- Petits outils ----
    private static Color C(int r, int g, int b) => Color.FromArgb(r, g, b);

    private static void FillRound(Graphics g, Color color, RectangleF r, float radius)
    {
        using var brush = new SolidBrush(color);
        using var path = Gfx.RoundRect(r, radius);
        g.FillPath(brush, path);
    }

    private static void FillCircle(Graphics g, Color color, float cx, float cy, float r)
    {
        using var brush = new SolidBrush(color);
        g.FillEllipse(brush, cx - r, cy - r, 2 * r, 2 * r);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _anim.Stop(); _anim.Dispose(); }
        base.Dispose(disposing);
    }
}
