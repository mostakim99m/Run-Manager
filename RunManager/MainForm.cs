// Run Manager main window: every startup item in one list, with filters,
// search, on/off switches, delete-with-backup and a per-row menu.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using Suite.Shared;

namespace RunManager
{
    /// <summary>Icon + name + publisher, painted in one control.</summary>
    sealed class NameCell : Control
    {
        readonly Palette P;
        readonly Image icon;
        readonly string name, sub;
        public bool Dim;

        public NameCell(Palette p, Image icon, string name, string sub)
        {
            P = p; this.icon = icon; this.name = name; this.sub = sub;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Dock = DockStyle.Fill;
            Margin = Padding.Empty;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float k = g.DpiX / 96f;
            int ic = (int)(24 * k), x = (int)(4 * k);
            if (icon != null)
                g.DrawImage(icon, new Rectangle(x, (Height - ic) / 2, ic, ic));
            int tx = x + ic + (int)(10 * k);
            using (var f1 = Fonts.Ui(9.75f, FontStyle.Bold))
            using (var f2 = Fonts.Ui(8.5f))
            {
                var flags = TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
                int h1 = TextRenderer.MeasureText(g, "Ag", f1, Size.Empty, flags).Height;
                int h2 = string.IsNullOrEmpty(sub) ? 0 : TextRenderer.MeasureText(g, "Ag", f2, Size.Empty, flags).Height;
                int y = (Height - h1 - h2) / 2;
                TextRenderer.DrawText(g, name, f1, new Rectangle(tx, y, Width - tx, h1), Dim ? P.Muted : P.Text, flags);
                if (h2 > 0) TextRenderer.DrawText(g, sub, f2, new Rectangle(tx, y + h1, Width - tx, h2), P.Faint, flags);
            }
        }
    }

    /// <summary>One line of text with "…" at the end when it doesn't fit (Label wraps instead).</summary>
    sealed class TextCell : Control
    {
        public TextCell(string text, Color color, Font font)
        {
            Text = text; ForeColor = color; Font = font;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            Dock = DockStyle.Fill;
            Margin = new Padding(0, 0, 8, 0);
        }

        protected override void OnPaint(PaintEventArgs e) =>
            TextRenderer.DrawText(e.Graphics, Text, Font, ClientRectangle, ForeColor,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnForeColorChanged(EventArgs e) { base.OnForeColorChanged(e); Invalidate(); }
    }

    sealed class MainForm : DarkForm
    {
        public const string Version = "1.0";

        enum Tab { All, Registry, Folder, Task }

        List<StartupItem> items = new List<StartupItem>();
        readonly Dictionary<string, Image> icons = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<Tab, Button> tabs = new Dictionary<Tab, Button>();
        readonly System.Windows.Forms.Timer searchDelay = new System.Windows.Forms.Timer { Interval = 220 };
        readonly ToolTip tips = new ToolTip();
        readonly bool admin = Elevation.IsAdmin;
        Tab tab = Tab.All;
        bool showWindowsTasks, scanning;

        Panel rowsHost;
        TextBox search;
        CheckBox winTasks;
        Button deletedBtn;
        ToolStripStatusLabel statusLbl, adminLbl;
        float k = 1f;

        public MainForm() : base(Palette.Dark)
        {
            Text = "Run Manager" + (admin ? "  (Administrator)" : "");
            Icon = AppIcons.ToIcon(AppIcons.RunList(64));
            MinimumSize = new Size(860, 500);
            ClientSize = new Size(1040, 640);
            k = Dpi;
            BuildUi();
            FinishLayout();
            searchDelay.Tick += (s, e) => { searchDelay.Stop(); Populate(); };
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (!PreviewMode) Rescan();
        }

        /// <summary>UI checks only: show given items instead of scanning this PC.</summary>
        internal static bool PreviewMode = false;   // set only by the Linux UI smoke test (tools/)
        internal void ShowItems(List<StartupItem> list) { items = list; scanning = false; Populate(); }

        int S(int v) => (int)Math.Round(v * k);

