// The first start's Custom choice: a fork of larp. The first window asks for the fork's GitHub repository (owner/name
// or its link); its blue "Is your fork not on GitHub?" opens the second, which takes the fork's zip or folder and says
// how Ignition reads one. Both look like Dialog's popups.
using System;
using System.Drawing;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Ignition
{
    /// <summary>A small popup in Dialog's frame: a header, text from the top down, buttons bottom right.</summary>
    abstract class SmallWindow : Form
    {
        protected readonly int W, left, right, textW;
        protected int y;
        Point dragFrom;

        protected int S(float v) => (int)Math.Round(v * DeviceDpi / 96f * Theme.Zoom);

        protected SmallWindow(string title)
        {
            Text = title;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            BackColor = Theme.Dialog;
            ForeColor = Theme.DialogText;
            Font = Theme.Z(Theme.Body);
            KeyPreview = true;
            DoubleBuffered = true;
            W = S(720); right = S(44);
            var header = new DialogHeader(title) { Dock = DockStyle.Top };
            header.Height = header.PreferredHeight;
            header.CloseClicked += (s, e) => Close();
            Controls.Add(header);
            Drag(header);
            left = header.TextLeft;
            textW = W - left - right;
            y = header.Height + S(18);
            Paint += (s, e) => { using (var pen = new Pen(Theme.DialogLine)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1); };
            Drag(this);
        }

        /// <summary>A paragraph at the next place down.</summary>
        protected Label AddText(string text, Font font = null, Color? color = null, int after = 14)
        {
            var l = new Label
            {
                Text = text, Font = Theme.Z(font ?? DialogHeader.BodyFont), ForeColor = color ?? Theme.DialogText, AutoSize = true,
                MaximumSize = new Size(textW, 0), Location = new Point(left, y), UseMnemonic = false, BackColor = Color.Transparent,
            };
            Controls.Add(l);
            Drag(l);
            y = l.Top + l.PreferredHeight + S(after);
            return l;
        }

        /// <summary>The buttons in a row, bottom right, the last one the main one; then the window's size.</summary>
        protected void AddButtons(params PillButton[] buttons)
        {
            int bh = S(54), x = W - right;
            y += S(10);
            for (int i = buttons.Length - 1; i >= 0; i--)
            {
                int bw = Math.Max(S(150), buttons[i].TextWidth + S(64));
                x -= bw;
                buttons[i].Bounds = new Rectangle(x, y, bw, bh);
                Controls.Add(buttons[i]);
                x -= S(16);
            }
            ClientSize = new Size(W, y + bh + S(36));
        }

        protected override void OnLoad(EventArgs e) { Opacity = 0; base.OnLoad(e); }
        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }
        protected override void OnShown(EventArgs e) { base.OnShown(e); Anim.FadeForm(this, 1, 140); }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData == Keys.Escape) { Close(); return true; }
            return base.ProcessDialogKey(keyData);
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; } // CS_DROPSHADOW
        }

        protected void Drag(Control c)
        {
            c.MouseDown += (s, e) => dragFrom = Cursor.Position;
            c.MouseMove += (s, e) =>
            {
                if (e.Button != MouseButtons.Left) return;
                var p = Cursor.Position;
                Location = new Point(Location.X + p.X - dragFrom.X, Location.Y + p.Y - dragFrom.Y);
                dragFrom = p;
            };
        }
    }

    /// <summary>Custom: the GitHub repository of a larp fork, or (through the link) its zip.</summary>
    sealed class ForkRepoWindow : SmallWindow
    {
        /// <summary>The repository typed, as owner/name; null when none was given.</summary>
        public string Repo { get; private set; }
        /// <summary>The fork's zip or folder, chosen in the zip window; null when none was.</summary>
        public string ZipPath { get; private set; }

        readonly TextBox box;
        readonly Label error;

        public ForkRepoWindow(string folder) : base(L.T("Install a larp fork"))
        {
            AddText(L.T("Type the fork's GitHub repository as owner/name, or paste its link. Ignition downloads the zip from its newest release and installs it. Updates for it also come from there."));
            var frame = new Panel { BackColor = Theme.Field, Location = new Point(left, y), Size = new Size(textW, S(48)) };
            box = new TextBox
            {
                BorderStyle = BorderStyle.None, BackColor = Theme.Field, ForeColor = Theme.FieldText, Font = Theme.Z(DialogHeader.BodyFont),
                Location = new Point(S(16), 0), Width = textW - S(32),
            };
            box.Top = (frame.Height - box.PreferredHeight) / 2;
            frame.Controls.Add(box);
            frame.Click += (s, e) => box.Focus();
            frame.Paint += (s, e) => { using (var pen = new Pen(box.Focused ? Theme.FieldLineFocus : Theme.FieldLine)) e.Graphics.DrawRectangle(pen, 0, 0, frame.Width - 1, frame.Height - 1); };
            box.GotFocus += (s, e) => frame.Invalidate();
            box.LostFocus += (s, e) => frame.Invalidate();
            box.TextChanged += (s, e) => error.Text = "";
            Controls.Add(frame);
            y = frame.Bottom + S(8);

            var link = new LinkLabel
            {
                Text = L.T("Is your fork not on GitHub?"), AutoSize = true, Font = Theme.Z(DialogHeader.BodyFont), Location = new Point(left, y),
                LinkColor = Theme.Link, ActiveLinkColor = Theme.LinkHover, VisitedLinkColor = Theme.Link, LinkBehavior = LinkBehavior.HoverUnderline,
                BackColor = Color.Transparent, UseMnemonic = false,
            };
            link.LinkClicked += (s, e) =>
            {
                using (var z = new ForkZipWindow(folder))
                {
                    z.ShowDialog(this);
                    if (z.ZipPath == null) return;
                    ZipPath = z.ZipPath;
                    Close();
                }
            };
            Controls.Add(link);
            y = link.Top + link.PreferredHeight + S(10);
            // room for two lines: a translated message can be long
            error = new Label { AutoSize = false, Font = Theme.Z(DialogHeader.BodyFont), ForeColor = Theme.Bad, Location = new Point(left, y), Size = new Size(textW, S(50)), BackColor = Color.Transparent };
            Controls.Add(error);
            y = error.Bottom;

            var cancel = new PillButton(L.T("Cancel"), false, 11f);
            var install = new PillButton(L.T("Install"), true, 11f);
            cancel.Click += (s, e) => Close();
            install.Click += (s, e) => Done();
            box.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Done(); } };
            AddButtons(cancel, install);
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); box.Focus(); }

        /// <summary>The repository from what was typed: owner/name itself, a github.com link to it, or a git.gtahub.st or gitlab.com
        /// link (kept with its host in front, as git.gtahub.st/owner/name).</summary>
        public static string ParseRepo(string text)
        {
            string repo = (text ?? "").Trim().Trim('/');
            var m = Regex.Match(repo, @"(?:^|//|\b)(github\.com|" + Regex.Escape(GitHub.GtaHub) + "|" + Regex.Escape(GitHub.GitLab) + @")/([^/\s]+/[^/\s#?]+)", RegexOptions.IgnoreCase);
            if (m.Success)
            {
                repo = Regex.Replace(m.Groups[2].Value, @"\.git$", "", RegexOptions.IgnoreCase);
                if (!m.Groups[1].Value.Equals("github.com", StringComparison.OrdinalIgnoreCase)) repo = m.Groups[1].Value.ToLowerInvariant() + "/" + repo;
            }
            return GitHub.ValidRepo(repo) ? repo : null;
        }

        void Done()
        {
            string repo = ParseRepo(box.Text);
            if (repo == null)
            {
                error.Text = box.Text.Trim().Length == 0 ? L.T("Type the fork's repository first.")
                                                          : L.T("That isn't a GitHub repository. Type it as owner/name, for example gamingwithhomie/larp.");
                box.Focus();
                return;
            }
            Repo = repo;
            Close();
        }
    }

    /// <summary>"Is your fork not on GitHub?": the fork's zip or folder, and how Ignition reads one.</summary>
    sealed class ForkZipWindow : SmallWindow
    {
        /// <summary>The zip or folder chosen (one holding a full larp), or null.</summary>
        public string ZipPath { get; private set; }

        readonly Label error;
        readonly string folder;

        public ForkZipWindow(string folder) : base(L.T("Install a fork from a zip or folder"))
        {
            this.folder = folder;
            AddText(L.F("Choose the fork's zip, or the folder you unzipped it into. If you put a zip next to {0}, Ignition also installs it as soon as it appears.",
                        Path.GetFileName(Application.ExecutablePath)));
            AddText(L.T("HOW IGNITION READS A FORK"), Theme.Pick("Text Bold", 8.25f), Theme.Label, after: 8);
            AddText("•  " + L.T("Ignition looks for larp.exe anywhere inside it, in a bin\\ folder or loose with its files around it. It puts each file where it keeps larp's own files."), after: 8);
            AddText("•  " + L.T("Ignition takes the version from its BUILD.txt. If a fork has no BUILD.txt, or one that isn't larp's, Ignition names it after the zip, the folder or its notes."), after: 8);
            AddText("•  " + L.T("Ignition reads its launch script (bin\\launch.ps1) but never runs it. Instead, Ignition passes larp the same switches from options.ini and from bin\\extra-env.txt."));
            error = new Label { AutoSize = false, Font = Theme.Z(DialogHeader.BodyFont), ForeColor = Theme.Bad, Location = new Point(left, y), Size = new Size(textW, S(48)), BackColor = Color.Transparent };
            Controls.Add(error);
            y = error.Bottom;

            var cancel = new PillButton(L.T("Cancel"), false, 11f);
            var pickFolder = new PillButton(L.T("Choose folder…"), false, 11f);
            var choose = new PillButton(L.T("Choose zip…"), true, 11f);
            cancel.Click += (s, e) => Close();
            pickFolder.Click += (s, e) => Choose(true);
            choose.Click += (s, e) => Choose(false);
            AddButtons(cancel, pickFolder, choose);
        }

        /// <summary>The file or folder dialog: a zip, or (<paramref name="folder"/>) a folder with larp in it. Null if
        /// none was chosen.</summary>
        public static string Pick(IWin32Window owner, bool folder)
        {
            if (folder)
                using (var dlg = new FolderBrowserDialog { Description = L.T("The folder the fork is in (the one with larp.exe or its bin\\ folder)"), ShowNewFolderButton = false })
                    return dlg.ShowDialog(owner) == DialogResult.OK ? dlg.SelectedPath : null;
            using (var dlg = new OpenFileDialog { Title = L.T("The fork's zip"), Filter = L.T("larp package") + " (*.zip)|*.zip" })
                return dlg.ShowDialog(owner) == DialogResult.OK ? dlg.FileName : null;
        }

        void Choose(bool pickFolder)
        {
            string path = Pick(this, pickFolder);
            if (path == null) return;
            Cursor = Cursors.WaitCursor;
            var u = PackageUpdate.ReadChosen(path, folder, out string problem);
            Cursor = Cursors.Default;
            if (u == null) { error.Text = problem; return; }
            ZipPath = path;
            Close();
        }
    }
}
