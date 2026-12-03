using System;
using System.Drawing;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

sealed class TrainDetails : Form
{
    readonly Color surface, soft, ink, muted;
    readonly Font textFont = new Font("Segoe UI", 10);
    readonly Font titleFont = new Font("Segoe UI Semibold", 22);
    readonly Font strongFont = new Font("Segoe UI Semibold", 11);
    readonly Font captionFont = new Font("Segoe UI", 9);
    readonly Trip trip;
    readonly bool demo;
    readonly DateTime date;
    readonly Label service = new Label();
    readonly Label heading = new Label();
    readonly Label columnLabels = new Label();
    readonly Label formationNotice = new Label();
    readonly ListBox formation = new ListBox();
    readonly Panel content = new Panel();
    ToolbarButton formationButton;
    bool viewingFormation;
    readonly Label route = new Label();
    readonly Label status = new Label();
    readonly Label nextStop = new Label();
    readonly Label nextTitle = new Label();
    readonly Label arrival = new Label();
    readonly Label eta = new Label();
    readonly Label platform = new Label();
    readonly ListBox timeline = new ListBox();
    readonly TextBox incident = new TextBox();
    readonly TableLayoutPanel layout = new TableLayoutPanel();
    readonly Timer update = new Timer { Interval = 900 };
    int nextIndex;
    int?[] forecast;
    Color statusColor;
    FormationResult loadedFormation;

