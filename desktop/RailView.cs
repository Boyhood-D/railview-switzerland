using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

[assembly: System.Reflection.AssemblyTitle("RailView Switzerland")]
[assembly: System.Reflection.AssemblyProduct("RailView Switzerland")]
[assembly: System.Reflection.AssemblyVersion("0.2.2.0")]
[assembly: System.Reflection.AssemblyFileVersion("0.2.2.0")]

sealed class Train
{
    public Trip Trip;
    public Call Next;
    public double X, Y, HeadingX, HeadingY;
    public int Remaining;
    public int? Delay;
    public RailPath Path;
    public double Progress;
    public DateTime ServiceDate;
    public string Key { get { return Trip.Id + "/" + ServiceDate.Ticks; } }
}
sealed class RailView : Form
{
    static Color Ink = Color.FromArgb(27, 39, 49);
    static Color Muted = Color.FromArgb(82, 102, 116);
    static readonly Color Accent = Color.FromArgb(190, 32, 66);
    static Color Water = Color.FromArgb(232, 241, 247);
    static readonly TimeZoneInfo SwissTime = TimeZoneInfo.FindSystemTimeZoneById("W. Europe Standard Time");
    static Color Surface = Color.White;
    static Color ControlSurface = Color.FromArgb(243, 246, 249);
    bool dark;
    readonly Button theme;
    readonly ToolTip commandTips = new ToolTip();
    readonly Timer timer = new Timer { Interval = 33 };
    readonly Stopwatch animation = Stopwatch.StartNew();
    readonly TextBox search = new TextBox();
    readonly ListBox list = new ListBox();
    readonly Label count = new Label();
    readonly Label detail = new Label();
    readonly Label source = new Label();
    readonly Label headline = new Label();
    readonly MapPanel map = new MapPanel();
    readonly Panel splash = new Panel { BackColor = Color.White, Dock = DockStyle.Fill };
    Schedule schedule;
    Station[] mapStations = Cities;
    readonly Geography geography = Geography.Load();
    readonly RailNetwork network;
    Bitmap baseMap;
    int mapRevision = -1;
    string realtimeKey = Environment.GetEnvironmentVariable("RAILVIEW_GTFS_RT_KEY");
    Realtime realtime;
    ServiceAlerts alerts;
    string alertKey = Environment.GetEnvironmentVariable("RAILVIEW_GTFS_SA_KEY");
    DateTime nextAlertPoll;
    DateTime nextPoll;
    string realtimeStatus = "";
    readonly Button details;
    Dictionary<string, Train> previousPositions = new Dictionary<string, Train>();
    readonly Stopwatch motion = Stopwatch.StartNew();
    ServiceWindow today, yesterday;
    Realtime indexedFeed;
    DateTime serviceDate, lastTick;
    List<Train> trains = new List<Train>();
    bool refreshing;
    string selectedId;
    static readonly Station[] Cities = {
        City("Genève",6.143,46.205), City("Lausanne",6.629,46.517), City("Fribourg",7.152,46.803),
        City("Bern",7.44,46.949), City("Olten",7.907,47.351), City("Basel",7.589,47.548),
        City("Zürich",8.54,47.378), City("Luzern",8.31,47.05), City("St. Gallen",9.369,47.424),
        City("Chur",9.528,46.853), City("Lugano",8.948,46.005), City("Sion",7.358,46.227),
        City("Visp",7.882,46.293), City("Brig",7.989,46.319), City("Interlaken",7.87,46.69),
        City("Bellinzona",9.029,46.195), City("Winterthur",8.723,47.5), City("Neuchâtel",6.939,46.997)
    };
    static Station City(string name, double x, double y) { return new Station { Name = name, X = x, Y = y }; }
    static readonly int[][] Corridors = {
        new[] {0,1,2,3,4,6,16,8}, new[] {5,4,7,15,10}, new[] {6,9},
        new[] {1,11,12,13}, new[] {3,14}, new[] {0,1,17,3}, new[] {6,7}
    };