        // ── layout ───────────────────────────────────────────────────────
        void BuildUi()
        {
            var header = new Panel { Dock = DockStyle.Top, Height = 58, BackColor = P.Surface };
            var icon = new PictureBox { Image = AppIcons.RunList(28), Size = new Size(28, 28), Location = new Point(18, 15), BackColor = Color.Transparent };
            var title = Ui.Label("Run Manager", P.Text, 13f, FontStyle.Bold);
            title.Location = new Point(54, 15);
            var ver = Ui.Label("v" + Version + "  ·  every place Windows starts programs from", P.Muted, 9f);
            ver.Location = new Point(176, 21);
            var buttons = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, Padding = new Padding(0, 13, 12, 0), BackColor = P.Surface };
            var refresh = Ui.Button(P, "⟳  Refresh", P.Text, P.Surface2);
            refresh.Click += (s, e) => Rescan();
            var add = Ui.Button(P, "⊕  Add", P.Bg, P.Accent);
            add.Click += (s, e) => OpenAdd();
            deletedBtn = Ui.Button(P, "↺  Deleted", P.Text, P.Surface2);
            deletedBtn.Click += (s, e) => OpenDeleted();
            var about = Ui.Button(P, "ⓘ", P.Muted, P.Surface2);
            tips.SetToolTip(about, "About");
            about.Click += (s, e) => DarkMessage.Show(this, P, "About Run Manager",
                $"Run Manager {Version}\nNative Windows build\n\nShows every place Windows starts programs from:\nRun / RunOnce registry keys, Startup folders\nand Task Scheduler logon tasks.\n\nDeveloped by Mostakim Alam", AppIcons.RunList(96));
            var list = new List<Button> { refresh, add, deletedBtn };
            if (!admin)
            {
                var elevate = Ui.Button(P, "🛡  Run as admin", P.Bg, P.Yellow);
                elevate.Click += (s, e) => { if (Elevation.RelaunchAsAdmin()) Application.Exit(); };
                tips.SetToolTip(elevate, "Needed to change items set up for all users");
                list.Add(elevate);
            }
            list.Add(about);
            foreach (var b in list) { b.Margin = new Padding(6, 0, 0, 0); buttons.Controls.Add(b); }
            header.Controls.Add(buttons);
            header.Controls.Add(icon);
            header.Controls.Add(title);
            header.Controls.Add(ver);

            // filter bar: tabs left, search + Windows-tasks switch right
            var filter = new Panel { Dock = DockStyle.Top, Height = 48, BackColor = P.Bg };
            var tabFlow = new FlowLayoutPanel { Dock = DockStyle.Left, AutoSize = true, WrapContents = false, Padding = new Padding(14, 10, 0, 0) };
            foreach (Tab t in Enum.GetValues(typeof(Tab)))
            {
                var b = Ui.Button(P, TabTitle(t, 0), P.Muted, P.Bg);
                b.Margin = new Padding(0, 0, 4, 0);
                var tt = t;
                b.Click += (s, e) => { tab = tt; Populate(); };
                tabs[t] = b;
                tabFlow.Controls.Add(b);
            }
            var right = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false, Padding = new Padding(0, 12, 14, 0) };
            winTasks = new CheckBox { Text = "Windows tasks", ForeColor = P.Muted, AutoSize = true, Margin = new Padding(0, 3, 14, 0), Font = Fonts.Ui(9f) };
            tips.SetToolTip(winTasks, "Also show Windows' own logon tasks (\\Microsoft\\…). Change these with care.");
            winTasks.CheckedChanged += (s, e) => { showWindowsTasks = winTasks.Checked; Populate(); };
            search = new TextBox { Width = 230, Font = Fonts.Ui(9.75f) };
            Ui.StyleInput(search, P);
            SetCue(search, "Search name, command, publisher…");
            search.TextChanged += (s, e) => { searchDelay.Stop(); searchDelay.Start(); };
            right.Controls.Add(winTasks);
            right.Controls.Add(search);
            filter.Controls.Add(tabFlow);
            filter.Controls.Add(right);

