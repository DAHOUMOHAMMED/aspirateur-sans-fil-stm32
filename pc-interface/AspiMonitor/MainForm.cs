using System.IO.Ports;
using System.Text;

namespace AspiMonitor;

/// <summary>
/// Fenêtre principale : reçoit les trames UART du STM32 et affiche l'état de l'aspirateur.
///
/// Format de trame attendu (une ligne texte toutes les 100 ms) :
///     $STAT,&lt;etat&gt;,&lt;vbat_mV&gt;,&lt;courant_mA&gt;,&lt;pwm_%&gt;,&lt;defaut&gt;\n
/// Exemple :
///     $STAT,ECO,22600,8500,60,0
/// États reconnus : OFF, ECO, LOW_BAT, BOOST (mode Max), FAULT
/// </summary>
public sealed class MainForm : Form
{
    // ---- Repères identiques au firmware ----
    private const int VBAT_EMPTY_MV   = 18000;   // 3,0 V/cellule : coupure
    private const int VBAT_ALERT_MV   = 19200;   // 3,2 V/cellule : alerte
    private const int VBAT_FULL_MV    = 25200;   // 4,2 V/cellule : pleine
    private const int OVERCURRENT_MA  = 20000;   // seuil de surintensité

    private const int BAUD_RATE       = 115200;
    private const int LINK_TIMEOUT_MS = 1000;    // plus de trame depuis 1 s → alerte

    // ---- Port série + réception ----
    private readonly SerialPort _port = new();
    private readonly StringBuilder _rxBuffer = new();
    private readonly object _rxLock = new();
    private DateTime _lastFrame = DateTime.MinValue;
    private string? _selectedPort;

    // ---- Données + fenêtre des graphiques ----
    private readonly DataHistory _history = new();
    private GraphForm? _graphForm;

    // ---- En-tête ----
    private readonly StatusPill _statusPill = new();
    private readonly PillButton _btnPort    = new() { Text = "Port ▾" };
    private readonly PillButton _btnConnect = new() { Text = "Connecter", Primary = true };
    private readonly PillButton _btnDemo    = new() { Text = "Démo" };
    private readonly PillButton _btnGraphs  = new() { Text = "Graphiques" };
    private readonly ContextMenuStrip _portMenu = new();