    public TrainDetails(Train train, bool demo, Color surface, Color soft, Color ink, Color muted)
    {
        trip = train.Trip;
        date = train.ServiceDate;
        this.demo = demo;
        this.surface = surface;
        this.soft = soft;
        this.ink = ink;
        this.muted = muted;
        forecast = new int?[trip.Calls.Count];
        Text = "Fiche du train";
        Font = textFont;
        ShowIcon = false;
        Shown += (sender, args) => DesktopArt.ApplyFrame(this, surface.GetBrightness() < .4f);
        AutoScaleMode = AutoScaleMode.Dpi;
        StartPosition = FormStartPosition.CenterParent;
        MinimizeBox = false;
        MaximizeBox = false;
        ShowInTaskbar = false;
        ClientSize = new Size(670, 552);
        MinimumSize = new Size(530, 435);
        BackColor = surface;
        ForeColor = ink;

        layout.Dock = DockStyle.Fill;
        layout.BackColor = surface;
        layout.Padding = new Padding(25, 17, 25, 18);
        layout.ColumnCount = 1;
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowCount = 6;
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 106));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 97));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 33));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 0));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 27));
        Controls.Add(layout);

        var header = new Panel { Size = new Size(620, 106), Dock = DockStyle.Fill, BackColor = surface, Margin = Padding.Empty };
        service.Text = trip.Line.Length == 0 ? "Train" : trip.Line;
        service.Font = strongFont;
        service.ForeColor = muted;
        service.AutoEllipsis = true;
        service.Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Right;
        service.SetBounds(0, 0, 540, 27);
        route.Text = trip.Calls[0].Station.Name + " → " + trip.Calls.Last().Station.Name;
        route.Font = titleFont;
        route.ForeColor = ink;
        route.AutoEllipsis = true;
        route.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        route.SetBounds(0, 33, 620, 42);
        status.Font = captionFont;
        status.AutoEllipsis = true;
        status.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        status.SetBounds(0, 78, 620, 24);
        status.Paint += (sender, args) => {
            using (var fill = new SolidBrush(statusColor)) args.Graphics.FillEllipse(fill, 1, 6, 8, 8);
        };
        status.Padding = new Padding(15, 0, 0, 0);
        var close = new ToolbarButton(DesktopGlyph.Close) { BackColor = soft, ForeColor = ink, AccessibleName = "Fermer la fiche" };
        close.SetBounds(582, 0, 36, 31);
        close.Anchor = AnchorStyles.Right | AnchorStyles.Top;
        close.DialogResult = DialogResult.Cancel;
        close.Click += (sender, args) => Close();
        CancelButton = close;
        header.Controls.AddRange(new Control[] { service, route, status, close });
        close.BringToFront();
        formationButton = new ToolbarButton(DesktopGlyph.Chevron, "Composition") {
            BackColor = soft, ForeColor = ink, AccessibleName = "Afficher la composition du train", Visible = false
        };
        formationButton.SetBounds(445, 0, 125, 31);
        formationButton.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        header.Controls.Add(formationButton);
        formationButton.BringToFront();
        layout.Controls.Add(header, 0, 0);

        var card = new Panel { Size = new Size(620, 84), Dock = DockStyle.Fill, BackColor = soft, Margin = new Padding(0, 0, 0, 9) };
        nextTitle.ForeColor = muted;
        nextTitle.Font = captionFont;
        nextTitle.SetBounds(14, 9, 215, 23);
        nextStop.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        nextStop.SetBounds(14, 31, 455, 27);
        nextStop.Font = strongFont;
        nextStop.ForeColor = ink;
        nextStop.AutoEllipsis = true;
        arrival.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        arrival.SetBounds(480, 18, 125, 30);
        arrival.TextAlign = ContentAlignment.MiddleRight;
        arrival.Font = strongFont;
        arrival.ForeColor = ink;
        eta.Anchor = AnchorStyles.Top | AnchorStyles.Right;
        eta.SetBounds(461, 48, 144, 22);
        eta.TextAlign = ContentAlignment.MiddleRight;
        eta.Font = captionFont;
        eta.ForeColor = muted;
        platform.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
        platform.SetBounds(14, 58, 420, 22);
        platform.Font = captionFont;
        platform.ForeColor = muted;
        card.Controls.AddRange(new Control[] { nextTitle, nextStop, arrival, eta, platform });
        layout.Controls.Add(card, 0, 1);

        heading.Text = "Parcours";
        heading.Font = strongFont;
        heading.ForeColor = ink;
        heading.Dock = DockStyle.Fill;
        heading.TextAlign = ContentAlignment.MiddleLeft;
        heading.Margin = Padding.Empty;
        var columns = new Panel { Dock = DockStyle.Fill, Margin = Padding.Empty };
        if (!demo)
        {
            columnLabels.Text = "Horaire   Prévision";
            columnLabels.Dock = DockStyle.Right;
            columnLabels.Width = 132;
            columnLabels.Font = captionFont;
            columnLabels.ForeColor = muted;
            columnLabels.TextAlign = ContentAlignment.MiddleRight;
            columnLabels.Padding = new Padding(0, 0, 12, 0);
            columns.Controls.Add(columnLabels);
        }
        columns.Controls.Add(heading);
        heading.BringToFront();
        layout.Controls.Add(columns, 0, 2);
        timeline.Dock = DockStyle.Fill;
        timeline.BackColor = surface;
        timeline.ForeColor = ink;
        timeline.BorderStyle = BorderStyle.None;
        timeline.IntegralHeight = false;
        timeline.ItemHeight = 45;
        timeline.Margin = Padding.Empty;
        timeline.DrawMode = DrawMode.OwnerDrawFixed;
        timeline.DrawItem += DrawStop;
        timeline.AccessibleName = "Arrêts du train dans l’ordre du parcours";
        foreach (var call in trip.Calls) timeline.Items.Add(call.Station.Name);
        content.Dock = DockStyle.Fill;
        content.Margin = Padding.Empty;
        formation.Dock = DockStyle.Fill;
        formation.BackColor = surface;
        formation.ForeColor = ink;
        formation.BorderStyle = BorderStyle.None;
        formation.IntegralHeight = false;
        formation.ItemHeight = 52;
        formation.DrawMode = DrawMode.OwnerDrawFixed;
        formation.DrawItem += DrawVehicle;
        formation.AccessibleName = "Voitures et équipements du train";
        formation.Visible = false;
        formationNotice.Dock = DockStyle.Fill;
        formationNotice.ForeColor = muted;
        formationNotice.Font = captionFont;
        formationNotice.Padding = new Padding(10);
        formationNotice.Visible = false;
        content.Controls.AddRange(new Control[] { timeline, formation, formationNotice });
        layout.Controls.Add(content, 0, 3);

        incident.Dock = DockStyle.Fill;
        incident.BackColor = soft;
        incident.ForeColor = ink;
        incident.Font = captionFont;
        incident.Multiline = true;
        incident.ReadOnly = true;
        incident.BorderStyle = BorderStyle.None;
        incident.ScrollBars = ScrollBars.Vertical;
        incident.AccessibleName = "Perturbations et motif annoncé";
        incident.Margin = new Padding(0, 9, 0, 0);
        layout.Controls.Add(incident, 0, 4);

        var timing = new Label { Text = demo ? "Parcours de démonstration" : "Heures en Suisse · horaires et voies prévus par GTFS",
            Dock = DockStyle.Fill, ForeColor = muted, Font = captionFont, TextAlign = ContentAlignment.BottomLeft, Margin = Padding.Empty };
        layout.Controls.Add(timing, 0, 5);
        FormClosed += (sender, args) => update.Stop();
    }

    public void EnableFormation(Func<Task<FormationResult>> fetch)
    {
        formationButton.Visible = true;
        formationButton.Click += async (sender, args) => {
            viewingFormation = !viewingFormation;
            timeline.Visible = !viewingFormation;
            formationButton.Text = viewingFormation ? "Parcours" : "Composition";
            formationButton.AccessibleName = viewingFormation ? "Revenir au parcours" : "Afficher la composition du train";
            heading.Text = viewingFormation ? "Composition du train" : "Parcours";
            columnLabels.Text = viewingFormation ? "" : "Horaire   Prévision";
            if (!viewingFormation) { formationNotice.Hide(); formation.Hide(); return; }
            if (loadedFormation == null)
            {
                ShowFormationNotice(fetch == null ?
                    "Activez la clé Composition dans les paramètres pour consulter les voitures de ce train." :
                    "Chargement de la composition…");
                if (fetch == null) return;
                formationButton.Enabled = false;
                try { loadedFormation = await fetch(); }
                catch
                {
                    if (!IsDisposed) ShowFormationNotice("La composition officielle est momentanément indisponible.");
                    return;
                }
                finally { if (!IsDisposed) formationButton.Enabled = true; }
                if (IsDisposed) return;
            }
            if (loadedFormation.Vehicles.Count == 0)
            {
                ShowFormationNotice("Aucune composition officielle n’a été associée à ce trajet.");
                return;
            }
            heading.Text = loadedFormation.StopMatched ? "Composition au prochain arrêt" : "Composition annoncée pour le trajet";
            formation.BeginUpdate();
            formation.Items.Clear();
            foreach (var vehicle in loadedFormation.Vehicles) formation.Items.Add(vehicle.Name + " " + vehicle.Details);
            formation.EndUpdate();
            formationNotice.Hide();
            formation.Show();
            formation.BringToFront();
        };
    }

    void ShowFormationNotice(string text)
    {
        formation.Hide();
        formationNotice.Text = text;
        formationNotice.Show();
        formationNotice.BringToFront();
    }

    void DrawVehicle(object sender, DrawItemEventArgs args)
    {
        if (loadedFormation == null || args.Index < 0 || args.Index >= loadedFormation.Vehicles.Count) return;
        var vehicle = loadedFormation.Vehicles[args.Index];
        var box = args.Bounds;
        using (var fill = new SolidBrush(args.Index % 2 == 0 ? soft : surface)) args.Graphics.FillRectangle(fill, box);
        TextRenderer.DrawText(args.Graphics, vehicle.Name, strongFont,
            new Rectangle(box.Left + 14, box.Top + 2, Math.Max(1, box.Width - 124), 24), ink, TextFormatFlags.EndEllipsis);
        TextRenderer.DrawText(args.Graphics, vehicle.Details, captionFont,
            new Rectangle(box.Left + 14, box.Top + 26, Math.Max(1, box.Width - 124), 22), muted, TextFormatFlags.EndEllipsis);
        if (!string.IsNullOrEmpty(vehicle.Sector))
            TextRenderer.DrawText(args.Graphics, "Secteur " + vehicle.Sector, captionFont,
                new Rectangle(box.Right - 105, box.Top, 90, box.Height), ink, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
        if ((args.State & DrawItemState.Focus) != 0) args.DrawFocusRectangle();
    }

    public void Observe(Action refresh)
    {
        refresh();
        timeline.TopIndex = Math.Max(0, nextIndex - 1);
        update.Tick += (sender, args) => refresh();
        update.Start();
    }

    public void UpdateDetails(Train train, TripUpdate realtime, TimeZoneInfo zone, string statusText,
        Color color, string[] notices)
    {
        statusColor = color;
        status.ForeColor = ink;
        status.Text = statusText;
        status.Invalidate();
        nextStop.Text = train == null ? "Dernier arrêt du parcours" : train.Next.Station.Name;
        bool atPlatform = train != null && train.Remaining == 0;
        nextTitle.Text = atPlatform ? "ARRÊT ACTUEL" : "PROCHAIN ARRÊT";
        arrival.Text = train == null || demo ? "" :
            train.ServiceDate.AddSeconds((atPlatform ? train.Next.Departure : train.Next.Arrival) + train.Delay.GetValueOrDefault()).ToString("HH:mm");
        eta.Text = train == null ? "" : atPlatform ? (demo ? "À quai" : "Départ prévu") :
            demo ? "" : "Dans " + train.Remaining + " min";
        platform.Text = train == null || demo ? "" : string.IsNullOrWhiteSpace(train.Next.Station.Platform) ?
            "Voie non communiquée" : "Voie prévue  " + train.Next.Station.Platform;
        int index = train == null ? -1 : trip.Calls.IndexOf(train.Next);
        var values = new int?[trip.Calls.Count];
        if (!demo && realtime != null)
            for (int i = 0; i < values.Length; i++) values[i] = realtime.DelayThrough(trip.Calls, i, date, zone);
        if (index != nextIndex || !forecast.SequenceEqual(values))
        {
            nextIndex = index;
            forecast = values;
            timeline.Invalidate();
        }
        string explanation = notices.Length == 0 ? "" : string.Join(Environment.NewLine + Environment.NewLine, notices);
        if (incident.Text != explanation)
        {
            incident.Text = explanation;
            layout.RowStyles[4].Height = explanation.Length == 0 ? 0 : Math.Min(100, 40 + explanation.Length / 5);
        }
    }

    void DrawStop(object sender, DrawItemEventArgs args)
    {
        if (args.Index < 0 || args.Index >= trip.Calls.Count) return;
        var bounds = args.Bounds;
        var g = args.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        var call = trip.Calls[args.Index];
        bool next = args.Index == nextIndex;
        bool first = args.Index == 0;
        bool last = args.Index == trip.Calls.Count - 1;
        Color lineColor = Color.FromArgb(115, muted);
        using (var background = new SolidBrush(next ? soft : surface)) g.FillRectangle(background, bounds);
        int x = bounds.Left + 13, y = bounds.Top + bounds.Height / 2;
        using (var line = new Pen(lineColor, 1.4f))
        {
            if (!first) g.DrawLine(line, x, bounds.Top, x, y - 4);
            if (!last) g.DrawLine(line, x, y + 4, x, bounds.Bottom);
        }
        using (var dot = new SolidBrush(next ? statusColor : lineColor))
            g.FillEllipse(dot, x - 4, y - 4, 8, 8);
        bool hasPlatform = !demo && !string.IsNullOrWhiteSpace(call.Station.Platform);
        var nameBounds = new Rectangle(bounds.Left + 29, bounds.Top + (hasPlatform ? 2 : 0),
            Math.Max(1, bounds.Width - 182), hasPlatform ? 22 : bounds.Height);
        TextRenderer.DrawText(g, call.Station.Name, next ? strongFont : Font, nameBounds,
            ink, TextFormatFlags.EndEllipsis | TextFormatFlags.VerticalCenter);
        if (hasPlatform)
            TextRenderer.DrawText(g, "Voie " + call.Station.Platform, captionFont,
                new Rectangle(bounds.Left + 30, bounds.Top + 23, Math.Max(1, bounds.Width - 184), 18), muted, TextFormatFlags.EndEllipsis);
        if (!demo)
        {
            int clock = first ? call.Departure : call.Arrival;
            string planned = date.AddSeconds(clock).ToString("HH:mm");
            var time = new Rectangle(bounds.Right - 128, bounds.Top, 56, bounds.Height);
            TextRenderer.DrawText(g, planned, captionFont, time, muted, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
            if (forecast[args.Index].HasValue)
            {
                string predicted = date.AddSeconds(clock + forecast[args.Index].Value).ToString("HH:mm");
                TextRenderer.DrawText(g, predicted, strongFont, new Rectangle(bounds.Right - 62, bounds.Top, 48, bounds.Height),
                    ink, TextFormatFlags.VerticalCenter | TextFormatFlags.Right);
            }
        }
        if ((args.State & DrawItemState.Focus) != 0) args.DrawFocusRectangle();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) update.Dispose();
        base.Dispose(disposing);
        if (disposing) { titleFont.Dispose(); strongFont.Dispose(); captionFont.Dispose(); textFont.Dispose(); }
    }
}
