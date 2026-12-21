// The first start: Ignition.exe on its own, with no larp next to it. It installs larp from a larp.zip put
// beside it (there already, or dropped in while this window waits), the same way an update is applied, then
// the launcher opens as usual. So Ignition can be handed on alone: larp comes from its own release.
using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace Ignition
{
    sealed class SetupWindow : Form
    {
        readonly string folder;
        readonly Label body, status;
        readonly PillButton download, custom, close, darner;
        System.Threading.CancellationTokenSource downloading;
        readonly Timer recheck = new Timer { Interval = 1500 };
        FileSystemWatcher watch;
        bool installing, closing;
        // zips the user chose not to install (into a busy folder, or when asked at the start): asked once per zip
        readonly System.Collections.Generic.HashSet<string> declined = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Point dragFrom;

        /// <summary>Whether larp or Darner was installed (the launcher opens next).</summary>
        public bool Installed { get; private set; }

        public SetupWindow(string folder)
        {
            this.folder = folder;
            Text = "Ignition";
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Theme.Dialog;
            ForeColor = Theme.DialogText;
            Font = Theme.Z(Theme.Body);
            KeyPreview = true;
            DoubleBuffered = true;
            try
            {
                using (var s = typeof(SetupWindow).Assembly.GetManifestResourceStream("icon.ico"))
                    if (s != null) Icon = new Icon(s);
            }
            catch { }

            int S(float v) => (int)Math.Round(v * DeviceDpi / 96f * Theme.Zoom);
            // the buttons first: with long words (some languages) the window grows to fit all four in a row
            download = new PillButton("larp  \u25BE", true, 11f); // a dropdown of larp's builds (CNF, LarpCity, DelusionFix, dilih, Gimzzy)
            darner = new PillButton("Darner", false, 11f);
            custom = new PillButton(L.T("Custom…"), false, 11f);
            close = new PillButton(L.T("Close"), false, 11f);
            int dw = Math.Max(S(210), download.TextWidth + S(64)), nw = Math.Max(S(170), darner.TextWidth + S(64));
            int cw = Math.Max(S(150), custom.TextWidth + S(64)), xw = Math.Max(S(120), close.TextWidth + S(64));
            int right = S(44);
            int W = Math.Max(S(780), dw + nw + cw + xw + 3 * S(16) + 2 * right);

            var header = new DialogHeader(L.T("Choose what to install")) { Dock = DockStyle.Top };
            header.Height = header.PreferredHeight;
            header.CloseClicked += (s, e) => CloseNow();
            Controls.Add(header);
            Drag(header);

            int left = header.TextLeft, textW = W - left - right;
            // first of all: where the official build of larp is (the builds below are community versions)
            string recommendText = L.F("I recommend getting the official build of larp from larp's Fluxer server: {0}", GitHub.FluxerInvite)
                                   + "\n" + L.T("The larp builds below are community versions. None of them is the official build.");
            var recommend = new LinkLabel
            {
                Text = recommendText, Font = Theme.Z(Theme.Pick("Text Bold", 11.25f)), ForeColor = Theme.Heading, AutoSize = true,
                MaximumSize = new Size(textW, 0), Location = new Point(left, header.Height + S(18)), UseMnemonic = false,
                LinkColor = Theme.Accent, ActiveLinkColor = Theme.Accent, VisitedLinkColor = Theme.Accent, LinkBehavior = LinkBehavior.HoverUnderline,
            };
            int at = recommendText.IndexOf(GitHub.FluxerInvite, StringComparison.Ordinal);
            recommend.Links.Clear();
            if (at >= 0) recommend.Links.Add(at, GitHub.FluxerInvite.Length);
            recommend.LinkClicked += (s, e) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(GitHub.FluxerInvite) { UseShellExecute = true }); } catch { } };
            Controls.Add(recommend);
            int bodyTop = recommend.Top + recommend.PreferredHeight + S(16);
            body = new Label
            {
                Font = Theme.Z(DialogHeader.BodyFont), ForeColor = Theme.DialogText, AutoSize = false,
                Location = new Point(left, bodyTop),
                Size = new Size(textW, Math.Max(S(190), TextRenderer.MeasureText(WaitingText(), Theme.Z(DialogHeader.BodyFont), new Size(textW, 0), TextFormatFlags.WordBreak).Height + S(10))),
            };
            Controls.Add(body);
            Drag(body);
            status = new Label
            {
                Font = Theme.Z(DialogHeader.BodyFont), ForeColor = Theme.DialogText, AutoSize = false,
                Location = new Point(left, body.Bottom + S(6)), Size = new Size(textW, S(56)),
            };
            Controls.Add(status);
            Drag(status);

            int bh = S(54), y = status.Bottom + S(24);
            download.Bounds = new Rectangle(W - right - dw, y, dw, bh);
            darner.Bounds = new Rectangle(download.Left - S(16) - nw, y, nw, bh);
            custom.Bounds = new Rectangle(darner.Left - S(16) - cw, y, cw, bh);
            close.Bounds = new Rectangle(custom.Left - S(16) - xw, y, xw, bh);
            download.Click += (s, e) =>
            {
                if (installing || downloading != null) return;
                ChoiceList.ShowUnder(download, GitHub.Builds.Select(b => b.Label).ToArray(), -1, i => { if (i >= 0) Download(GitHub.Builds[i].Repo + BuildMark + GitHub.Builds[i].Label); }, maxRows: 6, tags: i => GitHub.Builds[i].Cards);
            };
            darner.Click += (s, e) => DownloadDarner();
            custom.Click += (s, e) => Custom();
            close.Click += (s, e) => CloseNow();
            Controls.Add(download);
            Controls.Add(darner);
            Controls.Add(custom);
            Controls.Add(close);
            ClientSize = new Size(W, y + bh + S(36));
            Drag(this);
            Paint += (s, e) => { using (var pen = new Pen(Theme.DialogLine)) e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1); };

            Waiting();
            recheck.Tick += (s, e) => { recheck.Stop(); Check(); };
        }

        string WaitingText() =>
            L.T("Ignition is the launcher only. Choose what it starts the game with:") + "\n\n"
            + L.F("larp: a build of larp from its releases, the one for your {0} graphics card. Pick which one from the list.",
                  GitHub.GpuFlavour() == "amd" ? "AMD" : "NVIDIA")
            + "\n" + L.F("Darner: another translation layer, from its GitHub releases ({0}). It needs an NVIDIA RTX graphics card.", Darner.Repo)
            + "\n" + L.T("Custom: a fork of larp, from its GitHub repository, a zip or a folder.")
            + "\n\n" + L.F("If you put a larp zip in this folder, next to {0}, Ignition installs it as soon as it appears.", Path.GetFileName(Application.ExecutablePath))
            + "\n\n" + folder;

        void Waiting(string note = null)
        {
            body.Text = WaitingText();
            status.ForeColor = note != null ? Theme.Bad : Theme.DialogText;
            status.Text = note ?? L.T("Waiting for larp.zip…");
            download.Enabled = custom.Enabled = close.Enabled = darner.Enabled = true;
        }

        protected override void OnLoad(EventArgs e) { Opacity = 0; base.OnLoad(e); }

        protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); Native.RoundCorners(Handle); }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // larp already next to Ignition (a zip, or a folder it was unzipped into): asked about first, and only a
            // no shows the choices
            var near = InstallFrom != null || DownloadRepo != null ? new System.Collections.Generic.List<PackageUpdate>() : PackageUpdate.FindNear(folder);
            // moved here from a busy folder: what was being installed there carries on here
            if (InstallFrom != null) { declined.Add(InstallFrom); BeginInvoke((Action)(() => InstallZipFile(InstallFrom))); } // not twice by the folder watch
            else if (DownloadRepo != null) BeginInvoke((Action)(() => Download(DownloadRepo)));
            if (near.Count == 0 || !AskFound(near[0]))
            {
                foreach (var u in near) declined.Add(u.ZipPath);
                download.Focus();
            }
            Anim.FadeForm(this, 1, 160);
            try
            {
                watch = new FileSystemWatcher(folder, "*.zip") { NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size };
                FileSystemEventHandler poke = (s, ev) => { try { BeginInvoke((Action)(() => { recheck.Stop(); recheck.Start(); })); } catch { } };
                watch.Created += poke; watch.Changed += poke;
                watch.Renamed += (s, ev) => poke(s, ev);
                watch.EnableRaisingEvents = true;
            }
            catch { }
            Check();
        }

        /// <summary>Looks for a larp package zip in the folder and installs the newest one found.</summary>
        void Check()
        {
            if (installing || IsDisposed) return;
            string[] zips;
            try { zips = Directory.GetFiles(folder, "*.zip").OrderByDescending(File.GetLastWriteTimeUtc).ToArray(); }
            catch { return; }
            foreach (string z in zips)
            {
                PackageUpdate u;
                try { u = PackageUpdate.Read(z); }
                catch (IOException) { status.Text = L.F("Waiting for {0} to finish copying…", Path.GetFileName(z)); recheck.Start(); return; }
                catch { continue; } // not a zip after all
                if (u == null || u.IsPatch) continue; // a zip, but not larp (or only an update to it)
                if (declined.Contains(z)) continue;
                if (!FolderIsFree())
                {
                    bool? place = Place(z, null);
                    if (place == null) return; // moved to a folder of its own, and started again there
                    if (place == false) { declined.Add(z); return; }
                }
                Install(u, keepZip: false);
                return;
            }
        }

        /// <summary>Asks whether to use larp found next to Ignition, and installs it on yes (true).</summary>
        bool AskFound(PackageUpdate u)
        {
            string what = u.IsFork ? PackageUpdate.Describe(u.BuildLine) : "larp " + (PackageUpdate.Describe(u.BuildLine) ?? u.BuildLine);
            string text = L.T("Ignition found a larp installation next to it:") + "\n\n" + what.Trim() + "\n" + u.ZipPath
                + (u.IsFork || u.Flat ? "\n\n" + u.Findings() : "")
                + "\n\n" + (u.IsFolder ? L.T("Do you want to use it? Ignition copies its files into its own folder, along with its saves and settings (data\\) if it has any. The original folder stays as it is.")
                                       : L.T("Do you want to use it? Ignition installs it into its own folder and leaves the zip as it is."));
            if (Dialog.Show(null, L.T("larp found"), text, new[] { L.T("No, see other options"), L.T("Use it") }) != 1) return false;
            if (!FolderIsFree(u.ZipPath))
            {
                bool? place = Place(u.ZipPath, null);
                if (place == null) return true; // started again in a folder of its own, which installs it
                if (place == false) return false;
            }
            declined.Add(u.ZipPath); // installed now, not again by the folder watch
            Install(u, keepZip: true);
            return true;
        }

        /// <summary>Ignition's start in a folder it was moved to: the copy it was moved from (deleted once it closes), what
        /// to install there (a zip or larp's folder from elsewhere) and a build to download there.</summary>
        const char BuildMark = '#';
        public const string MovedArg = "--moved-from", InstallArg = "--install-from", DownloadArg = "--download";
        public string InstallFrom, DownloadRepo;

        /// <summary>The folder has other things in it: install here (true), or in a folder of its own, a new one made here
        /// or one chosen, where Ignition moves to and starts again (null), or not at all (false). <paramref name="source"/>
        /// is the zip or larp's folder to install, which the new start installs; <paramref name="arg"/> is passed on to it.</summary>
        bool? Place(string source, string arg)
        {
            string self = Path.GetFileName(Application.ExecutablePath);
            int r = Dialog.Show(Opacity > 0 ? this : null, L.T("Install here?"),
                L.T("larp's files (bin\\, scripts\\, assets\\, data\\ and more) will go into this folder, which already has other things in it:")
                + "\n\n" + folder + "\n\n"
                + L.F("A folder of its own keeps them together. New folder makes one here, Choose folder lets you pick or make one somewhere else, and then {0} moves there.", self),
                new[] { L.T("Cancel"), L.T("Choose folder…"), L.T("New folder"), L.T("Install here") });
            if (r == 3) return true;
            string target;
            if (r == 2)
            {
                target = Path.Combine(folder, "larp");
                for (int n = 2; Directory.Exists(target) && Directory.EnumerateFileSystemEntries(target).Any(); n++)
                    target = Path.Combine(folder, "larp (" + n + ")");
            }
            else if (r == 1)
            {
                using (var pick = new FolderBrowserDialog { Description = L.T("Choose or make the folder larp goes into."), ShowNewFolderButton = true, SelectedPath = folder })
                {
                    if (pick.ShowDialog(Opacity > 0 ? this : null) != DialogResult.OK || string.IsNullOrEmpty(pick.SelectedPath)) return false;
                    target = pick.SelectedPath;
                }
                if (string.Equals(Path.GetFullPath(target).TrimEnd('\\'), Path.GetFullPath(folder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return true;
            }
            else return false;
            return MoveTo(target, source, arg) ? (bool?)null : false;
        }

        /// <summary>Copies Ignition into <paramref name="target"/> and starts it there (this copy is deleted by it once
        /// this one has closed). A zip next to Ignition goes along; anything else to install is passed on.</summary>
        bool MoveTo(string target, string source, string arg)
        {
            try
            {
                Directory.CreateDirectory(target);
                string exe = Application.ExecutablePath, to = Path.Combine(target, Path.GetFileName(exe));
                File.Copy(exe, to, true);
                string ini = Path.Combine(folder, "launcher.ini"), iniTo = Path.Combine(target, "launcher.ini");
                if (File.Exists(ini) && !File.Exists(iniTo)) File.Copy(ini, iniTo);
                string Quote(string a) => "\"" + a + "\"";
                var args = new System.Collections.Generic.List<string> { Quote(MovedArg + "=" + exe) };
                if (source != null)
                {
                    bool here = File.Exists(source) && string.Equals(Path.GetDirectoryName(Path.GetFullPath(source)), Path.GetFullPath(folder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
                    string dest = Path.Combine(target, Path.GetFileName(source));
                    if (here && !File.Exists(dest)) File.Move(source, dest); else dest = source;
                    args.Add(Quote(InstallArg + "=" + Path.GetFullPath(dest)));
                }
                if (arg != null) args.Add(Quote(arg));
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(to, string.Join(" ", args)) { WorkingDirectory = target, UseShellExecute = false });
            }
            catch (Exception ex)
            {
                Dialog.Show(Opacity > 0 ? this : null, L.T("Install here?"), L.T("Ignition couldn't be moved there:") + "\n\n" + target + "\n\n" + ex.Message);
                return false;
            }
            recheck.Stop();
            BeginInvoke((Action)CloseNow);
            return true;
        }

        /// <summary>Deletes the copy of Ignition this one was moved from (<see cref="MovedArg"/>), once it has closed:
        /// only if it is the same file as this one.</summary>
        public static void DeleteMovedFrom(string old)
        {
            new System.Threading.Thread(() =>
            {
                try
                {
                    string self = Application.ExecutablePath;
                    if (string.Equals(Path.GetFullPath(old), Path.GetFullPath(self), StringComparison.OrdinalIgnoreCase) || !File.Exists(old)) return;
                    if (new FileInfo(old).Length != new FileInfo(self).Length || !File.ReadAllBytes(old).SequenceEqual(File.ReadAllBytes(self))) return;
                    for (int i = 0; i < 40; i++)
                    {
                        try { File.Delete(old); return; }
                        catch { System.Threading.Thread.Sleep(250); } // still running a moment
                    }
                }
                catch { }
            }) { IsBackground = true }.Start();
        }

        /// <summary>Whether the folder holds nothing but the launcher, zips and what the launcher itself writes (and
        /// <paramref name="source"/>, larp's folder to install from).</summary>
        bool FolderIsFree(string source = null)
        {
            string self = Path.GetFileName(Application.ExecutablePath), from = source == null ? null : Path.GetFileName(source.TrimEnd('\\'));
            try
            {
                return Directory.EnumerateFileSystemEntries(folder).Select(Path.GetFileName).All(n =>
                    n.Equals(self, StringComparison.OrdinalIgnoreCase) || n.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                    || from != null && n.Equals(from, StringComparison.OrdinalIgnoreCase)
                    || n.StartsWith(".update", StringComparison.OrdinalIgnoreCase) || n.Equals("assets", StringComparison.OrdinalIgnoreCase)
                    || n.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) || n.Equals("README.md", StringComparison.OrdinalIgnoreCase)
                    || n.Equals("launcher.ini", StringComparison.OrdinalIgnoreCase)
                    || n.Equals("LICENSE", StringComparison.OrdinalIgnoreCase) || n.Equals("LICENSE.txt", StringComparison.OrdinalIgnoreCase));
            }
            catch { return false; }
        }

        /// <summary>Custom: a larp fork, from its GitHub repository or (Is your fork not on GitHub?) its zip.</summary>
        void Custom()
        {
            if (installing || downloading != null) return;
            using (var w = new ForkRepoWindow(folder))
            {
                w.ShowDialog(this);
                if (w.ZipPath != null) InstallZipFile(w.ZipPath);
                else if (w.Repo != null) Download(w.Repo);
            }
        }

        void InstallZipFile(string file)
        {
            if (installing || downloading != null) return;
            bool isFolder = Directory.Exists(file);
            var u = PackageUpdate.ReadChosen(file, folder, out string problem);
            if (u == null) { Waiting(problem); return; }
            if (u.IsFork && Dialog.Show(this, L.T("Install the fork?"), u.Findings(),
                    new[] { L.T("Cancel"), L.T("Install the fork") }) != 1) return;
            if (!FolderIsFree(file) && Place(file, null) != true) return;
            // a zip from elsewhere is left where it is; one dropped next to the launcher goes to the Recycle Bin
            bool here = !isFolder && string.Equals(Path.GetDirectoryName(Path.GetFullPath(file)), Path.GetFullPath(folder).TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
            if (here) declined.Add(file); // installed now, not again by the folder watch
            Install(u, keepZip: !here);
        }

        /// <summary>Downloads larp's newest FULL zip for this PC's graphics card from GitHub, then installs it.</summary>
        /// <paramref name="from"/> is the repository, with the build's name after a # when it was picked by name.
        void Download(string from)
        {
            if (installing || downloading != null) return;
            string[] parts = from.Split(new[] { BuildMark }, 2);
            string repo = parts[0], build = parts.Length > 1 ? parts[1] : null;
            bool fork = !GitHub.KnownLarp(repo);
            // where first: a move to a folder of its own starts Ignition again there, which asks the rest
            if (!FolderIsFree() && Place(null, DownloadArg + "=" + from) != true) return;
            if (!fork && !GitHub.ConfirmCommunityLarp(this, update: false, repo: repo)) return;
            download.Enabled = custom.Enabled = darner.Enabled = false;
            status.ForeColor = Theme.DialogText;
            status.Text = fork ? L.F("Looking up the releases of {0}…", repo) : L.T("Looking up larp's releases…");
            var cts = downloading = new System.Threading.CancellationTokenSource();
            string flavour = GitHub.GpuFlavour();
            GitHub.LarpOffer offer = null;
            Action<double> progress = p => { try { BeginInvoke((Action)(() => { if (offer != null && downloading == cts) status.Text = L.F("Downloading {0}…", offer.Asset.Name) + "  " + (int)(p * 100) + "%"; })); } catch { } };
            System.Threading.Tasks.Task.Run(() =>
            {
                offer = GitHub.FindLarp(GitHub.Releases(repo), flavour, null)
                        ?? throw new InvalidOperationException(fork
                            ? L.F("{0} has no release with a zip to download. Download the fork's zip yourself and choose it with \"Is your fork not on GitHub?\".", repo)
                            : L.F("larp's GitHub page has no Windows {0} build to download.", flavour == "amd" ? "AMD" : "NVIDIA"));
                return GitHub.Download(offer.Asset, progress, cts.Token);
            }).ContinueWith(t =>
            {
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        downloading = null;
                        if (cts.IsCancellationRequested) return; // closed meanwhile
                        if (t.IsFaulted) { Waiting(L.T("The download failed:") + " " + t.Exception.GetBaseException().Message); return; }
                        PackageUpdate u = null;
                        try { u = PackageUpdate.Read(t.Result); } catch { }
                        if (u == null || u.IsPatch) { try { File.Delete(t.Result); } catch { } Waiting(L.T("The download isn't a larp package.")); return; }
                        string file = t.Result;
                        // a fork's build (DelusionFix, dilih): what was found in it first, as for a chosen zip; DelusionFix
                        // leaves libraries larp needs to its own configure.cmd, which this says
                        if (u.IsFork && Dialog.Show(this, L.T("Install the fork?"), u.Findings(), new[] { L.T("Cancel"), L.T("Install the fork") }) != 1)
                        {
                            try { File.Delete(file); } catch { }
                            Waiting();
                            return;
                        }
                        // a fork, or a build of larp other than CNF: its updates come from its repository from now on
                        Action chosen = () =>
                        {
                            var picked = new System.Collections.Generic.Dictionary<string, string>();
                            if (build != null) picked["larp_build_name"] = build;
                            if (!repo.Equals(GitHub.DefaultLarpRepo, StringComparison.OrdinalIgnoreCase)) picked["larp_repo"] = picked["larp_repo_installed"] = repo;
                            if (picked.Count > 0) Package.WriteIni(new Package(folder).LauncherIni, picked);
                        };
                        Install(u, keepZip: true, done: () => { try { File.Delete(file); } catch { } }, installed: chosen);
                    }));
                }
                catch { }
            });
        }

        /// <summary>Downloads darner.exe's newest release from Darner's GitHub into darner\ here and makes Darner the
        /// layer Ignition starts with.</summary>
        void DownloadDarner()
        {
            if (installing || downloading != null) return;
            if (!Darner.Confirm(this, null)) return;
            download.Enabled = custom.Enabled = darner.Enabled = false;
            status.ForeColor = Theme.DialogText;
            status.Text = L.T("Looking up Darner's releases on GitHub…");
            var cts = downloading = new System.Threading.CancellationTokenSource();
            var pkg = new Package(folder);
            Darner.Offer offer = null;
            Action<double> progress = p => { try { BeginInvoke((Action)(() => { if (offer != null && downloading == cts) status.Text = L.F("Downloading {0}…", "Darner " + offer.Tag) + "  " + (int)(p * 100) + "%"; })); } catch { } };
            System.Threading.Tasks.Task.Run(() =>
            {
                offer = Darner.Newest(GitHub.Releases(Darner.Repo)) ?? throw new InvalidOperationException(L.T("Darner's GitHub page has no darner.exe to download."));
                Darner.Install(pkg, offer, progress, cts.Token);
                // Ignition starts with Darner from now on (also once larp is put here)
                try { Package.WriteIni(pkg.LauncherIni, new System.Collections.Generic.Dictionary<string, string> { ["layer"] = "darner" }); }
                catch { } // without the line, Ignition still starts with Darner while larp isn't here
            }).ContinueWith(t =>
            {
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        downloading = null;
                        if (cts.IsCancellationRequested) return; // closed meanwhile
                        if (t.IsFaulted) { Waiting(L.T("The download failed:") + " " + t.Exception.GetBaseException().Message); return; }
                        Installed = true;
                        status.Text = L.F("Installed {0}.", "Darner " + offer.Tag);
                        CloseNow();
                    }));
                }
                catch { }
            });
        }

        void Install(PackageUpdate u, bool keepZip, Action done = null, Action installed = null)
        {
            installing = true;
            download.Enabled = custom.Enabled = close.Enabled = darner.Enabled = false;
            u.KeepZip = keepZip;
            u.KeepLauncher = true; // this launcher stays, even if the zip brings one of its own
            string which = PackageUpdate.Describe(u.BuildLine);
            body.Text = L.F("Installing larp{0} from {1} into:", which != null ? " " + which : "", Path.GetFileName(u.ZipPath)) + "\n\n" + folder;
            status.ForeColor = Theme.DialogText;
            status.Text = L.T("Starting…");
            Action<string> say = text => { try { BeginInvoke((Action)(() => status.Text = text)); } catch { } };
            var pkg = new Package(folder);
            System.Threading.Tasks.Task.Run(() => u.Apply(pkg, say)).ContinueWith(t => BeginInvoke((Action)(() =>
            {
                installing = false;
                try { done?.Invoke(); } catch { }
                if (t.IsFaulted)
                {
                    var ex = t.Exception.GetBaseException();
                    Waiting(L.T("The install failed; nothing was left behind.") + " " + ex.Message);
                    return;
                }
                try { installed?.Invoke(); } catch { }
                Installed = true;
                status.Text = L.T("Installed.");
                if (t.Result.DlssError != null) Dialog.Show(this, "DLSS", L.T("Ignition installed larp but couldn't download NVIDIA's DLSS files. Install this build again to get them.") + "\n\n" + t.Result.DlssError);
                CloseNow();
            })));
        }

        void CloseNow()
        {
            if (installing || closing) return;
            closing = true;
            recheck.Stop();
            downloading?.Cancel();
            Anim.FadeForm(this, 0, 110, Close);
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (installing && e.CloseReason == CloseReason.UserClosing) e.Cancel = true; // let the install finish (or roll back)
            base.OnFormClosing(e);
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            if (keyData == Keys.Escape) { CloseNow(); return true; }
            return base.ProcessDialogKey(keyData);
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ClassStyle |= 0x20000; return cp; } // CS_DROPSHADOW
        }

        void Drag(Control c)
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

        protected override void Dispose(bool disposing)
        {
            if (disposing) { watch?.Dispose(); recheck.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
