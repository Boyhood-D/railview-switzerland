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
[assembly: System.Reflection.AssemblyVersion("0.3.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("0.3.0.0")]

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
    const int PositionRefreshMilliseconds = 3000;
    static readonly int[] FeedIntervals = { 35, 45, 60, 90 };
    static readonly int?[] DemoDelays = { 0, 180, 540, 1080, null };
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
    readonly SearchField searchField;
    readonly Preferences preferences = Preferences.Load();
    string detailsPreview;
    string settingsPreview;
    readonly ListBox list = new ListBox();
    readonly Label count = new Label();
    readonly Label detail = new Label();
    readonly Label followTitle = new Label();
    readonly Label followSource = new Label();
    readonly Label followProgress = new Label();
    readonly Panel followTimeline = new Panel();
    Train timelineTrain;
    int timelineStop;
    readonly Label[] upcoming = { new Label(), new Label(), new Label() };
    readonly Button followCamera;
    bool cameraFollowing;
    readonly Panel followCard = new Panel();
    readonly TableLayoutPanel sidebar;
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
    string formationKey = Environment.GetEnvironmentVariable("RAILVIEW_FORMATION_KEY");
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
        KeyPreview = true;
        KeyDown += (sender, args) => {
            if (args.Control && args.KeyCode == Keys.F) { ToggleTrainList(true); search.Focus(); search.SelectAll(); args.SuppressKeyPress = true; }
            if (args.KeyCode == Keys.Escape && search.Focused) { search.Clear(); args.SuppressKeyPress = true; }
        };
        Text = "RailView Switzerland";
        Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 10);
        ForeColor = Ink;
        BackColor = Color.White;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1190, 770);
        MinimumSize = new Size(860, 580);

        var header = new Panel { Height = 67, Padding = new Padding(15, 8, 12, 8) };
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
        var scheduleAction = new ToolbarButton(DesktopGlyph.Chevron, "Horaire") { BackColor = ControlSurface, ForeColor = Ink };
        scheduleAction.Click += (sender, args) => {
            scheduleMenu.BackColor = Surface;
            scheduleMenu.ForeColor = Ink;
            foreach (ToolStripItem item in scheduleMenu.Items) item.ForeColor = Ink;
            scheduleMenu.Show(scheduleAction, new Point(0, scheduleAction.Height + 3));
        };
        commandTips.SetToolTip(scheduleAction, "Importer ou télécharger un horaire");
        actions.Controls.Add(IconButton("Rechercher un train", DesktopGlyph.Search, () => ToggleTrainList(!sidebar.Visible)));
        actions.Controls.Add(scheduleAction);
        actions.Controls.Add(IconButton("Recentrer la Suisse", DesktopGlyph.Center, () => { cameraFollowing = false; if (followCamera != null) followCamera.Text = "Suivre le train"; map.ResetView(); }));
        theme = IconButton("Activer le thème sombre", DesktopGlyph.Theme, ToggleTheme);
        actions.Controls.Add(theme);
        actions.Controls.Add(IconButton("Paramètres", DesktopGlyph.Settings, ConfigureRealtime));
        header.Controls.Add(actions);
        header.Controls.Add(identity);

        sidebar = new TableLayoutPanel { Width = 310, Visible = false, Padding = new Padding(14, 12, 14, 12), RowCount = 3, ColumnCount = 1 };
        foreach (var height in new[] { 45, 38 }) sidebar.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
        sidebar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));



        searchField = new SearchField(search) { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 6) };
        searchField.SetColors(ControlSurface, Ink, Muted);
        search.AccessibleName = "Rechercher une ligne ou une gare";
        search.TextChanged += (sender, args) => UpdateTrains();
        sidebar.Controls.Add(searchField, 0, 0);
        count.Dock = DockStyle.Fill;
        count.TextAlign = ContentAlignment.MiddleLeft;
        count.Font = new Font("Segoe UI Semibold", 13);
        sidebar.Controls.Add(count, 0, 1);
        list.Dock = DockStyle.Fill;
        list.BorderStyle = BorderStyle.None;
        list.IntegralHeight = false;
        list.AccessibleName = "Trains affichés sur la carte";
        list.DrawMode = DrawMode.OwnerDrawFixed;
        list.ItemHeight = 54;
        list.DrawItem += DrawTrainRow;
        list.MouseClick += (sender, args) => {
            if (preferences.ClickDetails && args.Button == MouseButtons.Left && list.IndexFromPoint(args.Location) >= 0)
                OpenDetails();
        };
        list.DoubleClick += (sender, args) => { if (!preferences.ClickDetails) OpenDetails(); };
        list.KeyDown += (sender, args) => {
            if (args.KeyCode == Keys.Enter) { OpenDetails(); args.SuppressKeyPress = true; }
        };
        list.SelectedIndexChanged += (sender, args) => {
            if (!refreshing) selectedId = list.SelectedIndex < 0 ? null : trains[list.SelectedIndex].Key;
            ShowSelection();
        };
        sidebar.Controls.Add(list, 0, 2);
        followCard.Size = new Size(390, 298);
        using (var cardShape = DesktopArt.Rounded(new RectangleF(0, 0, 390, 298), 18))
            followCard.Region = new Region(cardShape);
        followCard.Visible = false;
        followTitle.Font = new Font("Segoe UI Semibold", 13);
        followTitle.AutoEllipsis = true;
        followTitle.SetBounds(17, 12, 303, 31);
        followSource.SetBounds(17, 43, 348, 22);
        followProgress.SetBounds(17, 101, 348, 22);
        detail.Font = new Font("Segoe UI Semibold", 12);
        detail.SetBounds(17, 67, 354, 32);
        detail.AutoEllipsis = true;
        for (int i = 0; i < upcoming.Length; i++)
        {
            upcoming[i].SetBounds(17, 176 + i * 24, 350, 23);
            upcoming[i].AutoEllipsis = true;
            followCard.Controls.Add(upcoming[i]);
        }
        details = Button("Fiche complète", OpenDetails);
        details.Location = new Point(197, 252);
        followCamera = Button("Suivre le train", () => {
            cameraFollowing = !cameraFollowing;
            var train = trains.FirstOrDefault(item => item.Key == selectedId);
            if (cameraFollowing && train != null) map.BeginTracking(train.X, train.Y);
            ShowSelection();
        });
        followCamera.Location = new Point(16, 252);
        var closeFollow = IconButton("Fermer le suivi", DesktopGlyph.Close, () => {
            list.ClearSelected();
            selectedId = null;
            ShowSelection();
        });
        closeFollow.Location = new Point(338, 9);
        followTimeline.SetBounds(17, 124, 354, 48);
        followTimeline.AccessibleName = "Progression du train entre les arrêts";
        followTimeline.Paint += DrawFollowTimeline;
        followCard.Controls.AddRange(new Control[] { followTitle, followSource, detail, followProgress, followTimeline, details, followCamera, closeFollow });

        map.Dock = DockStyle.Fill;
        var zoomButtons = new FlowLayoutPanel { Name = "MapZoom", AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            BackColor = Surface, Padding = Padding.Empty, Anchor = AnchorStyles.Top | AnchorStyles.Right };
        zoomButtons.Controls.Add(IconButton("Zoom avant", DesktopGlyph.Plus, () => map.ZoomAtCenter(true)));
        zoomButtons.Controls.Add(IconButton("Zoom arrière", DesktopGlyph.Minus, () => map.ZoomAtCenter(false)));
        map.Controls.Add(zoomButtons);
        Action placeOverlays = () => {
            header.SetBounds(14, 12, Math.Max(1, map.Width - 28), 67);
            sidebar.SetBounds(map.Width - 324, 91, 310, Math.Max(180, map.Height - 160));
            zoomButtons.Location = new Point(map.Width - zoomButtons.Width - (sidebar.Visible ? 338 : 15), 91);
            followCard.Location = new Point(sidebar.Visible ? 15 : map.Width - followCard.Width - 15, Math.Max(92, map.Height - followCard.Height - 72));
        };
        map.Resize += (sender, args) => placeOverlays();
        sidebar.VisibleChanged += (sender, args) => placeOverlays();
        map.AccessibleName = "Carte ferroviaire de la Suisse";
        map.PaintScene = DrawMap;
        map.ManualPan = () => {
            if (!cameraFollowing) return;
            cameraFollowing = false;
            followCamera.Text = "Suivre le train";
        };
        map.Pick = point => {
            int index = trains.FindLastIndex(train => Distance(TrainPoint(train), point) < 14);
            if (index >= 0)
            {
                list.SelectedIndex = index;
                if (preferences.ClickDetails) OpenDetails();
            }
        };
        Controls.Add(map);
        map.Controls.AddRange(new Control[] { sidebar, followCard, header });
        placeOverlays();
        Controls.Add(splash);
        splash.BringToFront();
        splash.Paint += DrawSplash;
        Shown += async (sender, args) => {
            DesktopArt.ApplyFrame(this, dark);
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
                if (preferences.ReduceMotion || animation.ElapsedMilliseconds >= 1250) splash.Hide();
                else splash.Invalidate();
            }
            var now = DateTime.UtcNow;
            bool refreshed = (now - lastTick).TotalMilliseconds >= PositionRefreshMilliseconds;
            if (refreshed)
            {
                lastTick = now;
                PollRealtime(now);
                PollAlerts(now);
                UpdateTrains();
            }
            if (!preferences.ReduceMotion || refreshed) map.Invalidate();
        };
        FormClosed += (sender, args) => { timer.Dispose(); network.Dispose(); commandTips.Dispose(); scheduleMenu.Dispose(); if (baseMap != null) baseMap.Dispose(); };
        SetSchedule(CreateDemo());
        ApplyPreferences();
    }

    void ToggleTheme()
    {
        preferences.Dark = !dark;
        ApplyPreferences();
        SavePreferences(true);
    }

    void ApplyPreferences()
    {
        dark = preferences.Dark;
        DesktopArt.ApplyFrame(this, dark);
        map.SmoothZoom = !preferences.ReduceMotion;
        Surface = dark ? Color.FromArgb(23, 28, 36) : Color.White;
        ControlSurface = dark ? Color.FromArgb(44, 53, 67) : Color.FromArgb(243, 246, 249);
        Ink = dark ? Color.FromArgb(232, 240, 246) : Color.FromArgb(27, 39, 49);
        Muted = dark ? Color.FromArgb(168, 187, 201) : Color.FromArgb(82, 102, 116);
        Water = dark ? Color.FromArgb(25, 39, 53) : Color.FromArgb(232, 241, 247);
        theme.AccessibleName = dark ? "Activer le thème clair" : "Activer le thème sombre";
        commandTips.SetToolTip(theme, theme.AccessibleName);
        ApplyTheme(this);
        searchField.SetColors(ControlSurface, Ink, Muted);
        mapRevision = -1;
        map.Invalidate();
        list.Invalidate();
    }

    void ApplyTheme(Control control)
    {
        control.BackColor = control is Button || control is TextBox || control == detail ? ControlSurface : control.Name == "MapZoom" ? Water : Surface;
        control.ForeColor = control == source || control == detail ? Muted : Ink;
        foreach (Control child in control.Controls) ApplyTheme(child);
    }

    void SavePreferences(bool quiet)
    {
        try { preferences.Save(); }
        catch (Exception error)
        {
            if (!quiet && (error is IOException || error is UnauthorizedAccessException))
                MessageBox.Show(this, "Les réglages sont actifs pour cette session. Le dossier de l’application est en lecture seule.",
                    "Enregistrement des paramètres", MessageBoxButtons.OK, MessageBoxIcon.Information);
            else if (!(error is IOException || error is UnauthorizedAccessException)) throw;
        }
    }

    Button IconButton(string label, DesktopGlyph glyph, Action click)
    {
        var button = new ToolbarButton(glyph) { AccessibleName = label, BackColor = ControlSurface, ForeColor = Ink };
        button.Click += (sender, args) => click();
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
            (realtimeStatus.Length == 0 ? (string.IsNullOrWhiteSpace(realtimeKey) ? "Positions estimées · temps réel à configurer" : "Positions estimées · connexion GTFS-RT") : realtimeStatus);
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
        var query = search.Text.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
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
                AddTrain(updated, trip, (animation.Elapsed.TotalSeconds * 1.3 + i * 37) % trip.Calls.Last().Arrival, query, now.Date, now.Date, DemoDelays[i % DemoDelays.Length]);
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

    void AddTrain(List<Train> output, Trip trip, double seconds, string[] query, DateTime serviceDay, DateTime currentDay, int? demoDelay = null)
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
        if (query.Length > 0 && query.Any(term => !Matches(trip.Line, term) &&
            !Matches(trip.Line.Replace(" ", ""), term) && !calls.Any(stop => Matches(stop.Station.Name, term)))) return;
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
        if (!geography.Contains(location.X, location.Y)) return;
        output.Add(new Train { Trip = trip, Next = next, ServiceDate = serviceDay, Delay = schedule.Demo ? demoDelay : delay, Path = path, Progress = progress,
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
        nextPoll = now.AddSeconds(preferences.UpdateSeconds);
        string requestedKey = realtimeKey;
        try
        {
            var feed = await Realtime.Fetch(requestedKey);
            if (IsDisposed || requestedKey != realtimeKey) return;
            realtime = feed;
            realtimeStatus = HasFreshRealtime ? "GTFS-RT · " +
                TimeZoneInfo.ConvertTimeFromUtc(feed.Timestamp, SwissTime).ToString("HH:mm:ss") + " · positions estimées" :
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
        using (var dialog = new Form { Text = "Paramètres", ClientSize = new Size(696, 455), StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, Font = Font, ShowInTaskbar = false })
        using (var headingFont = new Font("Segoe UI Semibold", 19))
        using (var sectionFont = new Font("Segoe UI Semibold", 12))
        {
            dialog.BackColor = Surface;
            dialog.Shown += (sender, args) => DesktopArt.ApplyFrame(dialog, dark);
            dialog.ForeColor = Ink;
            var heading = new Label { Text = "Paramètres", Font = headingFont, ForeColor = Ink };
            heading.SetBounds(21, 13, 500, 37);
            dialog.Controls.Add(heading);
            var mapGroup = new Panel { BackColor = ControlSurface };
            mapGroup.SetBounds(23, 65, 315, 315);
            var dataGroup = new Panel { BackColor = ControlSurface };
            dataGroup.SetBounds(354, 65, 319, 315);
            dialog.Controls.AddRange(new Control[] { mapGroup, dataGroup });

            Action<Panel, string, int, Font> label = (panel, caption, y, font) => {
                var item = new Label { Text = caption, ForeColor = Ink, Font = font };
                item.SetBounds(14, y, 286, 27);
                panel.Controls.Add(item);
            };
            Func<Panel, string, bool, int, CheckBox> toggle = (panel, caption, value, y) => {
                var box = new CheckBox { Text = caption, Checked = value, ForeColor = Ink, FlatStyle = FlatStyle.Standard };
                box.SetBounds(14, y, 286, 25);
                panel.Controls.Add(box);
                return box;
            };
            Func<Panel, string, string[], int, int, ComboBox> choices = (panel, caption, options, selected, y) => {
                label(panel, caption, y, Font);
                var picker = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, DrawMode = DrawMode.OwnerDrawFixed,
                    FlatStyle = FlatStyle.Flat, ForeColor = Ink, BackColor = Surface, AccessibleName = caption };
                picker.DrawItem += (sender, args) => {
                    var fillColor = (args.State & DrawItemState.Selected) != 0 && picker.DroppedDown ? ControlSurface : Surface;
                    using (var fill = new SolidBrush(fillColor)) args.Graphics.FillRectangle(fill, args.Bounds);
                    if (args.Index >= 0)
                    {
                        var textBox = new Rectangle(args.Bounds.X + 5, args.Bounds.Y, args.Bounds.Width - 6, args.Bounds.Height);
                        TextRenderer.DrawText(args.Graphics, picker.Items[args.Index].ToString(), Font, textBox, Ink,
                            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
                    }
        if ((args.State & DrawItemState.Focus) != 0) args.DrawFocusRectangle();
                };
                picker.Items.AddRange(options);
                picker.SelectedIndex = selected;
                picker.SetBounds(14, y + 26, 286, 27);
                panel.Controls.Add(picker);
                return picker;
            };
            Func<Panel, string, string, int, TextBox> password = (panel, caption, value, y) => {
                label(panel, caption, y, Font);
                var box = new TextBox { Text = value ?? "", UseSystemPasswordChar = true, BackColor = Surface,
                    ForeColor = Ink, AccessibleName = caption };
                box.SetBounds(14, y + 26, 286, 27);
                panel.Controls.Add(box);
                return box;
            };

            label(mapGroup, "Carte et affichage", 11, sectionFont);
            var themeChoice = choices(mapGroup, "Apparence", new[] { "Clair", "Sombre" }, preferences.Dark ? 1 : 0, 43);
            var sizeChoice = choices(mapGroup, "Taille des flèches", new[] { "Petite", "Moyenne", "Grande" }, preferences.MarkerSize, 100);
            var stationChoice = toggle(mapGroup, "Afficher les gares", preferences.Stations, 161);
            var placeChoice = toggle(mapGroup, "Afficher les villes et villages", preferences.Places, 189);
            var trackChoice = toggle(mapGroup, "Afficher le réseau ferroviaire", preferences.Tracks, 217);
            var animationsChoice = toggle(mapGroup, "Réduire les animations", preferences.ReduceMotion, 245);
            var clickChoice = toggle(mapGroup, "Ouvrir la fiche au premier clic", preferences.ClickDetails, 273);

            label(dataGroup, "Mises à jour officielles", 11, sectionFont);
            var refreshChoice = choices(dataGroup, "Actualisation des prévisions",
                FeedIntervals.Select(seconds => seconds + " secondes").ToArray(), Array.IndexOf(FeedIntervals, preferences.UpdateSeconds), 43);
            var key = password(dataGroup, "Clé GTFS-RT", realtimeKey, 101);
            var alertEntry = password(dataGroup, "Clé Service Alerts si différente", alertKey, 156);
            var formationEntry = password(dataGroup, "Clé Composition (facultatif)", formationKey, 211);
            var help = Button("Obtenir les clés", () => OpenLink("https://api-manager.opentransportdata.swiss/"));
            help.BackColor = Surface;
            help.ForeColor = Ink;
            help.Location = new Point(14, 273);
            dataGroup.Controls.Add(help);
            commandTips.SetToolTip(formationEntry, "Les clés restent en mémoire pour cette session.");

            var save = new CheckBox { Text = "Mémoriser mes préférences dans le dossier portable", Checked = preferences.Keep, AutoSize = true, ForeColor = Ink };
            save.Location = new Point(23, 400);
            var apply = Button("Appliquer", () => { dialog.DialogResult = DialogResult.OK; });
            apply.Location = new Point(576, 395);
            apply.BackColor = ControlSurface;
            apply.ForeColor = Ink;
            dialog.Controls.AddRange(new Control[] { save, apply });
            dialog.AcceptButton = apply;
            if (!string.IsNullOrEmpty(settingsPreview))
            {
                var photo = new Timer { Interval = 425 };
                dialog.Shown += (sender, args) => photo.Start();
                photo.Tick += (sender, args) => {
                    photo.Stop();
                    using (var bitmap = new Bitmap(dialog.Width, dialog.Height))
                    {
                        dialog.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                        bitmap.Save(settingsPreview, System.Drawing.Imaging.ImageFormat.Png);
                    }
                    photo.Dispose();
                    dialog.Close();
                };
            }
            if (dialog.ShowDialog(this) != DialogResult.OK) return;

            preferences.Dark = themeChoice.SelectedIndex == 1;
            preferences.MarkerSize = sizeChoice.SelectedIndex;
            preferences.Stations = stationChoice.Checked;
            preferences.Places = placeChoice.Checked;
            preferences.Tracks = trackChoice.Checked;
            preferences.ReduceMotion = animationsChoice.Checked;
            preferences.ClickDetails = clickChoice.Checked;
            preferences.UpdateSeconds = FeedIntervals[refreshChoice.SelectedIndex];
            preferences.Keep = save.Checked;
            ApplyPreferences();
            SavePreferences(false);

            formationKey = formationEntry.Text.Trim();
            string newKey = key.Text.Trim();
            string newAlertKey = alertEntry.Text.Trim();
            if (realtimeKey != newKey || alertKey != newAlertKey)
            {
                realtimeKey = newKey;
                alertKey = newAlertKey;
                realtime = null;
                alerts = null;
                realtimeStatus = "";
                nextPoll = nextAlertPoll = DateTime.MinValue;
                SetSource();
                PollRealtime(DateTime.UtcNow);
                PollAlerts(DateTime.UtcNow);
            }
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
        if (!delay.HasValue) return "Horaire prévu · aucune mise à jour";
        if (Math.Abs((long)delay.Value) < 60) return "À l’heure selon la prévision";
        return (delay.Value > 0 ? "+" : "−") + Math.Abs(delay.Value / 60) + " min";
    }

    void OpenDetails()
    {
        var original = trains.FirstOrDefault(item => item.Key == selectedId);
        if (original == null) return;
        using (var dialog = new TrainDetails(original, schedule.Demo, Surface, ControlSurface, Ink, Muted))
        {
            if (!schedule.Demo && FormationService.Supports(original.Trip))
            {
                Func<Task<FormationResult>> fetch = null;
                if (!string.IsNullOrWhiteSpace(formationKey))
                    fetch = () => FormationService.Fetch(trains.FirstOrDefault(train => train.Key == original.Key) ?? original, formationKey);
                dialog.EnableFormation(fetch);
            }
            dialog.Observe(() => {
                var current = trains.FirstOrDefault(item => item.Key == original.Key);
                var swissDay = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, SwissTime).Date;
                var prediction = HasFreshRealtime ? realtime.Find(original.Trip, original.ServiceDate, swissDay) : null;
                var notices = alerts == null || schedule.Demo ? new string[0] :
                    alerts.For(original.Trip, original.ServiceDate, DateTime.UtcNow).Take(3).ToArray();
                int? delay = current == null ? null : current.Delay;
                string statusText = schedule.Demo ? "Démonstration · " + DelayText(delay) : DelayText(delay);
                if (prediction != null && prediction.Cancelled) statusText = "Train supprimé selon le flux officiel";
                else if (current == null) statusText = "Trajet terminé ou indisponible";
                if (notices.Length == 0 && delay.GetValueOrDefault() >= 60)
                    notices = new[] { "La cause du retard n’a pas été communiquée pour ce train." };
                dialog.UpdateDetails(current, prediction, SwissTime, statusText, DelayColor(delay), notices);
            });
            if (!string.IsNullOrEmpty(detailsPreview))
            {
                var preview = new Timer { Interval = 450 };
                dialog.Shown += (sender, args) => preview.Start();
                preview.Tick += (sender, args) => {
                    preview.Stop();
                    using (var bitmap = new Bitmap(dialog.Width, dialog.Height))
                    {
                        dialog.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                        bitmap.Save(detailsPreview, System.Drawing.Imaging.ImageFormat.Png);
                    }
                    preview.Dispose();
                    dialog.Close();
                };
            }
            dialog.ShowDialog(this);
        }
    }

    void ToggleTrainList(bool open)
    {
        sidebar.Visible = open;
        if (open) search.Focus();
        else
        {
            search.Clear();
            map.Focus();
        }
    }

    void ShowSelection()
    {
        if (details == null || followCamera == null) return;
        var selected = trains.FirstOrDefault(train => train.Key == selectedId);
        followCard.Visible = selected != null;
        if (selected == null)
        {
            cameraFollowing = false;
            return;
        }

        var stops = selected.Trip.Calls;
        int index = stops.IndexOf(selected.Next);
        followTitle.Text = selected.Trip.Line + "  →  " + stops.Last().Station.Name;
        followSource.Text = schedule.Demo ? "Démonstration · position simulée" :
            selected.Delay.HasValue ? "Position estimée · prévision officielle" : "Position estimée · horaire";
        detail.Text = selected.Next.Station.Name + (selected.Remaining == 0 ? "  ·  À quai" :
            schedule.Demo ? "" : "  ·  " + selected.Remaining + " min");
        followProgress.Text = "Arrêt " + (index + 1) + " sur " + stops.Count + "   ·   " +
            (schedule.Demo ? "Horaire simulé" : DelayText(selected.Delay));
        timelineTrain = selected;
        timelineStop = index;
        followTimeline.Invalidate();
        var now = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, SwissTime);
        var prediction = !schedule.Demo && HasFreshRealtime ? realtime.Find(selected.Trip, selected.ServiceDate, now.Date) : null;
        if (!schedule.Demo)
        {
            var delay = prediction == null ? selected.Delay : prediction.DelayThrough(stops, index, selected.ServiceDate, SwissTime);
            var arrivalTime = selected.ServiceDate.AddSeconds(selected.Next.Arrival + delay.GetValueOrDefault()).ToString("HH:mm");
            detail.Text = arrivalTime + "  ·  " + detail.Text;
        }
        for (int i = 0; i < upcoming.Length; i++)
        {
            int stopIndex = index + i + 1;
            if (stopIndex < 0 || stopIndex >= stops.Count)
            {
                upcoming[i].Text = "";
                continue;
            }
            var stop = stops[stopIndex];
            var delay = prediction == null ? null : prediction.DelayThrough(stops, stopIndex, selected.ServiceDate, SwissTime);
            string time = selected.ServiceDate.AddSeconds(stop.Arrival + delay.GetValueOrDefault()).ToString("HH:mm");
            upcoming[i].Text = schedule.Demo ? stop.Station.Name : time + "     " + stop.Station.Name;
        }
        followCamera.Text = cameraFollowing ? "Arrêter le suivi" : "Suivre le train";
        if (cameraFollowing) map.TrackPosition(selected.X, selected.Y);
    }

    void DrawFollowTimeline(object sender, PaintEventArgs args)
    {
        var train = timelineTrain;
        if (train == null || timelineStop < 0) return;
        var stops = train.Trip.Calls;
        int first = Math.Max(0, Math.Min(timelineStop - 1, stops.Count - 4));
        int last = Math.Min(stops.Count - 1, first + 3);
        if (last <= first) return;
        var g = args.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        const int y = 13;
        int step = (followTimeline.Width - 82) / (last - first);
        const int left = 41;
        int right = left + step * (last - first);
        var colour = dark ? Color.FromArgb(103, 219, 207) : Color.FromArgb(12, 126, 120);
        double progress = train.Remaining == 0 || timelineStop == 0 ? timelineStop :
            timelineStop - 1 + Math.Max(0, Math.Min(1, train.Progress));
        float position = left + (float)(Math.Max(first, Math.Min(last, progress)) - first) * step;
        using (var track = new Pen(Color.FromArgb(100, Muted), 3))
        using (var completed = new Pen(colour, 3))
        using (var fill = new SolidBrush(colour))
        using (var pending = new SolidBrush(Surface))
        {
            g.DrawLine(track, left, y, right, y);
            g.DrawLine(completed, left, y, position, y);
            for (int i = first; i <= last; i++)
            {
                int x = left + (i - first) * step;
                g.FillEllipse(i < timelineStop ? fill : pending, x - 4, y - 4, 8, 8);
                g.DrawEllipse(i == timelineStop ? completed : track, x - 4, y - 4, 8, 8);
                var caption = new Rectangle(x - 40, 22, 80, 23);
                TextRenderer.DrawText(g, stops[i].Station.Name, Font, caption, i == timelineStop ? Ink : Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine);
            }
            using (var trainDot = DesktopArt.Rounded(new RectangleF(position - 7, y - 6, 14, 12), 3)) g.FillPath(fill, trainDot);
        }
    }

    void DrawTrainRow(object sender, DrawItemEventArgs args)
    {
        if (args.Index < 0 || args.Index >= trains.Count) return;
        var train = trains[args.Index];
        var rect = args.Bounds;
        bool selected = (args.State & DrawItemState.Selected) != 0;
        using (var fill = new SolidBrush(selected ? (dark ? Color.FromArgb(73, 37, 54) : Color.FromArgb(248, 227, 233)) : Surface))
            args.Graphics.FillRectangle(fill, rect);
        TextRenderer.DrawText(args.Graphics, train.Trip.Line, Font, new Rectangle(rect.X + 9, rect.Y + 4, rect.Width - 31, 22), dark ? Color.FromArgb(255, 134, 159) : Accent, TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(args.Graphics, train.Trip.Calls[0].Station.Name + " → " + train.Trip.Calls.Last().Station.Name, Font,
            new Rectangle(rect.X + 9, rect.Y + 27, rect.Width - 17, 22), Ink, TextFormatFlags.EndEllipsis);
        using (var badge = new SolidBrush(DelayColor(train.Delay)))
            args.Graphics.FillEllipse(badge, rect.Right - 18, rect.Y + 10, 7, 7);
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
        double fraction = preferences.ReduceMotion ? 1 : Math.Min(1, motion.Elapsed.TotalMilliseconds / PositionRefreshMilliseconds);
        if (train.Path != null)
        {
            PointF point, tangent;
            if (train.Path == previousTrain.Path &&
                train.Path.Sample(previousTrain.Progress + (train.Progress - previousTrain.Progress) * fraction, out point, out tangent))
            {
                angle = Math.Atan2(-tangent.Y * 1.46, tangent.X);
                return geography.Contains(point.X, point.Y) ? map.Project(point.X, point.Y) : map.Project(train.X, train.Y);
            }
            return map.Project(train.X, train.Y);
        }
        double x = previousTrain.X + (train.X - previousTrain.X) * fraction;
        double y = previousTrain.Y + (train.Y - previousTrain.Y) * fraction;
        return geography.Contains(x, y) ? map.Project(x, y) : map.Project(train.X, train.Y);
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
        if (preferences.Tracks)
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
            if (preferences.Places) foreach (var city in Cities) DrawPlace(g, city, labels, names, ring, 4);
            if (preferences.Stations && map.ZoomLevel >= 2.4)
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
            int minPopulation = map.ZoomLevel < 1.8 ? 35000 : map.ZoomLevel < 3 ? 5000 : map.ZoomLevel < 6 ? 900 :
                map.ZoomLevel < 12 ? 100 : map.ZoomLevel < 24 ? 20 : map.ZoomLevel < 42 ? 5 : 1;
            var top = map.Unproject(0, 0);
            var bottom = map.Unproject(map.Width, map.Height);
            if (preferences.Places)
            foreach (var city in geography.VisiblePlaces(top.X, bottom.Y, bottom.X, top.Y, minPopulation)
                .OrderByDescending(place => place.Population))
                DrawPlace(g, city, labels, names, ring, city.Population >= 100 ? 2 : 1);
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
        if (drawDot)
        {
            g.FillEllipse(Brushes.White, p.X - radius, p.Y - radius, radius * 2, radius * 2);
            g.DrawEllipse(ring, p.X - radius, p.Y - radius, radius * 2, radius * 2);
        }
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using (var textBrush = new SolidBrush(Ink)) g.DrawString(city.Name, Font, textBrush, bounds.Location);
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
        var followed = trains.FirstOrDefault(train => train.Key == selectedId);
        if (followed != null && followed.Path != null)
        {
            var segment = new List<PointF>();
            for (int step = 0; step <= 40; step++)
            {
                PointF position, tangent;
                if (followed.Path.Sample(followed.Progress + (1 - followed.Progress) * step / 40.0, out position, out tangent))
                {
                    if (!geography.Contains(position.X, position.Y)) break;
                    segment.Add(map.Project(position.X, position.Y));
                }
            }
            if (segment.Count > 1)
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var route = new Pen(dark ? Color.FromArgb(93, 221, 211) : Color.FromArgb(12, 126, 120), 3.4f)
                    { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawLines(route, segment.ToArray());
            }
        }
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var marker = new SolidBrush(DelayColor(null)))
        using (var outline = new Pen(dark ? Color.FromArgb(243, 227, 232) : Color.White, 1.25f) { LineJoin = LineJoin.Round })
        foreach (var train in trains.OrderBy(train => train.Key == selectedId))
        {
            double angle;
            var p = TrainPoint(train, out angle);
            if (p.X < -18 || p.X > map.Width + 18 || p.Y < -18 || p.Y > map.Height + 18) continue;
            bool active = train.Key == selectedId;
            if (active && cameraFollowing && map.ZoomLevel >= 5)
            {
                DrawTrackedTrain(g, train, p, angle);
                continue;
            }
            float radius = (active ? 11 : map.ZoomLevel < 1.4 ? 5.5f : 7) + (preferences.MarkerSize - 1) * 1.6f;
            if (active)
            using (var halo = new SolidBrush(Color.FromArgb(65, Accent)))
            {
                float spread = preferences.ReduceMotion ? 16 : 16 + (float)(3 * Math.Sin(animation.Elapsed.TotalSeconds * 5));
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
                outline.Width = train.Delay.HasValue ? 2.4f : 1.45f;
            }
            g.DrawPolygon(outline, arrow);
            outline.Width = 1.25f;
            outline.Color = dark ? Color.FromArgb(243, 227, 232) : Color.White;

        }
        DrawDelayLegend(g);
        TextRenderer.DrawText(g, "Réseau OFT · swisstopo · Estimations", Font,
            new Point(16, map.Height - 31), Muted);
    }

    void DrawTrackedTrain(Graphics graphics, Train train, PointF point, double angle)
    {
        var state = graphics.Save();
        graphics.TranslateTransform(point.X, point.Y);
        graphics.RotateTransform((float)(angle * 180 / Math.PI));
        using (var body = DesktopArt.Rounded(new RectangleF(-21, -10, 42, 20), 6))
        using (var paint = new SolidBrush(DelayColor(train.Delay)))
        using (var edge = new Pen(Color.White, 2))
        {
            graphics.FillPath(paint, body);
            graphics.DrawPath(edge, body);
            graphics.DrawLine(edge, 11, -5, 11, 5);
        }
        graphics.Restore(state);
        var caption = new Rectangle((int)point.X - 44, (int)point.Y + 24, 88, 24);
        using (var shape = DesktopArt.Rounded(caption, 8))
        using (var fill = new SolidBrush(Surface)) graphics.FillPath(fill, shape);
        TextRenderer.DrawText(graphics, train.Trip.Line, Font, caption, Ink,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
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
        if (args.Length == 2 && args[0] == "--check-formation")
        {
            try
            {
                var station = new Station { Didok = 8503000 };
                var train = new Train { ServiceDate = new DateTime(2026, 12, 3), Next = new Call { Station = station },
                    Trip = new Trip { Number = 725, Id = "example", OriginalId = "ch:1:sjyid:100015:725-001", AgencyId = "11" } };
                var json = File.ReadAllText(args[1]);
                var data = FormationService.Parse(json, train);
                if (data.Vehicles.Count != 1 || data.Vehicles[0].Sector != "B" || !data.StopMatched) Environment.ExitCode = 2;
                train.Trip.OriginalId = "unrelated";
                if (FormationService.Parse(json, train).Vehicles.Count != 0) Environment.ExitCode = 2;
            }
            catch { Environment.ExitCode = 2; }
            return;
        }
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
                    if (window.trains.Any(train => !window.geography.Contains(train.X, train.Y))) Environment.ExitCode = 2;
                    int platformStops = window.schedule.Trips.SelectMany(trip => trip.Calls)
                        .Select(call => call.Station).Distinct().Count(station => !string.IsNullOrWhiteSpace(station.Platform));
                    File.WriteAllText(args[1], matched + "/" + window.trains.Count + " active trains on official tracks" +
                        Environment.NewLine + platformStops + " timetable stop records with a planned platform");
                    if (platformStops == 0) Environment.ExitCode = 2;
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
        if (args.Length == 2 && (args[0] == "--check-ui" || args[0] == "--check-ui-dark" || args[0] == "--check-follow" || args[0] == "--check-details" || args[0] == "--check-settings" || args[0] == "--check-details-dark" || args[0] == "--check-settings-dark"))
        {
            var check = new Timer { Interval = 3900 };
            window.Shown += (sender, eventArgs) => check.Start();
            check.Tick += (sender, eventArgs) => {
                check.Stop();
                try
                {
                    if (window.splash.Visible || window.trains.Count < 2 || window.sidebar.Visible) throw new InvalidOperationException("Map did not initialise.");
                    if (window.trains.Select(train => window.DelayColor(train.Delay).ToArgb()).Distinct().Count() != 5)
                        throw new InvalidOperationException();
                    if (!window.geography.Contains(7.45, 46.95) || window.geography.Contains(6.02, 46.27) ||
                        window.geography.Contains(8.69, 47.696) || window.geography.Places.Count < 50000)
                        throw new InvalidOperationException();
                    if (!window.trains.Any(train => window.previousPositions.ContainsKey(train.Key) &&
                        window.previousPositions[train.Key].X != train.X)) throw new InvalidOperationException();
                    window.ToggleTrainList(true);
                    window.search.Text = "Genève";
                    if (window.trains.Count == 0 || window.trains.Count >= 14) throw new InvalidOperationException();
                    window.ToggleTrainList(false);
                    window.list.SelectedIndex = 0;
                    if (string.IsNullOrEmpty(window.selectedId)) throw new InvalidOperationException();
                    window.followCamera.PerformClick();
                    if (!window.cameraFollowing || !window.followCard.Visible || window.timelineTrain == null || window.map.TargetZoom < 22) throw new InvalidOperationException("Train tracking failed.");
                    if (args[0] == "--check-follow")
                    {
                        window.preferences.Dark = true;
                        window.ApplyPreferences();
                        var shot = new Timer { Interval = 1400 };
                        shot.Tick += (shotSender, shotArgs) => {
                            shot.Stop();
                            using (var bitmap = new Bitmap(window.Width, window.Height))
                            {
                                window.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                                bitmap.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                            }
                            if (window.map.ZoomLevel < 20) Environment.ExitCode = 2;
                            shot.Dispose();
                            check.Dispose();
                            window.Close();
                        };
                        shot.Start();
                        return;
                    }
                    window.followCamera.PerformClick();
                    window.map.ResetView();
                    if (args[0].EndsWith("-dark", StringComparison.Ordinal)) { window.preferences.Dark = true; window.ApplyPreferences(); }
                    if (window.geography.Boundaries.SelectMany(ring => ring).Any(station => {
                        var point = window.map.Project(station.X, station.Y);
                        return point.X < 0 || point.Y < 0 || point.X > window.map.Width || point.Y > window.map.Height;
                    })) throw new InvalidOperationException();
                    if (args[0].StartsWith("--check-settings", StringComparison.Ordinal))
                    {
                        window.settingsPreview = args[1];
                        window.ConfigureRealtime();
                        if (!File.Exists(args[1])) throw new InvalidOperationException();
                    }
                    else if (args[0].StartsWith("--check-details", StringComparison.Ordinal))
                    {
                        window.detailsPreview = args[1];
                        window.OpenDetails();
                        if (!File.Exists(args[1])) throw new InvalidOperationException();
                    }
                    else
                    using (var bitmap = new Bitmap(window.Width, window.Height))
                    {
                        window.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                        bitmap.Save(args[1], System.Drawing.Imaging.ImageFormat.Png);
                    }
                }
                catch (Exception error) { File.WriteAllText(args[1] + ".error.txt", error.ToString()); Environment.ExitCode = 2; }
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
    public Action ManualPan;
    float zoom = 1, target = 1;
    public int Revision { get; private set; }
    public bool SmoothZoom = true;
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
            if (ManualPan != null) ManualPan();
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
    PointF CenterPoint { get { return new PointF(Width / 2f, (Height + 34) / 2f); } }
    protected override bool IsInputKey(Keys keyData)
    {
        var key = keyData & Keys.KeyCode;
        return key == Keys.Left || key == Keys.Right || key == Keys.Up || key == Keys.Down || base.IsInputKey(keyData);
    }
    void Zoom(bool plus, PointF pivot)
    {
        zoomPivot = pivot;
        target = Math.Max(.7f, Math.Min(160f, target * (plus ? 1.22f : .82f)));
        Invalidate();
    }
    public float ZoomLevel { get { return zoom; } }
    public void ResetView() { offset = PointF.Empty; zoomPivot = CenterPoint; target = 1; Revision++; Invalidate(); }
    double ProjectionScale { get { return Math.Max(1, Math.Min(Width / 5.25, (Height - 146) / 3.30)) * zoom; } }
    public PointF Unproject(int x, int y)
    {
        double scale = ProjectionScale;
        return new PointF((float)(8.225 + (x - Width / 2.0 - offset.X) / scale),
            (float)(46.815 - (y - (Height + 34) / 2.0 - offset.Y) / (scale * 1.46)));
    }
    public float TargetZoom { get { return target; } }

    public void BeginTracking(double longitude, double latitude)
    {
        TrackPosition(longitude, latitude);
        zoomPivot = CenterPoint;
        target = Math.Max(22, target);
        Invalidate();
    }

    public void TrackPosition(double longitude, double latitude)
    {
        var point = Project(longitude, latitude);
        var center = CenterPoint;
        offset.X += center.X - point.X;
        offset.Y += center.Y - point.Y;
        Revision++;
        Invalidate();
    }

    public void ZoomAtCenter(bool plus) { Zoom(plus, CenterPoint); }
    public PointF Project(double longitude, double latitude)
    {
        double scale = ProjectionScale;
        return new PointF((float)(Width / 2.0 + (longitude - 8.225) * scale + offset.X),
            (float)((Height + 34) / 2.0 - (latitude - 46.815) * scale * 1.46 + offset.Y));
    }
    protected override void OnPaint(PaintEventArgs args)
    {
        if (zoom != target)
        {
            float nextZoom = !SmoothZoom || Math.Abs(target - zoom) < .008f ? target : zoom + (target - zoom) * .25f;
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