    public RailView(string initialSchedule = null)
    {
        network = new RailNetwork(geography.Tracks);
        Text = "RailView Switzerland";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10);
        ForeColor = Ink;
        BackColor = Color.White;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1190, 770);
        MinimumSize = new Size(860, 580);

        var header = new Panel { Dock = DockStyle.Top, Height = 83, Padding = new Padding(25, 13, 25, 13) };
        var identity = new Panel { Dock = DockStyle.Left, Width = 340 };
        identity.Paint += (sender, args) => DrawLogo(args.Graphics, new RectangleF(0, 5, 46, 46));
        headline.Text = "RailView Switzerland";
        headline.Font = new Font("Segoe UI Semibold", 19);
        headline.SetBounds(59, 0, 325, 32);
        identity.Controls.Add(headline);
        source.SetBounds(61, 34, 275, 21); source.AutoEllipsis = true;
        source.ForeColor = Muted;
        identity.Controls.Add(source);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, Padding = new Padding(0, 7, 0, 0) };
        var scheduleMenu = new ContextMenuStrip();
        scheduleMenu.Items.Add("Ouvrir un horaire", null, (sender, args) => Import());
        scheduleMenu.Items.Add("Télécharger un horaire suisse", null, (sender, args) => OpenLink("https://data.opentransportdata.swiss/fr/dataset/?q=GTFS2020"));
        var scheduleAction = Button("Horaire  ▾", () => { });
        scheduleAction.Click += (sender, args) => scheduleMenu.Show(scheduleAction, new Point(0, scheduleAction.Height + 3));
        commandTips.SetToolTip(scheduleAction, "Importer ou télécharger un horaire");
        actions.Controls.Add(scheduleAction);
        actions.Controls.Add(IconButton("Recentrer la Suisse", "⦿", () => map.ResetView()));
        theme = IconButton("Activer le thème sombre", "◐", ToggleTheme);
        actions.Controls.Add(theme);
        actions.Controls.Add(IconButton("Paramètres des mises à jour en direct", "⚙", ConfigureRealtime));
        header.Controls.Add(actions);
        header.Controls.Add(identity);

        var sidebar = new TableLayoutPanel { Dock = DockStyle.Right, Width = 310, Padding = new Padding(19, 18, 18, 12), RowCount = 6, ColumnCount = 1 };
        foreach (var height in new[] { 27, 35, 36 }) sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, 37));
        sidebar.Controls.Add(new Label { Text = "Rechercher une ligne ou une gare", Dock = DockStyle.Fill, ForeColor = Muted }, 0, 0);
        search.Dock = DockStyle.Fill;
        search.AccessibleName = "Rechercher une ligne ou une gare";
        search.TextChanged += (sender, args) => UpdateTrains();
        sidebar.Controls.Add(search, 0, 1);
        count.Dock = DockStyle.Fill;
        count.Font = new Font("Segoe UI Semibold", 13);
        sidebar.Controls.Add(count, 0, 2);
        list.Dock = DockStyle.Fill;
        list.BorderStyle = BorderStyle.None;
        list.IntegralHeight = false;
        list.AccessibleName = "Trains affichés sur la carte";
        list.DrawMode = DrawMode.OwnerDrawFixed;
        list.ItemHeight = 54;
        list.DrawItem += DrawTrainRow;
        list.DoubleClick += (sender, args) => OpenDetails();
        list.SelectedIndexChanged += (sender, args) => {
            if (!refreshing) selectedId = list.SelectedIndex < 0 ? null : trains[list.SelectedIndex].Key;
            ShowSelection();
        };
        sidebar.Controls.Add(list, 0, 3);
        detail.Dock = DockStyle.Fill;
        detail.Padding = new Padding(11, 8, 9, 0);
        detail.BackColor = ControlSurface;
        detail.Margin = new Padding(0, 6, 0, 5);
        detail.ForeColor = Muted;
        sidebar.Controls.Add(detail, 0, 4);
        details = Button("Voir la fiche du train", OpenDetails);
        sidebar.Controls.Add(details, 0, 5);

        map.Dock = DockStyle.Fill;
        map.AccessibleName = "Carte ferroviaire de la Suisse";
        map.PaintScene = DrawMap;
        map.Pick = point => {
            int index = trains.FindLastIndex(train => Distance(TrainPoint(train), point) < 14);
            if (index >= 0) list.SelectedIndex = index;
        };
        Controls.Add(map);
        Controls.Add(sidebar);
        Controls.Add(header);
        Controls.Add(splash);
        splash.BringToFront();
        splash.Paint += DrawSplash;
        Shown += async (sender, args) => {
            animation.Restart();
            timer.Start();
            if (!string.IsNullOrWhiteSpace(initialSchedule))
            {
                await Task.Delay(500);
                await LoadSchedule(initialSchedule);
            }
        };
        timer.Tick += (sender, args) => {
            if (splash.Visible)
            {
                if (animation.ElapsedMilliseconds >= 1250) splash.Hide();
                else splash.Invalidate();
            }
            var now = DateTime.UtcNow;
            if ((now - lastTick).TotalMilliseconds >= 450)
            {
                lastTick = now;
                PollRealtime(now);
                PollAlerts(now);
                UpdateTrains();
            }
            map.Invalidate();
        };
        FormClosed += (sender, args) => { timer.Dispose(); network.Dispose(); commandTips.Dispose(); scheduleMenu.Dispose(); if (baseMap != null) baseMap.Dispose(); };
        SetSchedule(CreateDemo());
    }

    void ToggleTheme()
    {
        dark = !dark;
        Surface = dark ? Color.FromArgb(23, 28, 36) : Color.White;
        ControlSurface = dark ? Color.FromArgb(44, 53, 67) : Color.FromArgb(243, 246, 249);
        Ink = dark ? Color.FromArgb(232, 240, 246) : Color.FromArgb(27, 39, 49);
        Muted = dark ? Color.FromArgb(168, 187, 201) : Color.FromArgb(82, 102, 116);
        Water = dark ? Color.FromArgb(25, 39, 53) : Color.FromArgb(232, 241, 247);
        theme.AccessibleName = dark ? "Activer le thème clair" : "Activer le thème sombre";
        commandTips.SetToolTip(theme, theme.AccessibleName);
        ApplyTheme(this); mapRevision = -1;
        map.Invalidate();
        list.Invalidate();
    }

    void ApplyTheme(Control control)
    {
        control.BackColor = control is Button || control is TextBox || control == detail ? ControlSurface : Surface;
        control.ForeColor = control == source || control == detail ? Muted : Ink;
        foreach (Control child in control.Controls) ApplyTheme(child);
    }

    Button IconButton(string label, string symbol, Action click)
    {
        var button = Button(symbol, click);
        button.AutoSize = false;
        button.Size = new Size(39, 35);
        button.Padding = Padding.Empty;
        button.Font = new Font("Segoe UI Symbol", 14);
        button.AccessibleName = label;
        commandTips.SetToolTip(button, label);
        return button;
    }

    void OpenLink(string address)
    {
        try { Process.Start(new ProcessStartInfo(address) { UseShellExecute = true }); }
        catch (Exception error) { MessageBox.Show(this, error.Message); }
    }

    static Button Button(string text, Action click)
    {
        var button = new Button { Text = text, AutoSize = true, Height = 35, Padding = new Padding(10, 0, 10, 0),
            FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(243, 246, 249), Cursor = Cursors.Hand };
        button.FlatAppearance.BorderSize = 0;
        button.SizeChanged += (sender, args) => {
            if (button.Width < 18 || button.Height < 18) return;
            using (var round = Rounded(new RectangleF(0, 0, button.Width, button.Height), 8))
            {
                var oldRegion = button.Region;
                button.Region = new Region(round);
                if (oldRegion != null) oldRegion.Dispose();
            }
        };
        button.Click += (sender, args) => click();
        return button;
    }

    async void Import()
    {
        using (var picker = new OpenFileDialog { Title = "Ouvrir un horaire ferroviaire", Filter = "Horaires GTFS ou RailView (*.zip;*.rail)|*.zip;*.rail" })
        {
            if (picker.ShowDialog(this) != DialogResult.OK) return;
            await LoadSchedule(picker.FileName);
        }
    }

    async Task LoadSchedule(string path)
    {
        var focused = ActiveControl;
        Enabled = false;
        UseWaitCursor = true;
        source.Text = "Lecture de l’horaire…";
        try { SetSchedule(await Task.Run(() => Schedule.Load(path))); }
        catch (Exception error)
        {
            SetSource();
            MessageBox.Show(this, error.Message, "Impossible d’ouvrir l’horaire", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally { Enabled = true; UseWaitCursor = false; if (focused != null) focused.Focus(); }
    }

    void SetSource()
    {
        source.Text = schedule.Demo ? "Démonstration · jusqu’à 14 trajets simulés" :
            (realtimeStatus.Length == 0 ? "Horaire GTFS · positions estimées" : realtimeStatus);
    }

    void SetSchedule(Schedule value)
    {
        schedule = value;
        serviceDate = DateTime.MinValue;
        selectedId = null;
        SetSource();
        mapStations = value.Demo ? Cities : Cities.Concat(value.Trips.SelectMany(trip => trip.Calls)
            .Select(call => call.Station).Distinct()).ToArray();
        mapRevision = -1;
        previousPositions.Clear();
        UpdateTrains();
    }

    static Schedule CreateDemo()
    {
        var demo = new Schedule { Demo = true };
        for (int i = 0; i < Corridors.Length; i++)
        {
            for (int direction = 0; direction < 2; direction++)
            {
                var route = direction == 0 ? Corridors[i] : Corridors[i].Reverse().ToArray();
                var trip = new Trip { Id = "demo-" + i + "-" + direction, Line = new[] {"IC 1","IR 26","IC 3","IR 90","IC 61","IC 5","IR 70"}[i] };
                for (int j = 0; j < route.Length; j++)
                    trip.Calls.Add(new Call { Station = Cities[route[j]], Arrival = j * 46, Departure = j * 46 + 3 });
                demo.Trips.Add(trip);
            }
        }
        return demo;
    }

    void UpdateTrains()
    {
        if (schedule == null) return;
        var now = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, SwissTime);
        var query = search.Text.Trim();
        if (!schedule.Demo && now.Date != serviceDate)
        {
            serviceDate = now.Date;
            today = new ServiceWindow(schedule, serviceDate, serviceDate);
            yesterday = new ServiceWindow(schedule, serviceDate.AddDays(-1), serviceDate);
            indexedFeed = null;
        }
        var updated = new List<Train>();
        if (schedule.Demo)
        {
            for (int i = 0; i < schedule.Trips.Count; i++)
            {
                var trip = schedule.Trips[i];
                AddTrain(updated, trip, (animation.Elapsed.TotalSeconds * 1.3 + i * 37) % trip.Calls.Last().Arrival, query, now.Date, now.Date);
            }
        }
        else
        {
            bool fresh = HasFreshRealtime;
            if (fresh && indexedFeed != realtime)
            {
                today.Apply(realtime);
                yesterday.Apply(realtime);
                indexedFeed = realtime;
            }
            double current = now.TimeOfDay.TotalSeconds;
            foreach (var trip in today.At(current, fresh)) AddTrain(updated, trip, current, query, now.Date, now.Date);
            foreach (var trip in yesterday.At(current + 86400, fresh)) AddTrain(updated, trip, current + 86400, query, now.Date.AddDays(-1), now.Date);
        }
        var oldIds = trains.Select(train => train.Key);
        bool changed = !oldIds.SequenceEqual(updated.Select(train => train.Key));
        previousPositions = new Dictionary<string, Train>();
        foreach (var old in trains) previousPositions[old.Key] = old;
        motion.Restart();
        trains = updated;
        if (changed)
        {
            refreshing = true;
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var train in trains)
                list.Items.Add(train.Trip.Line + " " + train.Trip.Calls.Last().Station.Name);
            list.SelectedIndex = trains.FindIndex(train => train.Key == selectedId);
            list.EndUpdate();
            refreshing = false;
        }
        list.Invalidate();
        count.Text = trains.Count == 1 ? "1 train affiché" : trains.Count + " trains affichés";
        ShowSelection();
    }

    static bool Matches(string value, string query)
    {
        return CultureInfo.GetCultureInfo("fr-CH").CompareInfo.IndexOf(value, query, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0;
    }

    void AddTrain(List<Train> output, Trip trip, double seconds, string query, DateTime serviceDay, DateTime currentDay)
    {
        var calls = trip.Calls;

        var update = !schedule.Demo && HasFreshRealtime ? realtime.Find(trip, serviceDay, currentDay) : null;
        if (update != null && update.Cancelled) return;
        int? delay = null;
        if (update != null)
        {
            int nearest = FindNext(calls, seconds);
            delay = update.DelayThrough(calls, nearest, serviceDay, SwissTime);
            if (delay.HasValue) seconds -= delay.Value;
        }
        if (seconds < calls[0].Arrival || seconds >= calls[calls.Count - 1].Departure) return;
        if (query.Length > 0 && !Matches(trip.Line, query) && !calls.Any(stop => Matches(stop.Station.Name, query))) return;
        int index = FindNext(calls, seconds);
        var next = calls[index];
        var previous = index == 0 ? next : calls[index - 1];
        double progress = next.Arrival <= seconds || index == 0 ? 1 :
            (seconds - previous.Departure) / Math.Max(1, next.Arrival - previous.Departure);
        var from = previous.Station;
        var to = next.Station;
        if (next.Arrival <= seconds && index + 1 < calls.Count)
        {
            from = next.Station;
            to = calls[index + 1].Station;
            progress = 0;
        }
        var location = new PointF((float)(from.X + (to.X - from.X) * progress), (float)(from.Y + (to.Y - from.Y) * progress));
        var direction = new PointF((float)(to.X - from.X), (float)(to.Y - from.Y));
        RailPath path = null;
        if (from != to)
        {
            var candidate = network.Find(from, to);
            PointF railLocation, tangent;
            if (candidate.Sample(progress, out railLocation, out tangent))
            {
                path = candidate;
                location = railLocation;
                direction = tangent;
            }
        }
        output.Add(new Train { Trip = trip, Next = next, ServiceDate = serviceDay, Delay = delay, Path = path, Progress = progress,
            HeadingX = direction.X, HeadingY = direction.Y, X = location.X, Y = location.Y,
            Remaining = Math.Max(0, (int)Math.Ceiling((next.Arrival - seconds) / 60)) });
    }

    static int FindNext(List<Call> calls, double seconds)
    {
        int left = 0, right = calls.Count - 1;
        while (left < right)
        {
            int middle = (left + right) / 2;
            if (calls[middle].Departure > seconds) right = middle;
            else left = middle + 1;
        }
        return left;
    }

    bool HasFreshRealtime
    {
        get { return realtime != null && Math.Abs((DateTime.UtcNow - realtime.Timestamp).TotalMinutes) <= 3; }
    }

    async void PollRealtime(DateTime now)
    {
        if (schedule.Demo || string.IsNullOrWhiteSpace(realtimeKey) || now < nextPoll) return;
        nextPoll = now.AddSeconds(45);
        string requestedKey = realtimeKey;
        try
        {
            var feed = await Realtime.Fetch(requestedKey);
            if (IsDisposed || requestedKey != realtimeKey) return;
            realtime = feed;
            realtimeStatus = HasFreshRealtime ? "GTFS-RT · " +
                TimeZoneInfo.ConvertTimeFromUtc(feed.Timestamp, SwissTime).ToString("HH:mm") + " · positions estimées" :
                "GTFS-RT ancien · horaire utilisé";
        }
        catch
        {
            if (IsDisposed || requestedKey != realtimeKey) return;
            realtimeStatus = "GTFS-RT indisponible · données récentes ou horaire";
        }
        SetSource();
    }

    async void PollAlerts(DateTime now)
    {
        if (schedule.Demo || now < nextAlertPoll) return;
        string key = string.IsNullOrWhiteSpace(alertKey) ? realtimeKey : alertKey;
        if (string.IsNullOrWhiteSpace(key)) return;
        nextAlertPoll = now.AddSeconds(90);
        try
        {
            var feed = await Realtime.FetchAlerts(key);
            if (!IsDisposed && key == (string.IsNullOrWhiteSpace(alertKey) ? realtimeKey : alertKey)) alerts = feed;
        }
        catch { }
    }

    void ConfigureRealtime()
    {
        using (var dialog = new Form { Text = "Retards en direct", ClientSize = new Size(460, 217), StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, Font = Font })
        {
            var caption = new Label { Text = "Clé personnelle pour le service GTFS-RT suisse.\nElle reste en mémoire jusqu’à la fermeture de RailView.", AutoSize = true };
            caption.Location = new Point(16, 16);
            var key = new TextBox { UseSystemPasswordChar = true, Text = realtimeKey ?? "", AccessibleName = "Clé GTFS-RT" };
            key.SetBounds(16, 70, 428, 26);
            var accept = Button("Appliquer", () => { dialog.DialogResult = DialogResult.OK; });
            var alertCaption = new Label { Text = "Clé Service Alerts, si différente (facultatif)", AutoSize = true };
            alertCaption.Location = new Point(16, 105);
            var alertEntry = new TextBox { UseSystemPasswordChar = true, Text = alertKey ?? "", AccessibleName = "Clé Service Alerts" };
            alertEntry.SetBounds(16, 131, 428, 26);
            accept.Location = new Point(16, 170);
            var help = Button("Obtenir une clé", () => OpenLink("https://api-manager.opentransportdata.swiss/"));
            help.Location = new Point(125, 170);
            dialog.Controls.AddRange(new Control[] { caption, key, alertCaption, alertEntry, accept, help });
            dialog.AcceptButton = accept;
            ApplyTheme(dialog);
            if (dialog.ShowDialog(this) != DialogResult.OK) return;
            realtimeKey = key.Text.Trim();
            alertKey = alertEntry.Text.Trim();
            alerts = null;
            nextAlertPoll = DateTime.MinValue;
            realtime = null;
            realtimeStatus = "";
            nextPoll = DateTime.MinValue;
            SetSource();
            PollRealtime(DateTime.UtcNow);
            PollAlerts(DateTime.UtcNow);
        }
    }

    Color DelayColor(int? delay)
    {
        if (!delay.HasValue) return dark ? Color.FromArgb(177, 194, 221) : Color.FromArgb(79, 102, 139);
        if (delay.Value < 60) return dark ? Color.FromArgb(69, 201, 139) : Color.FromArgb(22, 136, 82);
        if (delay.Value < 300) return dark ? Color.FromArgb(255, 220, 79) : Color.FromArgb(193, 147, 5);
        if (delay.Value < 900) return dark ? Color.FromArgb(255, 158, 71) : Color.FromArgb(210, 102, 25);
        return dark ? Color.FromArgb(255, 99, 118) : Color.FromArgb(195, 34, 54);
    }

    void DrawDelayLegend(Graphics graphics)
    {
        var entries = new[] { "À l’heure", "1–4 min", "5–14 min", "15+ min", "Sans prévision" };
        var values = new int?[] { 0, 60, 300, 900, null };
        int x = 16;
        int xStart = x;
        int y = map.Height - 56;
        for (int i = 0; i < entries.Length; i++)
        {
            if (x + TextRenderer.MeasureText(entries[i], Font).Width + 16 > map.Width) { x = xStart; y -= 19; }
            using (var fill = new SolidBrush(DelayColor(values[i]))) graphics.FillEllipse(fill, x, y + 4, 8, 8);
            TextRenderer.DrawText(graphics, entries[i], Font, new Point(x + 9, y), Ink);
            x += TextRenderer.MeasureText(entries[i], Font).Width + 17;
        }
    }

    static string DelayText(int? delay)
    {
        if (!delay.HasValue) return "Retard indisponible";
        if (Math.Abs((long)delay.Value) < 60) return "À l’heure selon la prévision";
        return (delay.Value > 0 ? "+" : "−") + Math.Abs(delay.Value / 60) + " min";
    }

    void OpenDetails()
    {
        var train = trains.FirstOrDefault(item => item.Key == selectedId);
        if (train == null) return;
        using (var dialog = new Form { Text = train.Trip.Line + " · " + train.Trip.Calls.Last().Station.Name,
            ClientSize = new Size(630, 470), StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, Font = Font })
        {
            var title = new Label { Text = train.Trip.Calls.First().Station.Name + " → " + train.Trip.Calls.Last().Station.Name +
                "\n" + (schedule.Demo ? "Trajet simulé" : DelayText(train.Delay) + " · Position estimée"),
                Dock = DockStyle.Top, Height = 66, Padding = new Padding(15, 9, 10, 0) };
            var stops = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, AccessibleName = "Arrêts et heures du train" };
            stops.Columns.Add("Arrêt", 250);
            stops.Columns.Add("Arrivée prévue", 116);
            stops.Columns.Add("Départ prévu", 116);
            stops.Columns.Add("Prévision GTFS-RT", 135);
            var currentDay = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, SwissTime).Date;
            var update = HasFreshRealtime ? realtime.Find(train.Trip, train.ServiceDate, currentDay) : null;
            for (int index = 0; index < train.Trip.Calls.Count; index++)
            {
                var stop = train.Trip.Calls[index];
                var row = new ListViewItem(stop.Station.Name);
                row.SubItems.Add(schedule.Demo ? "—" : train.ServiceDate.AddSeconds(stop.Arrival).ToString("HH:mm"));
                row.SubItems.Add(schedule.Demo ? "—" : train.ServiceDate.AddSeconds(stop.Departure).ToString("HH:mm"));
                int? delay = update == null ? null : update.DelayThrough(train.Trip.Calls, index, train.ServiceDate, SwissTime);
                row.SubItems.Add(delay.HasValue ? DelayText(delay) : "—");
                stops.Items.Add(row);
            }
            string[] notices = alerts == null || schedule.Demo ? new string[0] : alerts.For(train.Trip, train.ServiceDate, DateTime.UtcNow).Take(3).ToArray();
            var explanation = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None,
                Dock = DockStyle.Bottom, Height = notices.Length == 0 ? 30 : 100, AccessibleName = "Alertes officielles",
                Text = notices.Length > 0 ? string.Join(Environment.NewLine + Environment.NewLine, notices) :
                    (train.Delay.GetValueOrDefault() >= 60 ? "Motif du retard indisponible." : ""),
                Visible = notices.Length > 0 || train.Delay.GetValueOrDefault() >= 60 };
            dialog.Controls.Add(stops);
            dialog.Controls.Add(explanation);
            var reference = new Label { Text = schedule.Demo ? "Démonstration" : "Identifiant : " + train.Trip.Id, Dock = DockStyle.Bottom,
                Height = 30, Padding = new Padding(12, 4, 0, 0), AutoEllipsis = true };

            dialog.Controls.Add(reference);
            dialog.Controls.Add(title);
            ApplyTheme(dialog);
            dialog.ShowDialog(this);
        }
    }

    void ShowSelection()
    {
        var selected = trains.FirstOrDefault(train => train.Key == selectedId);
        if (details != null) details.Visible = selected != null;
        if (selected != null)
            detail.Text = (selected.Remaining == 0 ? "À quai · " : "Prochain arrêt · ") + selected.Next.Station.Name +
                (selected.Remaining == 0 || schedule.Demo ? "" : " · " + selected.Remaining + " min") +
                (schedule.Demo ? "" : Environment.NewLine + DelayText(selected.Delay)) +
                (selected.Path == null ? Environment.NewLine + "Tracé non associé" : "");
        else if (!schedule.Demo && (serviceDate < schedule.First || serviceDate > schedule.Last))
            detail.Text = "Cet horaire ne couvre pas la date d’aujourd’hui.";
        else
            detail.Text = trains.Count == 0 ? "Aucun train pour cette recherche ou à cette heure." : "Sélectionnez un train pour voir son prochain arrêt.";
    }

    void DrawTrainRow(object sender, DrawItemEventArgs args)
    {
        if (args.Index < 0 || args.Index >= trains.Count) return;
        var train = trains[args.Index];
        var rect = args.Bounds;
        bool selected = (args.State & DrawItemState.Selected) != 0;
        using (var fill = new SolidBrush(selected ? (dark ? Color.FromArgb(73, 37, 54) : Color.FromArgb(248, 227, 233)) : Surface))
            args.Graphics.FillRectangle(fill, rect);
        TextRenderer.DrawText(args.Graphics, train.Trip.Line, Font, new Rectangle(rect.X + 9, rect.Y + 4, rect.Width - 17, 22), dark ? Color.FromArgb(255, 134, 159) : Accent, TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(args.Graphics, train.Trip.Calls[0].Station.Name + " → " + train.Trip.Calls.Last().Station.Name, Font,
            new Rectangle(rect.X + 9, rect.Y + 27, rect.Width - 17, 22), Ink, TextFormatFlags.EndEllipsis);
        if ((args.State & DrawItemState.Focus) != 0) args.DrawFocusRectangle();
    }

    static float Distance(PointF a, PointF b) { return Math.Abs(a.X - b.X) + Math.Abs(a.Y - b.Y); }

    PointF TrainPoint(Train train)
    {
        double angle;
        return TrainPoint(train, out angle);
    }

    PointF TrainPoint(Train train, out double angle)
    {
        angle = Math.Atan2(-train.HeadingY * 1.46, train.HeadingX);
        Train previousTrain;
        if (!previousPositions.TryGetValue(train.Key, out previousTrain) ||
            Math.Abs(previousTrain.X - train.X) > .095 || Math.Abs(previousTrain.Y - train.Y) > .095)
            return map.Project(train.X, train.Y);
        double fraction = Math.Min(1, motion.Elapsed.TotalMilliseconds / 450.0);
        if (train.Path != null)
        {
            PointF point, tangent;
            if (train.Path == previousTrain.Path &&
                train.Path.Sample(previousTrain.Progress + (train.Progress - previousTrain.Progress) * fraction, out point, out tangent))
            {
                angle = Math.Atan2(-tangent.Y * 1.46, tangent.X);
                return map.Project(point.X, point.Y);
            }
            return map.Project(train.X, train.Y);
        }
        return map.Project(previousTrain.X + (train.X - previousTrain.X) * fraction,
            previousTrain.Y + (train.Y - previousTrain.Y) * fraction);
    }

    void DrawBase(Graphics g)
    {
        g.Clear(Water);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var grid = new Pen(dark ? Color.FromArgb(38, 56, 71) : Color.FromArgb(210, 225, 235)))
        {
            for (double x = 5; x < 12; x += .5) g.DrawLine(grid, map.Project(x, 45), map.Project(x, 49));
            for (double y = 45; y < 49; y += .5) g.DrawLine(grid, map.Project(5, y), map.Project(12, y));
        }
        using (var polygon = new GraphicsPath(FillMode.Alternate))
        using (var land = new SolidBrush(dark ? Color.FromArgb(39, 51, 61) : Color.FromArgb(248, 250, 248)))
        using (var edge = new Pen(dark ? Color.FromArgb(67, 85, 94) : Color.FromArgb(194, 211, 211), 1.2f))
        {
            foreach (var ring in geography.Boundaries)
            {
                var outline = ProjectLine(ring);
                if (outline.Length >= 3) polygon.AddPolygon(outline);
            }
            if (polygon.PointCount > 0)
            {
                g.FillPath(land, polygon);
                g.DrawPath(edge, polygon);
            }
        }
        using (var line = new Pen(dark ? Color.FromArgb(102, 135, 153) : Color.FromArgb(136, 163, 179), map.ZoomLevel < 1.5 ? 1.15f : 1.8f))
        foreach (var track in geography.Tracks)
        {
            var topLeft = map.Project(track.West, track.North);
            var bottomRight = map.Project(track.East, track.South);
            if (bottomRight.X < 0 || topLeft.X > map.Width || bottomRight.Y < 0 || topLeft.Y > map.Height) continue;
            var points = ProjectLine(track.Points);
            if (points.Length > 1) g.DrawLines(line, points);
        }
        var labels = new List<Rectangle>();
        var names = new HashSet<string>(StringComparer.CurrentCultureIgnoreCase);
        using (var ring = new Pen(Muted))
        {
            foreach (var city in Cities) DrawPlace(g, city, labels, names, ring, 4);
            if (map.ZoomLevel >= 2.4)
            {
                using (var stationInk = new SolidBrush(dark ? Color.FromArgb(194, 218, 230) : Color.FromArgb(85, 123, 149)))
                for (int i = Cities.Length; i < mapStations.Length; i++)
                {
                    var station = mapStations[i];
                    var point = map.Project(station.X, station.Y);
                    if (point.X < 0 || point.Y < 0 || point.X >= map.Width || point.Y >= map.Height - 57) continue;
                    float radius = map.ZoomLevel >= 8 ? 2.2f : 1.5f;
                    g.FillRectangle(stationInk, point.X - radius, point.Y - radius, radius * 2, radius * 2);
                    if (map.ZoomLevel >= 4) DrawPlace(g, station, labels, names, ring, 2, false);
                }
            }
            int minPopulation = map.ZoomLevel < 1.8 ? 49000 : map.ZoomLevel < 3 ? 9000 : map.ZoomLevel < 6 ? 1900 :
                map.ZoomLevel < 10 ? 900 : map.ZoomLevel < 16 ? 100 : 20;
            foreach (var city in geography.Places)
            {
                if (city.Population < minPopulation) break;
                DrawPlace(g, city, labels, names, ring, 2);
            }
        }
    }

    PointF[] ProjectLine(PointF[] coordinates)
    {
        var points = new List<PointF>();
        foreach (var vertex in coordinates)
        {
            var projected = map.Project(vertex.X, vertex.Y);
            if (points.Count == 0 || Distance(points[points.Count - 1], projected) >= .55f)
                points.Add(projected);
        }
        var end = coordinates[coordinates.Length - 1];
        points.Add(map.Project(end.X, end.Y));
        return points.ToArray();
    }

    void DrawPlace(Graphics g, Station city, List<Rectangle> labels, HashSet<string> names, Pen ring, int radius, bool drawDot = true)
    {
        var p = map.Project(city.X, city.Y);
        if (p.X < 5 || p.Y < 4 || p.X > map.Width - 22 || p.Y > map.Height - 49 || names.Contains(city.Name)) return;
        var bounds = new Rectangle((int)p.X + 5, (int)p.Y + 3, TextRenderer.MeasureText(city.Name, Font).Width, 21);
        if (bounds.Right > map.Width - 4 || labels.Any(label => label.IntersectsWith(bounds))) return;
        labels.Add(bounds);
        names.Add(city.Name);
        g.FillEllipse(Brushes.White, p.X - radius, p.Y - radius, radius * 2, radius * 2);
        g.DrawEllipse(ring, p.X - radius, p.Y - radius, radius * 2, radius * 2);
        TextRenderer.DrawText(g, city.Name, Font, bounds, Ink);
    }

    void DrawMap(Graphics g)
    {
        if (map.Width < 1 || map.Height < 1) return;
        if (baseMap == null || baseMap.Size != map.ClientSize || mapRevision != map.Revision)
        {
            if (baseMap != null) baseMap.Dispose();
            baseMap = new Bitmap(map.Width, map.Height);
            using (var surface = Graphics.FromImage(baseMap)) DrawBase(surface);
            mapRevision = map.Revision;
        }
        g.DrawImageUnscaled(baseMap, 0, 0);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var marker = new SolidBrush(DelayColor(null)))
        using (var outline = new Pen(dark ? Color.FromArgb(243, 227, 232) : Color.White, 1.25f) { LineJoin = LineJoin.Round })
        foreach (var train in trains.OrderBy(train => train.Key == selectedId))
        {
            double angle;
            var p = TrainPoint(train, out angle);
            if (p.X < -18 || p.X > map.Width + 18 || p.Y < -18 || p.Y > map.Height + 18) continue;
            bool active = train.Key == selectedId;
            float radius = active ? 11 : 7;
            if (active)
            using (var halo = new SolidBrush(Color.FromArgb(65, Accent)))
            {
                float spread = 16 + (float)(3 * Math.Sin(animation.Elapsed.TotalSeconds * 5));
                g.FillEllipse(halo, p.X - spread, p.Y - spread, spread * 2, spread * 2);
            }

            float x = (float)Math.Cos(angle), y = (float)Math.Sin(angle);
            var arrow = new[] {
                new PointF(p.X + x * radius, p.Y + y * radius),
                new PointF(p.X - x * radius * .72f - y * radius * .63f, p.Y - y * radius * .72f + x * radius * .63f),
                new PointF(p.X - x * radius * .35f, p.Y - y * radius * .35f),
                new PointF(p.X - x * radius * .72f + y * radius * .63f, p.Y - y * radius * .72f - x * radius * .63f)
            };
            marker.Color = DelayColor(train.Delay);
            if (train.Path != null) g.FillPolygon(marker, arrow);
            else
            {
                using (var hollow = new SolidBrush(Surface)) g.FillPolygon(hollow, arrow);
                outline.Color = marker.Color;
            }
            g.DrawPolygon(outline, arrow);
            outline.Color = dark ? Color.FromArgb(243, 227, 232) : Color.White;

        }
        DrawDelayLegend(g);
        TextRenderer.DrawText(g, "Réseau OFT · swisstopo · Estimations", Font,
            new Point(16, map.Height - 31), Muted);
    }

    static GraphicsPath Rounded(RectangleF rect, float radius)
    {
        float corner = radius * 2;
        var path = new GraphicsPath();
        path.AddArc(rect.X, rect.Y, corner, corner, 180, 90);
        path.AddArc(rect.Right - corner, rect.Y, corner, corner, 270, 90);
        path.AddArc(rect.Right - corner, rect.Bottom - corner, corner, corner, 0, 90);
        path.AddArc(rect.X, rect.Bottom - corner, corner, corner, 90, 90);
        path.CloseFigure();
        return path;
    }

    static void DrawLogo(Graphics graphic, RectangleF bounds)
    {
        var state = graphic.Save();
        graphic.SmoothingMode = SmoothingMode.AntiAlias;
        graphic.TranslateTransform(bounds.X, bounds.Y);
        graphic.ScaleTransform(bounds.Width / 96, bounds.Height / 96);
        using (var red = new SolidBrush(Accent))
        using (var tile = Rounded(new RectangleF(0, 0, 96, 96), 24))
        using (var train = Rounded(new RectangleF(30, 20, 36, 48), 12))
        using (var pen = new Pen(Color.White, 5) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            graphic.FillPath(red, tile);
            graphic.DrawPath(pen, train);
            graphic.DrawLine(pen, 32, 43, 64, 43);
            graphic.DrawLine(pen, 38, 68, 32, 77);
            graphic.DrawLine(pen, 58, 68, 64, 77);
            graphic.FillEllipse(Brushes.White, 37, 53, 6, 6);
            graphic.FillEllipse(Brushes.White, 53, 53, 6, 6);
        }
        graphic.Restore(state);
    }

    void DrawSplash(object sender, PaintEventArgs args)
    {
        var g = args.Graphics;
        g.Clear(Color.White);
        double progress = Math.Min(1, animation.Elapsed.TotalMilliseconds / 540.0);
        double ease = 1 - Math.Pow(1 - progress, 3);
        float size = (float)(65 + 30 * ease);
        float x = splash.Width / 2f, y = splash.Height / 2f - 40;
        DrawLogo(g, new RectangleF(x - size / 2, y - size / 2 + (float)(18 * (1 - ease)), size, size));
        using (var font = new Font("Segoe UI Semibold", 23))
            TextRenderer.DrawText(g, "RailView Switzerland", font, new Rectangle(0, (int)y + 66, splash.Width, 45), Ink, TextFormatFlags.HorizontalCenter);
        using (var pen = new Pen(Accent, 3) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            float width = Math.Min(115, (float)animation.Elapsed.TotalMilliseconds * .1f);
            g.DrawLine(pen, x - 57.5f, y + 125, x - 57.5f + width, y + 125);
        }
    }

    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "--check-alert")
        {
            try
            {
                var alerts = Realtime.ParseAlerts(File.ReadAllBytes(args[1]));
                var date = new DateTime(2026, 12, 3);
                var notice = alerts.For(new Trip { Id = "example" }, date, DateTime.SpecifyKind(date, DateTimeKind.Utc)).Single();
                if (!notice.Contains("Incident technique") || !notice.Contains("Panne de signalisation"))
                    Environment.ExitCode = 2;
            }
            catch { Environment.ExitCode = 2; }
            return;
        }
        if (args.Length == 2 && args[0] == "--check-rt")
        {
            try
            {
                var feed = Realtime.Parse(File.ReadAllBytes(args[1]));
                var date = new DateTime(2026, 12, 3);
                var update = feed.Find(new Trip { Id = "example" }, date, date);
                if (update == null || update.DelayAt(new Call { Order = 5 }, date, SwissTime) != 180)
                    Environment.ExitCode = 2;
            }
            catch { Environment.ExitCode = 2; }
            return;
        }
        if (args.Length == 2 && args[0] == "--check-gtfs")
        {
            try { Environment.ExitCode = Schedule.Load(args[1]).Trips.Count > 0 ? 0 : 2; }
            catch { Environment.ExitCode = 2; }
            return;
        }
        if (args.Length == 2 && args[0] == "--export-icon")
        {
            using (var bitmap = new Bitmap(96, 96))
            {
                using (var graphic = Graphics.FromImage(bitmap)) DrawLogo(graphic, new RectangleF(0, 0, 96, 96));
                using (var png = new MemoryStream())
                using (var writer = new BinaryWriter(File.Create(args[1])))
                {
                    bitmap.Save(png, System.Drawing.Imaging.ImageFormat.Png);
                    writer.Write((short)0);
                    writer.Write((short)1);
                    writer.Write((short)1);
                    writer.Write(new byte[] { 96, 96, 0, 0 });
                    writer.Write((short)1);
                    writer.Write((short)32);
                    writer.Write((int)png.Length);
                    writer.Write(22);
                    writer.Write(png.ToArray());
                }
            }
            return;
        }
        if (args.Length == 3 && args[0] == "--export-schedule")
        {
            try { Schedule.Load(args[1]).Export(args[2]); }
            catch { Environment.ExitCode = 2; }
            return;
        }
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        string initialSchedule = args.Length == 1 ? args[0] : null;
        bool packageCheck = args.Length >= 1 && args[0] == "--check-package";
        if (args.Length == 0 || packageCheck)
        {
            var swissNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, SwissTime);
            int year;
            var december = new DateTime(swissNow.Year, 12, 1);
            var transition = december.AddDays((7 - (int)december.DayOfWeek) % 7 + 7);
            if (swissNow.Date >= transition) year = swissNow.Year + 1;
            else year = swissNow.Year;
            var candidate = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Swiss timetable " + year + ".rail");
            if (File.Exists(candidate)) initialSchedule = candidate;
        }
        var window = new RailView(initialSchedule);
        if (packageCheck)
        {
            var probe = new Timer { Interval = 300 };
            var deadline = DateTime.UtcNow.AddSeconds(45);
            DateTime? loaded = null;
            window.Shown += (sender, eventArgs) => probe.Start();
            probe.Tick += (sender, eventArgs) => {
                if (window.schedule.Demo && DateTime.UtcNow < deadline) return;
                if (!window.schedule.Demo && args.Length == 2)
                {
                    if (!loaded.HasValue) loaded = DateTime.UtcNow;
                    if ((DateTime.UtcNow - loaded.Value).TotalSeconds < 5) return;
                    int matched = window.trains.Count(train => train.Path != null);
                    File.WriteAllText(args[1], matched + "/" + window.trains.Count + " active trains on official tracks");
                    if (window.trains.Count > 4 && matched == 0) Environment.ExitCode = 2;
                }
                probe.Stop();
                var homeDate = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, SwissTime).Date;
                if (window.schedule.Demo || !window.schedule.Trips.Any(trip => window.schedule.Runs(trip, homeDate)) ||
                    window.source.Text.Contains("Démonstration")) Environment.ExitCode = 2;
                probe.Dispose();
                window.Close();
            };
        }
        if (args.Length == 2 && (args[0] == "--check-ui" || args[0] == "--check-ui-dark"))
        {
            var check = new Timer { Interval = 1900 };
            window.Shown += (sender, eventArgs) => check.Start();
            check.Tick += (sender, eventArgs) => {
                check.Stop();
                try
                {
                    if (window.splash.Visible || window.trains.Count < 2) throw new InvalidOperationException();
                    if (!window.trains.Any(train => window.previousPositions.ContainsKey(train.Key) &&
                        window.previousPositions[train.Key].X != train.X)) throw new InvalidOperationException();
                    window.search.Text = "Genève";
                    if (window.trains.Count == 0 || window.trains.Count >= 14) throw new InvalidOperationException();
                    window.search.Clear();
                    window.list.SelectedIndex = 0;
                    if (string.IsNullOrEmpty(window.selectedId)) throw new InvalidOperationException();
                    if (args[0] == "--check-ui-dark") window.ToggleTheme();
                    if (window.geography.Boundaries.SelectMany(ring => ring).Any(station => {
                        var point = window.map.Project(station.X, station.Y);
                        return point.X < 0 || point.Y < 0 || point.X > window.map.Width || point.Y > window.map.Height;
                    })) throw new InvalidOperationException();
                    using (var bitmap = new Bitmap(window.Width, window.Height))
                    {
                        window.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                        bitmap.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                catch { Environment.ExitCode = 2; }
                check.Dispose();
                window.Close();
            };
        }
        Application.Run(window);
    }
}

