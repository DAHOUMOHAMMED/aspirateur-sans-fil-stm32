using System.Drawing.Drawing2D;

namespace AspiMonitor;

/// <summary>Historique des mesures (partagé entre la fenêtre principale et les graphiques).</summary>
internal sealed class DataHistory
{
    public const int Capacity = 300;   // 30 s à 10 trames par seconde

    public List<int> Vbat    { get; } = new();
    public List<int> Current { get; } = new();
    public List<int> Pwm     { get; } = new();

    /// <summary>Prévient les graphiques qu'une nouvelle mesure est arrivée.</summary>
    public event Action? Updated;

    public void Add(int vbatMv, int currentMa, int pwmPct)
    {
        Push(Vbat, vbatMv);
        Push(Current, currentMa);
        Push(Pwm, pwmPct);
        Updated?.Invoke();
    }

    private static void Push(List<int> list, int value)
    {
        list.Add(value);
        if (list.Count > Capacity) list.RemoveAt(0);
    }
}

/// <summary>Graphique "maison" d'une grandeur dans le temps (la valeur la plus récente est à droite).</summary>
internal sealed class GraphPanel : Panel
{
    private readonly List<int> _data;

    public string Title { get; set; } = "";
    public int MinValue { get; set; }
    public int MaxValue { get; set; } = 100;
    public Color LineColor { get; set; } = Palette.Boost;
    public Func<int, string> Format { get; set; } = v => v.ToString();
    public List<(int Value, Color Color, string Label)> Thresholds { get; } = new();

    public GraphPanel(List<int> data)
    {
        _data = data;
        DoubleBuffered = true;   // évite le scintillement
        ResizeRedraw = true;
        BackColor = Color.White;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        Graphics g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;

        const int top = 28;
        int w = ClientSize.Width, h = ClientSize.Height;
        if (w < 60 || h < top + 30) return;
        var plot = new RectangleF(4, top, w - 8, h - top - 6);

        // Titre + dernière valeur
        using (var titleFont = new Font("Segoe UI", 10f, FontStyle.Bold))
            TextRenderer.DrawText(g, Title, titleFont, new Point(6, 4), Palette.TextMain);
        if (_data.Count > 0)
        {
            using var valueFont = new Font("Segoe UI", 10f);
            string last = Format(_data[^1]);
            Size sz = TextRenderer.MeasureText(last, valueFont);
            TextRenderer.DrawText(g, last, valueFont, new Point(w - sz.Width - 6, 4), LineColor);
        }

        // Cadre
        using (var frame = new Pen(Palette.Track, 1))
            g.DrawRectangle(frame, plot.X, plot.Y, plot.Width, plot.Height);

        // Seuils
        using var labelFont = new Font("Segoe UI", 8.5f);
        foreach (var t in Thresholds)
        {
            float y = ToY(t.Value, plot);
            using var pen = new Pen(t.Color, 1) { DashStyle = DashStyle.Dash };
            g.DrawLine(pen, plot.Left, y, plot.Right, y);
            TextRenderer.DrawText(g, t.Label, labelFont, new Point((int)plot.Left + 6, (int)y - 16), t.Color);
        }

        // Courbe
        if (_data.Count < 2) return;
        var points = new PointF[_data.Count];
        for (int i = 0; i < _data.Count; i++)
        {
            int age = _data.Count - 1 - i;
            float x = plot.Right - age * plot.Width / (DataHistory.Capacity - 1);
            points[i] = new PointF(x, ToY(_data[i], plot));
        }
        using var line = new Pen(LineColor, 2f);
        g.DrawLines(line, points);
    }

    private float ToY(int value, RectangleF plot)
    {
        value = Math.Clamp(value, MinValue, MaxValue);
        return plot.Bottom - (float)(value - MinValue) * plot.Height / (MaxValue - MinValue);
    }
}

/// <summary>Deuxième fenêtre : les 3 graphiques sur les 30 dernières secondes.</summary>
internal sealed class GraphForm : Form
{
    private readonly DataHistory _history;
    private readonly GraphPanel _vbat, _current, _pwm;

    public GraphForm(DataHistory history)
    {
        _history = history;
        Text = "AspiMonitor – Graphiques (30 dernières secondes)";
        Size = new Size(820, 720);
        MinimumSize = new Size(520, 480);
        BackColor = Palette.AppBg;
        Font = new Font("Segoe UI", 10f);

        _vbat = new GraphPanel(history.Vbat)
        {
            Title = "Tension batterie", MinValue = 16000, MaxValue = 26500,
            LineColor = Palette.Boost, Format = v => $"{v / 1000.0:0.00} V"
        };
        _vbat.Thresholds.Add((19200, Palette.LowBat, "Alerte 19,2 V"));
        _vbat.Thresholds.Add((18000, Palette.Fault, "Coupure 18,0 V"));

        _current = new GraphPanel(history.Current)
        {
            Title = "Courant moteur", MinValue = 0, MaxValue = 31000,
            LineColor = Palette.LowBat, Format = v => $"{v / 1000.0:0.0} A"
        };
        _current.Thresholds.Add((20000, Palette.Fault, "Surintensité 20 A"));

        _pwm = new GraphPanel(history.Pwm)
        {
            Title = "Moteur (PWM)", MinValue = 0, MaxValue = 105,
            LineColor = Palette.Eco, Format = v => $"{v} %"
        };

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(8) };
        for (int i = 0; i < 3; i++) layout.RowStyles.Add(new RowStyle(SizeType.Percent, 33.3f));
        foreach (var (panel, row) in new[] { (_vbat, 0), (_current, 1), (_pwm, 2) })
        {
            panel.Dock = DockStyle.Fill;
            panel.Margin = new Padding(4, 4, 4, 8);
            layout.Controls.Add(panel, 0, row);
        }
        Controls.Add(layout);

        _history.Updated += OnUpdated;
        FormClosed += (_, _) => _history.Updated -= OnUpdated;   // on se désabonne en fermant
    }

    private void OnUpdated()
    {
        _vbat.Invalidate();
        _current.Invalidate();
        _pwm.Invalidate();
    }
}