    // ---- Bandeau de défaut ----
    private readonly Label _lblFaultBanner = new()
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        BackColor = Palette.Fault,
        ForeColor = Color.White,
        Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
        Text = "Surintensité moteur : brosse bloquée ? Retirez l'obstruction, puis appuyez sur la gâchette.",
        Margin = new Padding(6, 4, 6, 4),
        Visible = false
    };

    // ---- Contenu des cartes ----
    private readonly ModeSelector     _modeSelector = new() { Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 0) };
    private readonly VacuumView       _vacuum       = new() { Dock = DockStyle.Fill };
    private readonly BatteryIndicator _battery      = new() { Anchor = AnchorStyles.None };
    private readonly BoltIcon         _boltIcon     = new();

    private readonly Label _lblMotorStatus   = MakeLabel(15f, FontStyle.Bold);
    private readonly Label _lblPwm           = MakeLabel(28f, FontStyle.Bold);
    private readonly Label _lblVbat          = MakeLabel(11f, FontStyle.Regular, Palette.TextMuted);
    private readonly Label _lblCurrent       = MakeLabel(22f, FontStyle.Bold);
    private readonly Label _lblCurrentStatus = MakeLabel(10f, FontStyle.Regular, Palette.Ok);

    private readonly TextBox _txtLog = new()
    {
        Dock = DockStyle.Fill,
        Multiline = true,
        ReadOnly = true,
        BorderStyle = BorderStyle.None,
        BackColor = Palette.Card,
        ForeColor = Palette.TextMuted,
        ScrollBars = ScrollBars.Vertical,
        Font = new Font("Consolas", 9f)
    };
    private int _logLines;

    private TableLayoutPanel _root = null!;

    // ---- Timers ----
    private readonly System.Windows.Forms.Timer _linkTimer = new() { Interval = 250 };
    private readonly System.Windows.Forms.Timer _demoTimer = new() { Interval = 100 };

    // ---- Mode démo ----
    private int _demoVbat = VBAT_FULL_MV;
    private int _demoPwm;
    private int _demoTicks;
    private int _demoEmptyTicks;
    private readonly Random _rnd = new();

    public MainForm()
    {
        Text = "AspiMonitor – Simulateur d'aspirateur sans fil (STM32)";
        Size = new Size(900, 800);
        MinimumSize = new Size(780, 680);
        Font = new Font("Segoe UI", 10f);
        BackColor = Palette.AppBg;

        BuildLayout();

        // Événements
        _btnPort.Click    += (_, _) => ShowPortMenu();
        _btnConnect.Click += (_, _) => ToggleConnection();
        _btnDemo.Click    += (_, _) => ToggleDemo();
        _btnGraphs.Click  += (_, _) => OpenGraphs();
        _port.DataReceived += Port_DataReceived;
        _linkTimer.Tick += (_, _) => CheckLink();
        _demoTimer.Tick += (_, _) => DemoTick();
        FormClosing += (_, _) => { _demoTimer.Stop(); Disconnect(); };

        // État initial
        ShowState("OFF", 0);
        UpdateBattery(VBAT_FULL_MV);
        UpdateCurrent(0, 0);
        SetLinkDisconnected();

        _linkTimer.Start();
        RefreshPorts();
    }

    // ===================================================================
    //  Construction de l'interface
    // ===================================================================

    private static Label MakeLabel(float size, FontStyle style, Color? color = null) => new()
    {
        AutoSize = true,
        Font = new Font("Segoe UI", size, style),
        ForeColor = color ?? Palette.TextMain,
        Margin = new Padding(0, 2, 0, 2)
    };

    private void BuildLayout()
    {
        _root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(10) };
        _root.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));   // 0 : en-tête
        _root.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));    // 1 : bandeau de défaut (caché)
        _root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));   // 2 : cartes
        _root.RowStyles.Add(new RowStyle(SizeType.Absolute, 92));   // 3 : journal

        _root.Controls.Add(BuildHeader(), 0, 0);
        _root.Controls.Add(_lblFaultBanner, 0, 1);
        _root.Controls.Add(BuildCards(), 0, 2);
        _root.Controls.Add(BuildLog(), 0, 3);
        Controls.Add(_root);
    }

    private Control BuildHeader()
    {
        var card = new RoundedCard { Dock = DockStyle.Fill, Margin = new Padding(6), Padding = new Padding(14, 6, 10, 6) };

        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1 };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // À gauche : logo + nom de l'application
        var left = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0) };
        var titles = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0, 2, 0, 0) };
        var lblTitle = MakeLabel(12.5f, FontStyle.Bold);
        lblTitle.Text = "AspiMonitor";
        lblTitle.Margin = new Padding(0);
        var lblSub = MakeLabel(8.5f, FontStyle.Regular, Palette.TextMuted);
        lblSub.Text = "Simulateur d'aspirateur sans fil · STM32";
        lblSub.Margin = new Padding(0);
        titles.Controls.Add(lblTitle);
        titles.Controls.Add(lblSub);
        left.Controls.Add(new LogoBadge());
        left.Controls.Add(titles);

        // À droite : pastille de connexion + boutons (ajoutés de droite à gauche)
        var right = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft, WrapContents = false, Margin = new Padding(0) };
        right.Controls.Add(_btnGraphs);
        right.Controls.Add(_btnDemo);
        right.Controls.Add(_btnConnect);
        right.Controls.Add(_btnPort);
        right.Controls.Add(_statusPill);

        grid.Controls.Add(left, 0, 0);
        grid.Controls.Add(right, 1, 0);
        card.Controls.Add(grid);
        return card;
    }

    private Control BuildCards()
    {
        var grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, Margin = new Padding(0) };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 57));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 43));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 58));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 42));

        // Grande carte "Aspirateur" (à gauche, sur 2 lignes)
        var hero = Card("Aspirateur", out TableLayoutPanel heroIn,
            new RowStyle(SizeType.Absolute, 36),     // état en toutes lettres
            new RowStyle(SizeType.Percent, 100),     // illustration de l'aspirateur
            new RowStyle(SizeType.Absolute, 54),     // pourcentage
            new RowStyle(SizeType.Absolute, 56));    // sélecteur de mode
        _lblMotorStatus.Anchor = AnchorStyles.None;
        _lblPwm.Anchor = AnchorStyles.None;
        heroIn.Controls.Add(_lblMotorStatus, 0, 1);
        heroIn.Controls.Add(_vacuum, 0, 2);
        heroIn.Controls.Add(_lblPwm, 0, 3);
        heroIn.Controls.Add(_modeSelector, 0, 4);
        grid.Controls.Add(hero, 0, 0);
        grid.SetRowSpan(hero, 2);

        // Carte batterie
        var bat = Card("Batterie", out TableLayoutPanel batIn,
            new RowStyle(SizeType.Percent, 100),
            new RowStyle(SizeType.Absolute, 30));
        _lblVbat.Anchor = AnchorStyles.None;
        batIn.Controls.Add(_battery, 0, 1);
        batIn.Controls.Add(_lblVbat, 0, 2);
        grid.Controls.Add(bat, 1, 0);

        // Carte courant
        var cur = Card("Courant moteur", out TableLayoutPanel curIn,
            new RowStyle(SizeType.Absolute, 56),
            new RowStyle(SizeType.Absolute, 30),
            new RowStyle(SizeType.Percent, 100));
        var curRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Left, Margin = new Padding(0) };
        _lblCurrent.Margin = new Padding(0, 6, 0, 0);
        curRow.Controls.Add(_boltIcon);
        curRow.Controls.Add(_lblCurrent);
        curIn.Controls.Add(curRow, 0, 1);
        curIn.Controls.Add(_lblCurrentStatus, 0, 2);
        grid.Controls.Add(cur, 1, 1);

        return grid;
    }

    private Control BuildLog()
    {
        var card = new RoundedCard { Dock = DockStyle.Fill, Margin = new Padding(6), Padding = new Padding(14, 8, 8, 8), Radius = 12 };
        card.Controls.Add(_txtLog);
        return card;
    }

    /// <summary>Crée une carte blanche arrondie avec un titre et des lignes de contenu.</summary>
    private static RoundedCard Card(string title, out TableLayoutPanel inner, params RowStyle[] rows)
    {
        var card = new RoundedCard { Dock = DockStyle.Fill, Margin = new Padding(6), Padding = new Padding(16, 12, 16, 12) };
        inner = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = rows.Length + 1 };
        inner.RowStyles.Add(new RowStyle(SizeType.Absolute, 24));
        foreach (RowStyle r in rows) inner.RowStyles.Add(r);

        var lbl = MakeLabel(9.5f, FontStyle.Regular, Palette.TextMuted);
        lbl.Text = title;
        inner.Controls.Add(lbl, 0, 0);

        card.Controls.Add(inner);
        return card;
    }

    private void OpenGraphs()
    {
        if (_graphForm == null || _graphForm.IsDisposed)
        {
            _graphForm = new GraphForm(_history);
            _graphForm.Show(this);
        }
        else
        {
            _graphForm.Activate();   // déjà ouverte : on la remet au premier plan
        }
    }

    // ===================================================================
    //  Choix du port COM (menu du bouton "Port")
    // ===================================================================

    private void RefreshPorts()
    {
        string[] ports = SerialPort.GetPortNames().OrderBy(n => n).ToArray();
        if (_selectedPort == null || !ports.Contains(_selectedPort))
            _selectedPort = ports.Length > 0 ? ports[^1] : null;   // souvent le ST-Link est le dernier
        _btnPort.Text = _selectedPort != null ? $"{_selectedPort} ▾" : "Port ▾";
    }

    private void ShowPortMenu()
    {
        RefreshPorts();
        _portMenu.Items.Clear();

        string[] ports = SerialPort.GetPortNames().OrderBy(n => n).ToArray();
        if (ports.Length == 0)
            _portMenu.Items.Add(new ToolStripMenuItem("Aucun port détecté") { Enabled = false });

        foreach (string name in ports)
        {
            var item = new ToolStripMenuItem(name)
            {
                Checked = name == _selectedPort,
                Enabled = !_port.IsOpen          // on ne change pas de port pendant une connexion
            };
            item.Click += (_, _) => { _selectedPort = name; _btnPort.Text = $"{name} ▾"; };
            _portMenu.Items.Add(item);
        }

        _portMenu.Items.Add(new ToolStripSeparator());
        var refresh = new ToolStripMenuItem("Actualiser la liste");
        refresh.Click += (_, _) => ShowPortMenu();
        _portMenu.Items.Add(refresh);

        _portMenu.Show(_btnPort, new Point(0, _btnPort.Height + 2));
    }

    // ===================================================================
    //  Connexion série
    // ===================================================================

    private void ToggleConnection()
    {
        if (_port.IsOpen) { Disconnect(); return; }

        if (_selectedPort == null)
        {
            MessageBox.Show("Aucun port COM détecté.\nBranche la Nucleo, puis choisis le port avec le bouton « Port ».",
                            "AspiMonitor", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (_demoTimer.Enabled) ToggleDemo();

        try
        {
            _port.PortName = _selectedPort;
            _port.BaudRate = BAUD_RATE;   // 115200 bauds, 8N1 : identique à l'USART2 du STM32
            _port.DataBits = 8;
            _port.Parity = Parity.None;
            _port.StopBits = StopBits.One;
            _port.Encoding = Encoding.ASCII;
            _port.Open();
            _port.DiscardInBuffer();

            lock (_rxLock) _rxBuffer.Clear();
            _lastFrame = DateTime.MinValue;
            _btnConnect.Text = "Déconnecter";
            _statusPill.SetStatus($"{_selectedPort} · en attente…", Color.FromArgb(99, 56, 6), Color.FromArgb(250, 238, 218));
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Impossible d'ouvrir {_selectedPort} :\n{ex.Message}\n\n" +
                            "Vérifie qu'aucun autre logiciel (moniteur série Arduino, PuTTY…) n'utilise ce port.",
                            "AspiMonitor", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void Disconnect()
    {
        try { if (_port.IsOpen) _port.Close(); } catch { /* port déjà fermé ou débranché */ }
        _btnConnect.Text = "Connecter";
        if (!_demoTimer.Enabled) SetLinkDisconnected();
    }

    private void SetLinkDisconnected() =>
        _statusPill.SetStatus("Déconnecté", Color.FromArgb(68, 68, 65), Color.FromArgb(241, 239, 232));

    // ===================================================================
    //  Réception (ATTENTION : appelée dans un autre thread que l'interface)
    // ===================================================================

    private void Port_DataReceived(object sender, SerialDataReceivedEventArgs e)
    {
        string chunk;
        try { chunk = _port.ReadExisting(); }
        catch { return; }

        // Les octets arrivent par morceaux : on reconstitue les lignes complètes
        var lines = new List<string>();
        lock (_rxLock)
        {
            _rxBuffer.Append(chunk);
            string all = _rxBuffer.ToString();
            int nl;
            while ((nl = all.IndexOf('\n')) >= 0)
            {
                lines.Add(all[..nl].Trim('\r', ' '));
                all = all[(nl + 1)..];
            }
            _rxBuffer.Clear().Append(all);
            if (_rxBuffer.Length > 1024) _rxBuffer.Clear();   // sécurité : aucun '\n' reçu
        }

        if (lines.Count == 0) return;

        // On ne modifie l'interface que depuis SON thread → BeginInvoke
        try
        {
            if (IsHandleCreated && !IsDisposed)
                BeginInvoke(new Action(() => { foreach (string l in lines) HandleLine(l); }));
        }
        catch (ObjectDisposedException) { }
        catch (InvalidOperationException) { }
    }

    // ===================================================================
    //  Décodage d'une trame et mise à jour de l'affichage
    // ===================================================================

    private void HandleLine(string line)
    {
        AppendLog(line);

        if (!line.StartsWith("$STAT,")) return;          // trame inconnue : ignorée
        string[] f = line.Split(',');
        if (f.Length != 6) return;                        // trame incomplète : ignorée

        if (!int.TryParse(f[2], out int vbatMv) ||
            !int.TryParse(f[3], out int currentMa) ||
            !int.TryParse(f[4], out int pwmPct) ||
            !int.TryParse(f[5], out int fault))
            return;                                       // trame corrompue : ignorée

        _lastFrame = DateTime.Now;

        string state = f[1];
        ShowState(state, pwmPct);
        UpdateBattery(vbatMv);
        UpdateCurrent(currentMa, fault);

        _history.Add(vbatMv, currentMa, pwmPct);          // pour la fenêtre des graphiques
    }

    private void ShowState(string state, int pwm)
    {
        _modeSelector.SetState(state);
        _vacuum.SetState(state, pwm);

        Color stateColor = Palette.ForState(state);
        Color strong = state == "OFF" ? Palette.TextMain
                     : state == "ECO" ? Palette.EcoDark
                     : stateColor;

        _lblMotorStatus.Text = MotorStatusText(state, pwm);
        _lblMotorStatus.ForeColor = strong;
        _lblPwm.Text = $"{pwm} %";
        _lblPwm.ForeColor = pwm > 0 || state == "FAULT" ? strong : Palette.TextMuted;

        bool fault = state == "FAULT";
        _lblFaultBanner.Visible = fault;
        _root.RowStyles[1].Height = fault ? 46 : 0;     // affiche ou masque le bandeau
    }

    private static string MotorStatusText(string state, int pwm)
    {
        int target = state switch { "ECO" => 60, "LOW_BAT" => 30, "BOOST" or "MAX" => 100, _ => 0 };
        return state switch
        {
            "FAULT"             => "Bloqué – coupure de sécurité",
            "OFF" when pwm > 0  => "Arrêt en cours…",
            "OFF"               => "Arrêté",
            _ when pwm < target => "Démarrage progressif…",
            "ECO"               => "En marche – Éco",
            "LOW_BAT"           => "Puissance réduite – batterie faible",
            "BOOST" or "MAX"    => "En marche – Max",
            _                   => state
        };
    }

    private void UpdateBattery(int vbatMv)
    {
        // Estimation linéaire : volontairement approximative (courbe Li-ion non linéaire)
        int pct = (vbatMv - VBAT_EMPTY_MV) * 100 / (VBAT_FULL_MV - VBAT_EMPTY_MV);
        pct = Math.Clamp(pct, 0, 100);

        Color color = vbatMv <= VBAT_EMPTY_MV ? Palette.Fault
                    : vbatMv <= VBAT_ALERT_MV ? Palette.LowBat
                    : Palette.Ok;
        _battery.SetLevel(pct, color);

        int level = vbatMv <= VBAT_EMPTY_MV ? 2 : vbatMv <= VBAT_ALERT_MV ? 1 : 0;   // 0 OK, 1 faible, 2 vide
        _vacuum.SetBattery(pct, level);
        _lblVbat.Text = $"{vbatMv / 1000.0:0.00} V";
    }

    private void UpdateCurrent(int currentMa, int fault)
    {
        _lblCurrent.Text = $"{currentMa / 1000.0:0.0} A";
        _lblCurrent.ForeColor = currentMa > OVERCURRENT_MA ? Palette.Fault : Palette.TextMain;

        _lblCurrentStatus.Text = fault switch
        {
            0 => "Aucun défaut",
            1 => "Surintensité moteur",
            _ => $"Défaut n°{fault}"
        };
        _lblCurrentStatus.ForeColor = fault == 0 ? Palette.Ok : Palette.Fault;
    }

    // ===================================================================
    //  Surveillance de la liaison (comme un watchdog côté PC)
    // ===================================================================

    private void CheckLink()
    {
        if (!_port.IsOpen || _demoTimer.Enabled) return;
        if (_lastFrame == DateTime.MinValue) return;   // encore rien reçu

        double ms = (DateTime.Now - _lastFrame).TotalMilliseconds;
        if (ms > LINK_TIMEOUT_MS)
            _statusPill.SetStatus("Plus de données", Color.FromArgb(121, 31, 31), Color.FromArgb(252, 235, 235));
        else
            _statusPill.SetStatus($"Connecté · {_port.PortName}", Color.FromArgb(39, 80, 10), Color.FromArgb(234, 243, 222));
    }

    // ===================================================================
    //  Journal des trames brutes
    // ===================================================================

    private void AppendLog(string line)
    {
        if (_logLines >= 200)
        {
            string[] keep = _txtLog.Lines.Skip(Math.Max(0, _txtLog.Lines.Length - 100)).ToArray();
            _txtLog.Lines = keep;
            _logLines = keep.Length;
        }
        _txtLog.AppendText(line + Environment.NewLine);
        _logLines++;
    }

    // ===================================================================
    //  Mode démo : génère de fausses trames pour tester sans STM32
    // ===================================================================

    private void ToggleDemo()
    {
        if (_demoTimer.Enabled)
        {
            _demoTimer.Stop();
            _btnDemo.Text = "Démo";
            SetLinkDisconnected();
            return;
        }

        if (_port.IsOpen) Disconnect();
        _demoVbat = VBAT_FULL_MV;
        _demoPwm = 0;
        _demoTicks = 0;
        _demoEmptyTicks = 0;
        _demoTimer.Start();
        _btnDemo.Text = "Arrêter la démo";
        _statusPill.SetStatus("Mode démo", Color.FromArgb(12, 68, 124), Color.FromArgb(230, 241, 251));
    }

    private void DemoTick()
    {
        _demoTicks++;

        // Scénario en boucle, 6 s par phase : Éteint → Éco → Max → Éco (avec brosse bloquée)
        int phase = (_demoTicks / 60) % 4;
        string state = phase switch { 0 => "OFF", 2 => "BOOST", _ => "ECO" };

        // Batterie
        if (_demoVbat <= VBAT_EMPTY_MV)
        {
            state = "OFF";
            if (++_demoEmptyTicks > 30) { _demoVbat = VBAT_FULL_MV; _demoEmptyTicks = 0; }   // "recharge"
        }
        else if (_demoVbat <= VBAT_ALERT_MV && state != "OFF")
        {
            state = "LOW_BAT";
        }

        // Brosse bloquée pendant la phase 3
        int tickInPhase = _demoTicks % 60;
        bool blocked = phase == 3 && tickInPhase >= 35 && tickInPhase < 50 && _demoVbat > VBAT_EMPTY_MV;
        if (blocked) state = "FAULT";

        // PWM avec rampe (comme le firmware), coupure immédiate en défaut
        int target = state switch { "ECO" => 60, "LOW_BAT" => 30, "BOOST" => 100, _ => 0 };
        if (state == "FAULT") _demoPwm = 0;
        else if (_demoPwm < target) _demoPwm = Math.Min(_demoPwm + 5, target);
        else if (_demoPwm > target) _demoPwm = Math.Max(_demoPwm - 5, target);

        _demoVbat -= _demoPwm / 5;   // la batterie se vide plus vite à forte puissance

        int currentMa = blocked ? 27000 + _rnd.Next(-500, 501)
                                : Math.Max(0, _demoPwm * 140 + _rnd.Next(-300, 301));
        int fault = blocked ? 1 : 0;

        // Bruit de mesure ±150 mV, comme avec un vrai moteur
        int noisy = _demoVbat + _rnd.Next(-150, 151);
        HandleLine($"$STAT,{state},{noisy},{currentMa},{_demoPwm},{fault}");
    }
}
