// Run Manager dialogs: add a startup entry, and restore deleted items.
using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using Suite.Core;
using Suite.Shared;

namespace RunManager
{
    abstract class SectionDialog : DarkForm
    {
        protected readonly Panel Body;
        protected readonly Panel Foot;

        protected SectionDialog(string title, string header, int w, int h) : base(Palette.Dark)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(w, h);

            var top = new Panel { Dock = DockStyle.Top, Height = 48, BackColor = P.Surface };
            var t = Ui.Label(header, P.Text, 12.5f, FontStyle.Bold);
            t.Location = new Point(20, 12);
            top.Controls.Add(t);

            Foot = new Panel { Dock = DockStyle.Bottom, Height = 56, BackColor = P.Bg };
            Foot.Paint += (s, e) => { using (var pen = new Pen(P.Border)) e.Graphics.DrawLine(pen, 0, 0, Foot.Width, 0); };

            Body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24, 14, 24, 8) };
            Controls.Add(Body);
            Controls.Add(Foot);
            Controls.Add(top);
            Body.BringToFront();
        }

        protected Button FootButton(string text, Color fg, Color bg, int rightOffset)
        {
            var b = Ui.Button(P, text, fg, bg);
            b.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            Foot.Controls.Add(b);
            Foot.Layout += (s, e) => b.Location = new Point(Foot.ClientSize.Width - rightOffset - b.Width, (Foot.Height - b.Height) / 2);
            return b;
        }
    }

    sealed class AddDialog : SectionDialog
    {
        readonly TextBox name, path, args;
        readonly RadioButton me, all;
        public string EntryName, Command;
        public bool AllUsers;

        public AddDialog(bool admin) : base("Add Startup Item", "⊕  Add Startup Item", 540, 400)
        {
            int y = 14;
            void Field(string text)
            {
                var l = Ui.Label(text, P.Muted, 9f);
                l.Location = new Point(24, y);
                Body.Controls.Add(l);
                y += 20;
            }
            Field("Name");
            name = new TextBox { Location = new Point(24, y), Width = 488 };
            Ui.StyleInput(name, P);
            Body.Controls.Add(name);
            y += 34;
            Field("Program");
            path = new TextBox { Location = new Point(24, y), Width = 398 };
            Ui.StyleInput(path, P);
            Body.Controls.Add(path);
            var browse = Ui.Button(P, "Browse", P.Accent, P.AccentDim, true);
            browse.AutoSize = false;
            browse.SetBounds(430, y - 1, 82, 26);
            browse.Click += (s, a) => Browse();
            Body.Controls.Add(browse);
            y += 34;
            Field("Arguments  (optional)");
            args = new TextBox { Location = new Point(24, y), Width = 488 };
            Ui.StyleInput(args, P);
            Body.Controls.Add(args);
            y += 40;
            Field("Start for");
            me = new RadioButton { Text = "Only me  (HKCU\\…\\Run)", Checked = true, ForeColor = P.Text, AutoSize = true, Location = new Point(24, y) };
            all = new RadioButton { Text = "All users  (HKLM\\…\\Run" + (admin ? ")" : ", needs administrator)"), ForeColor = P.Text, AutoSize = true, Location = new Point(24, y + 26) };
            Body.Controls.Add(me);
            Body.Controls.Add(all);

            var save = FootButton("  Add  ", P.Bg, P.Accent, 20);
            var cancel = FootButton("Cancel", P.Muted, P.Surface2, 20 + 90);
            cancel.DialogResult = DialogResult.Cancel;
            CancelButton = cancel;
            AcceptButton = save;
            save.Click += (s, a) => Save();
            FinishLayout();
        }

        void Browse()
        {
            using (var d = new OpenFileDialog
            {
                Title = "Select Program",
                Filter = "Programs (*.exe;*.bat;*.cmd;*.ps1;*.vbs)|*.exe;*.bat;*.cmd;*.ps1;*.vbs|All Files (*.*)|*.*",
            })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                path.Text = d.FileName;
                if (name.Text.Trim() == "") name.Text = Path.GetFileNameWithoutExtension(d.FileName);
            }
        }

        void Save()
        {
            string n = name.Text.Trim(), p = path.Text.Trim().Trim('"');
            if (n == "" || p == "") { DarkMessage.Show(this, P, "Add", "Please fill in the name and the program."); return; }
            if (!File.Exists(p) && !DarkMessage.Ask(this, P, "Add", "That file doesn't exist right now:\n" + p + "\n\nAdd it anyway?", "Add anyway")) return;
            EntryName = n;
            Command = CommandLine.Join(p, args.Text);
            AllUsers = all.Checked;
            DialogResult = DialogResult.OK;
            Close();
        }
    }

    sealed class DeletedDialog : SectionDialog
    {
        readonly Action<string> askAdmin;
        readonly Panel list;
        public bool Changed;

        public DeletedDialog(bool admin, Action<string> askAdmin) : base("Deleted Items", "↺  Deleted Items", 660, 440)
        {
            this.askAdmin = askAdmin;
            Body.Padding = new Padding(0);
            list = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = P.Bg };
            Body.Controls.Add(list);
            var note = Ui.Label("Items you delete are kept here so you can put them back.", P.Muted, 9f);
            note.Location = new Point(20, 19);
            Foot.Controls.Add(note);
            var close = FootButton("Close", P.Text, P.Surface2, 20);
            close.DialogResult = DialogResult.Cancel;
            CancelButton = close;
            Fill();
            FinishLayout();
        }

        void Fill()
        {
            list.SuspendLayout();
            var old = new Control[list.Controls.Count];
            list.Controls.CopyTo(old, 0);
            list.Controls.Clear();
            foreach (var c in old) c.Dispose();
            var all = Ops.LoadBackups();
            if (all.Count == 0)
                list.Controls.Add(new Label { Text = "\n\n   Nothing deleted yet.", ForeColor = P.Muted, Dock = DockStyle.Fill, Font = Fonts.Ui(10f) });
            for (int i = all.Count - 1; i >= 0; i--)
            {
                var b = all[i];
                var row = new Panel { Dock = DockStyle.Top, Height = 54, BackColor = i % 2 == 1 ? P.Surface2 : P.Surface };
                var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2, Padding = new Padding(14, 6, 10, 6) };
                t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
                t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 96));
                t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 40));
                t.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
                t.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
                var n = new Label { Text = b.Name, ForeColor = P.Text, Font = Fonts.Ui(9.75f, FontStyle.Bold), Dock = DockStyle.Fill, AutoEllipsis = true, UseMnemonic = false, TextAlign = ContentAlignment.BottomLeft };
                var d = new Label { Text = $"{b.Source}  ·  deleted {b.When}", ForeColor = P.Muted, Font = Fonts.Ui(8.5f), Dock = DockStyle.Fill, AutoEllipsis = true, UseMnemonic = false, TextAlign = ContentAlignment.TopLeft };
                new ToolTip().SetToolTip(d, b.Command);
                var restore = Ui.Button(P, "↺ Restore", P.Bg, P.Green, true);
                restore.Anchor = AnchorStyles.None;
                restore.Click += (s, e) => Restore(b);
                var forget = Ui.Button(P, "✕", P.Red, P.AccentDim, true);
                forget.AutoSize = false;
                forget.Size = new Size(30, 28);
                forget.Anchor = AnchorStyles.None;
                new ToolTip().SetToolTip(forget, "Remove from this list for good");
                forget.Click += (s, e) => Forget(b);
                t.Controls.Add(n, 0, 0);
                t.Controls.Add(d, 0, 1);
                t.Controls.Add(restore, 1, 0);
                t.SetRowSpan(restore, 2);
                t.Controls.Add(forget, 2, 0);
                t.SetRowSpan(forget, 2);
                row.Controls.Add(t);
                list.Controls.Add(row);
            }
            list.ResumeLayout();
        }

        void Restore(Backup b)
        {
            if (Ops.BackupNeedsAdmin(b)) { askAdmin(b.Name); return; }
            try
            {
                Ops.Restore(b);
                Changed = true;
                BeginInvoke((Action)Fill);
            }
            catch (UnauthorizedAccessException) { askAdmin(b.Name); }
            catch (Exception ex) { DarkMessage.Show(this, P, "Restore", "Couldn't restore '" + b.Name + "':\n" + ex.Message); }
        }

        void Forget(Backup b)
        {
            if (!DarkMessage.Ask(this, P, "Remove", $"Remove the backup of '{b.Name}'? It can't be restored after this.", "Remove")) return;
            Ops.Forget(b);
            BeginInvoke((Action)Fill);
        }
    }
}