sealed class MapPanel : Panel
{
    public Action<Graphics> PaintScene;
    public Action<Point> Pick;
    float zoom = 1, target = 1;
    public int Revision { get; private set; }
    PointF offset;
    PointF zoomPivot;
    Point previous, origin;
    bool dragging;

    public MapPanel()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.Selectable | ControlStyles.ResizeRedraw, true);
        TabStop = true;
        Cursor = Cursors.Hand;
        MouseWheel += (sender, args) => Zoom(args.Delta > 0, args.Location);
        MouseDown += (sender, args) => {
            if (args.Button != MouseButtons.Left) return;
            Focus(); origin = previous = args.Location; dragging = true; Capture = true;
        };
        MouseMove += (sender, args) => {
            if (!dragging) return;
            offset.X += args.X - previous.X; offset.Y += args.Y - previous.Y;
            previous = args.Location;
            Revision++;
            Invalidate();
        };
        MouseUp += (sender, args) => {
            if (!dragging) return;
            dragging = false; Capture = false;
            if (Math.Abs(args.X - origin.X) + Math.Abs(args.Y - origin.Y) < 5 && Pick != null) Pick(args.Location);
        };
        MouseCaptureChanged += (sender, args) => { if (!Capture) dragging = false; };
        KeyDown += (sender, args) => {
            if (args.KeyCode == Keys.Add || args.KeyCode == Keys.Oemplus) Zoom(true, CenterPoint);
            if (args.KeyCode == Keys.Subtract || args.KeyCode == Keys.OemMinus) Zoom(false, CenterPoint);
            if (args.KeyCode == Keys.Home) ResetView();
            if (args.KeyCode == Keys.Left) offset.X += 35;
            if (args.KeyCode == Keys.Right) offset.X -= 35;
            if (args.KeyCode == Keys.Up) offset.Y += 35;
            if (args.KeyCode == Keys.Down) offset.Y -= 35;
            Revision++;
            Invalidate();
        };
    }
    PointF CenterPoint { get { return new PointF(Width / 2f, (Height - 32) / 2f); } }
    protected override bool IsInputKey(Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        return key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down || base.IsInputKey(keyData);
    }
    void Zoom(bool plus, PointF pivot)
    {
        zoomPivot = pivot;
        target = Math.Max(.7f, Math.Min(34f, target * (plus ? 1.22f : .82f)));
        Invalidate();
    }
    public float ZoomLevel { get { return zoom; } }
    public void ResetView() { offset = PointF.Empty; zoomPivot = CenterPoint; target = 1; Revision++; Invalidate(); }
    public PointF Project(double longitude, double latitude)
    {
        double scale = Math.Min(Width / 5.25, (Height - 32) / 3.30) * zoom;
        return new PointF((float)(Width / 2.0 + (longitude - 8.225) * scale + offset.X),
            (float)((Height - 32) / 2.0 - (latitude - 46.815) * scale * 1.46 + offset.Y));
    }
    protected override void OnPaint(PaintEventArgs args)
    {
        if (zoom != target)
        {
            float nextZoom = Math.Abs(target - zoom) < .008f ? target : zoom + (target - zoom) * .25f;
            var center = CenterPoint;
            float ratio = nextZoom / zoom;
            offset.X = zoomPivot.X - center.X + (center.X + offset.X - zoomPivot.X) * ratio;
            offset.Y = zoomPivot.Y - center.Y + (center.Y + offset.Y - zoomPivot.Y) * ratio;
            zoom = nextZoom;
            Revision++;
        }
        if (PaintScene != null) PaintScene(args.Graphics);
        base.OnPaint(args);
    }
}