            var colHdr = new TableLayoutPanel { Dock = DockStyle.Top, Height = 28, ColumnCount = 6, BackColor = P.Surface2, Padding = new Padding(8, 0, 8, 0) };
            foreach (var (txt, w) in Columns())
            {
                colHdr.ColumnStyles.Add(w < 0 ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.Absolute, w));
                colHdr.Controls.Add(new Label { Text = txt, ForeColor = P.Muted, Font = Fonts.Ui(9f, FontStyle.Bold), Dock = DockStyle.Fill,
                                                TextAlign = txt == "Name" || txt == "Command" || txt == "Location" ? ContentAlignment.MiddleLeft : ContentAlignment.MiddleCenter });
            }
            rowsHost = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = P.Bg };

            var bar = new StatusStrip { BackColor = P.Surface2, SizingGrip = false };
            statusLbl = new ToolStripStatusLabel("Scanning…") { ForeColor = P.Muted, Spring = true, TextAlign = ContentAlignment.MiddleLeft };
            adminLbl = new ToolStripStatusLabel(admin ? "● Administrator" : "● Standard user — all-users items need “Run as admin”")
            { ForeColor = admin ? P.Green : P.Yellow };
            bar.Items.Add(statusLbl);
            bar.Items.Add(adminLbl);

            Controls.Add(rowsHost);
            Controls.Add(colHdr);
            Controls.Add(filter);
            Controls.Add(header);
            Controls.Add(bar);
            rowsHost.BringToFront();
        }

        static (string, float)[] Columns() => new (string, float)[]
            { ("On", 58), ("Name", 250), ("Command", -1), ("Location", 200), ("Status", 104), ("", 80) };

        static string TabTitle(Tab t, int n)
        {
            string name = t == Tab.All ? "All" : t == Tab.Registry ? "Registry" : t == Tab.Folder ? "Startup folder" : "Scheduled tasks";
            return $"{name}  {n}";
        }

        static void SetCue(TextBox box, string cue)
        {
            try { box.HandleCreated += (s, e) => SendMessage(box.Handle, 0x1501, (IntPtr)1, cue); } catch { }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, string l);

        // ── scanning ─────────────────────────────────────────────────────
        void Rescan()
        {
            if (scanning) return;
            scanning = true;
            statusLbl.Text = "Scanning startup locations…";
            ShowMessage("Scanning startup locations…");
            var th = new Thread(() =>
            {
                var warnings = new List<string>();
                List<StartupItem> found;
                try { found = Scanner.ScanAll(warnings); }
                catch (Exception ex) { found = new List<StartupItem>(); warnings.Add(ex.Message); }
                var newIcons = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);
                foreach (var it in found)
                {
                    string p = it.Program;
                    if (string.IsNullOrEmpty(p) || newIcons.ContainsKey(p) || icons.ContainsKey(p) || !System.IO.File.Exists(p)) continue;
                    try { using (var ico = Icon.ExtractAssociatedIcon(p)) newIcons[p] = new Bitmap(ico.ToBitmap(), 32, 32); } catch { }
                }
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        foreach (var kv in newIcons) icons[kv.Key] = kv.Value;
                        items = found;
                        scanning = false;
                        Populate();
                        if (warnings.Count > 0) statusLbl.Text += "   ⚠ " + string.Join("; ", warnings);
                    }));
                }
                catch { }
            }) { IsBackground = true };
            th.SetApartmentState(ApartmentState.STA);   // COM (Task Scheduler, WScript.Shell)
            th.Start();
        }

        bool Matches(StartupItem it, Tab t, string q)
        {
            if (it.IsWindowsTask && !showWindowsTasks) return false;
            if (t == Tab.Registry && it.Kind != ItemKind.Registry) return false;
            if (t == Tab.Folder && it.Kind != ItemKind.Folder) return false;
            if (t == Tab.Task && it.Kind != ItemKind.Task) return false;
            if (string.IsNullOrEmpty(q)) return true;
            return Has(it.Name, q) || Has(it.Command, q) || Has(it.Publisher, q) || Has(it.Source, q) || Has(it.Location, q);
        }

        static bool Has(string s, string q) => s != null && s.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0;

        void ShowMessage(string text)
        {
            ClearRows();
            rowsHost.Controls.Add(new Label { Text = "\n\n   " + text, ForeColor = P.Muted, Dock = DockStyle.Fill, Font = Fonts.Ui(10f) });
        }

        void ClearRows()
        {
            var old = new Control[rowsHost.Controls.Count];
            rowsHost.Controls.CopyTo(old, 0);
            rowsHost.Controls.Clear();
            foreach (var c in old) c.Dispose();
        }

        void Populate()
        {
            if (scanning) return;
            string q = search.Text.Trim();
            foreach (Tab t in Enum.GetValues(typeof(Tab)))
            {
                int n = items.FindAll(it => Matches(it, t, q)).Count;
                tabs[t].Text = TabTitle(t, n);
                Ui.Restyle(tabs[t], t == tab ? P.Text : P.Muted, t == tab ? P.AccentDim : P.Bg);
            }
            var shown = items.FindAll(it => Matches(it, tab, q));

            rowsHost.SuspendLayout();
            ClearRows();
            if (shown.Count == 0)
                rowsHost.Controls.Add(new Label
                {
                    Text = "\n\n   " + (items.Count == 0 ? "No startup items found." : "Nothing matches this filter."),
                    ForeColor = P.Muted, Dock = DockStyle.Fill, Font = Fonts.Ui(10f),
                });
            else
                for (int i = shown.Count - 1; i >= 0; i--)   // Dock=Top stacks in reverse
                    rowsHost.Controls.Add(BuildRow(shown[i], i));
            rowsHost.ResumeLayout();

            UpdateCounts();
            int del = Ops.LoadBackups().Count;
            deletedBtn.Text = "↺  Deleted" + (del > 0 ? "  " + del : "");
        }

        Panel BuildRow(StartupItem it, int idx)
        {
            var row = new Panel { Height = S(50), Dock = DockStyle.Top, BackColor = idx % 2 == 1 ? P.Surface2 : P.Surface };
            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 6, RowCount = 1, Padding = new Padding(S(8), 0, S(8), 0) };
            foreach (var (_, w) in Columns())
                t.ColumnStyles.Add(w < 0 ? new ColumnStyle(SizeType.Percent, 100) : new ColumnStyle(SizeType.Absolute, S((int)w)));
            t.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            Label L(string text, Color c, Font f, ContentAlignment align = ContentAlignment.MiddleLeft) =>
                new Label { Text = text, ForeColor = c, Font = f, Dock = DockStyle.Fill, TextAlign = align, AutoEllipsis = true, UseMnemonic = false };

            // switch
            var sw = new ToggleSwitch(P) { Checked = it.Enabled, Anchor = AnchorStyles.None, Size = new Size(S(40), S(22)) };
            if (!it.CanToggle) { sw.Enabled = false; tips.SetToolTip(sw, "RunOnce items run once and remove themselves — they can only be deleted."); }

            // name + publisher
            icons.TryGetValue(it.Program ?? "", out var img);
            var name = new NameCell(P, img ?? TrayMenu.Paint(it.Kind == ItemKind.Task ? "clock" : it.Kind == ItemKind.Folder ? "folder" : "window", P.Muted, S(24)),
                                    it.Name, string.IsNullOrEmpty(it.Publisher) ? "" : it.Publisher) { Dim = !it.Enabled };
            tips.SetToolTip(name, it.Name + (string.IsNullOrEmpty(it.Publisher) ? "" : "\n" + it.Publisher));

            var cmd = new TextCell(it.Command, it.Enabled ? P.Muted : P.Faint, Fonts.Mono(8.75f));
            tips.SetToolTip(cmd, it.Command);
            var loc = new TextCell(it.Source, it.AllUsers ? P.Orange : P.Accent, Fonts.Ui(8.75f));
            tips.SetToolTip(loc, it.Location + (it.AllUsers && !admin ? "\n(all users — needs administrator to change)" : ""));

            var status = L("", P.Muted, Fonts.Ui(9f, FontStyle.Bold), ContentAlignment.MiddleCenter);
            void ShowStatus()
            {
                if (it.FileMissing) { status.Text = "⚠ Missing file"; status.ForeColor = P.Red; tips.SetToolTip(status, "The program no longer exists:\n" + it.Program); return; }
                status.Text = it.Enabled ? "● Enabled" : "○ Disabled";
                status.ForeColor = it.Enabled ? P.Green : P.Muted;
                tips.SetToolTip(status, !it.Enabled && it.DisabledAt.HasValue ? "Disabled on " + it.DisabledAt.Value.ToString("dd MMM yyyy, h:mm tt") : "");
            }
            ShowStatus();

            sw.CheckedChanged += (s, e) =>
            {
                bool want = sw.Checked;
                if (Toggle(it, want)) { name.Dim = !want; name.Invalidate(); cmd.ForeColor = want ? P.Muted : P.Faint; ShowStatus(); UpdateCounts(); }
                else sw.SetSilently(!want);
            };

            var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, S(11), 0, 0), Margin = Padding.Empty };
            var more = Ui.Button(P, "⋯", P.Text, P.AccentDim, true);
            more.AutoSize = false; more.Size = new Size(S(30), S(28)); more.Margin = new Padding(0, 0, S(6), 0);
            tips.SetToolTip(more, "More");
            more.Click += (s, e) => RowMenu(it, sw).Strip.Show(more, new Point(0, more.Height));
            var del = Ui.Button(P, "✕", P.Red, P.AccentDim, true);
            del.AutoSize = false; del.Size = new Size(S(30), S(28)); del.Margin = Padding.Empty;
            tips.SetToolTip(del, "Delete (a backup is kept)");
            del.Click += (s, e) => Delete(it);
            actions.Controls.Add(more);
            actions.Controls.Add(del);

            t.Controls.Add(sw, 0, 0);
            t.Controls.Add(name, 1, 0);
            t.Controls.Add(cmd, 2, 0);
            t.Controls.Add(loc, 3, 0);
            t.Controls.Add(status, 4, 0);
            t.Controls.Add(actions, 5, 0);
            row.Controls.Add(t);
            return row;
        }

        void UpdateCounts()
        {
            string q = search.Text.Trim();
            var shown = items.FindAll(x => Matches(x, tab, q));
            int en = shown.FindAll(x => x.Enabled).Count;
            int miss = shown.FindAll(x => x.FileMissing).Count;
            int locked = admin ? 0 : shown.FindAll(x => x.AllUsers).Count;
            statusLbl.Text = $"{shown.Count} item{(shown.Count == 1 ? "" : "s")}  ·  {en} enabled  ·  {shown.Count - en} disabled" +
                             (miss > 0 ? $"  ·  {miss} missing file" : "") + (locked > 0 ? $"  ·  {locked} need admin" : "");
        }

        TrayMenu RowMenu(StartupItem it, ToggleSwitch sw)
        {
            var m = new TrayMenu(P);
            if (it.CanToggle)
                m.Add(it.Enabled ? "Disable" : "Enable", it.Enabled ? "toggle-off" : "toggle-on", it.Enabled ? P.Muted : P.Green,
                      () => sw.Checked = !it.Enabled);
            m.Add("Open file location", "folder", P.Yellow, () => Try(() => Ops.OpenFileLocation(it.Program)));
            string where = it.Kind == ItemKind.Registry ? "Open in Registry Editor" : it.Kind == ItemKind.Folder ? "Show in Startup folder" : "Open Task Scheduler";
            m.Add(where, "link", P.Accent, () => Try(() => Ops.OpenEntryLocation(it)));
            m.Add("Copy command", "copy", P.Muted, () => Try(() => Clipboard.SetText(string.IsNullOrEmpty(it.Command) ? it.Name : it.Command)));
            m.Separator();
            m.Add("Delete…", "trash", P.Red, () => Delete(it));
            m.Strip.Closed += (s, e) => BeginInvoke((Action)(() => m.Strip.Dispose()));
            return m;
        }

        // ── actions ──────────────────────────────────────────────────────
        bool Toggle(StartupItem it, bool on)
        {
            if (Ops.NeedsAdmin(it)) { AskAdmin(it.Name); return false; }
            try { Ops.SetEnabled(it, on); return true; }
            catch (UnauthorizedAccessException) { AskAdmin(it.Name); }
            catch (Exception ex) { DarkMessage.Show(this, P, "Run Manager", "Couldn't change '" + it.Name + "':\n" + ex.Message); }
            return false;
        }

        void Delete(StartupItem it)
        {
            if (Ops.NeedsAdmin(it)) { AskAdmin(it.Name); return; }
            if (!DarkMessage.Ask(this, P, "Delete", $"Delete '{it.Name}' from startup?\n\nIt is kept in “Deleted” so you can restore it later.", "Delete")) return;
            try
            {
                Ops.Delete(it);
                items.Remove(it);
                BeginInvoke((Action)Populate);   // the clicked row must not be disposed inside its own handler
            }
            catch (UnauthorizedAccessException) { AskAdmin(it.Name); }
            catch (Exception ex) { DarkMessage.Show(this, P, "Run Manager", "Couldn't delete '" + it.Name + "':\n" + ex.Message); }
        }

        void AskAdmin(string name)
        {
            if (admin)
            {
                DarkMessage.Show(this, P, "Access denied", $"Windows refused the change to '{name}', even as administrator.\nIt may be protected by the system.");
                return;
            }
            if (DarkMessage.Ask(this, P, "Administrator needed",
                $"'{name}' needs administrator rights to change (it applies to all users or is a protected task).\n\nRestart Run Manager as administrator?",
                "Restart as admin") && Elevation.RelaunchAsAdmin())
                Application.Exit();
        }

        void OpenAdd()
        {
            using (var d = new AddDialog(admin))
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                if (d.AllUsers && !admin) { AskAdmin(d.EntryName); return; }
                try { Ops.AddRegistry(d.EntryName, d.Command, d.AllUsers); Rescan(); }
                catch (UnauthorizedAccessException) { AskAdmin(d.EntryName); }
                catch (Exception ex) { DarkMessage.Show(this, P, "Run Manager", "Couldn't add the entry:\n" + ex.Message); }
            }
        }

        void OpenDeleted()
        {
            using (var d = new DeletedDialog(admin, AskAdmin))
            {
                d.ShowDialog(this);
                if (d.Changed) Rescan(); else Populate();
            }
        }

        void Try(Action a)
        {
            try { a(); }
            catch (Exception ex) { DarkMessage.Show(this, P, "Run Manager", ex.Message); }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { searchDelay.Dispose(); tips.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
