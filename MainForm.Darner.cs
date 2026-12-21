// Darner in the window: Settings > Translation layer (larp or Darner), the Darner section (its folder, its logs,
// NVIDIA's and AMD's files), installing and updating darner.exe from GitHub, and the choices Ignition shares with
// Darner's F1 menu.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Ignition
{
    sealed partial class MainForm
    {
        // ---------------------------------------------------------------- Settings > Translation layer

        PillRadio layerLarp, layerDarner, layerCustom;
        Label layerNote;
        bool layerPillsSetting;
        string chosenLayer;     // launcher.ini's layer: the one Ignition starts with next (pkg.Layer until changed)
        string layerInstalling; // the layer being downloaded to switch to it, or null
        bool customChosen;      // Custom is the pill picked: a larp fork (from another repository or a zip), or one being chosen
        Panel customPanel;      // Custom's slide-down: the fork's GitHub repository, or its zip
        Control customBody;
        bool customSliding;

        void AddLayerSection(Action<Control> add)
        {
            chosenLayer = pkg.Layer;
            customChosen = chosenLayer != "darner" && CustomLarpInstalled;
            add(SectionLabel(L.T("TRANSLATION LAYER")));
            // larp is a dropdown of its builds, sorted and tagged by the cards they are made for (GitHub.Builds); then Darner, then Custom
            layerLarp = new PillRadio(LarpPillText());
            layerDarner = new PillRadio("Darner");
            layerCustom = new PillRadio(L.T("Custom"));
            RevertLayerPills();
            layerLarp.Click += (s, e) =>
            {
                if (!layerLarp.Enabled) return;
                int now = LarpBuild;
                ChoiceList.ShowUnder(layerLarp, GitHub.Builds.Select(b => b.Label).ToArray(), customChosen || darner ? -1 : now,
                                     i => { if (i < 0) RevertLayerPills(); else PickBuild(i); }, maxRows: 6, tags: i => GitHub.Builds[i].Cards);
            };
            layerDarner.CheckedChanged += (s, e) => { if (layerDarner.Checked && !layerPillsSetting) { ShowCustomPanel(false); PickLayer("darner"); } };
            layerCustom.CheckedChanged += (s, e) => { if (layerCustom.Checked && !layerPillsSetting) PickLarpOrCustom(custom: true); };
            add(SegmentRowOf(3, new[] { layerLarp, layerDarner, layerCustom }));
            add(BuildCustomPanel());
            layerNote = Note("");
            add(layerNote);
            UpdateLayerNote();
        }

        /// <summary>The larp pill's words: the build larp comes from ("larp [CNF]"), with the dropdown's arrow.</summary>
        string LarpPillText() => GitHub.Builds[Math.Max(0, LarpBuild)].Label + "  \u25BE";

        /// <summary>Which of GitHub.Builds larp comes from, or -1 (a Custom fork).</summary>
        int LarpBuild => GitHub.BuildIndex(LarpRepo, Package.ReadIni(pkg.LauncherIni).TryGetValue("larp_build_name", out string name) ? name.Trim() : null);

        /// <summary>Whether the larp here is a fork chosen in Custom: from a repository that isn't one of the builds
        /// offered by name, or installed from a fork's zip or folder.</summary>
        bool CustomLarpInstalled =>
            !GitHub.KnownLarp(LarpRepo)
            || PackageUpdate.ForkName(pkg.BuildInfo()) != null && LarpRepo.Equals(GitHub.DefaultLarpRepo, StringComparison.OrdinalIgnoreCase);

        /// <summary>The pills as launcher.ini has it (after a switch was cancelled or failed).</summary>
        void RevertLayerPills()
        {
            if (layerLarp == null) return;
            layerPillsSetting = true;
            try { (chosenLayer == "darner" ? layerDarner : customChosen ? layerCustom : layerLarp).Checked = true; }
            finally { layerPillsSetting = false; }
            layerLarp.Text = LarpPillText();
            layerLarp.Invalidate();
        }

        /// <summary>Custom picked: its panel slides down (nothing changes until a repository, zip or folder is given there).</summary>
        void PickLarpOrCustom(bool custom)
        {
            if (!custom) { PickBuild(0); return; }
            customChosen = true;
            ShowCustomPanel(true);
        }

        /// <summary>A build of larp picked in the larp dropdown: its releases become larp's downloads and updates, and
        /// its newest is offered at once (with Darner: installed, then Ignition starts again with it). The build that is
        /// here already, picked again, changes nothing (from Darner: Ignition starts with it again).</summary>
        void PickBuild(int i)
        {
            string repo = GitHub.Builds[i].Repo;
            bool here = !CustomLarpInstalled && LarpRepo.Equals(repo, StringComparison.OrdinalIgnoreCase) && File.Exists(pkg.LarpExe);
            // CNF and LarpCity are the same downloads: picking the other one only changes the name
            void Remember()
            {
                try { Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string> { ["larp_build_name"] = GitHub.Builds[i].Label }); }
                catch (Exception ex) { Log("launcher.ini: " + ex.Message); }
            }
            if (here && !darner && chosenLayer != "darner") { Remember(); ShowCustomPanel(false); customChosen = false; RevertLayerPills(); return; }
            if (game != null || updating || layerInstalling != null)
            {
                RevertLayerPills();
                SetStatus(game != null ? L.T("Stop the game first, then pick the translation layer.") : L.T("Ignition is installing an update. Pick the translation layer when it's done."), Theme.PictureWarn);
                return;
            }
            Remember();
            ShowCustomPanel(false);
            customChosen = false;
            if (here) { RevertLayerPills(); PickLayer("larp"); return; } // from Darner, back to the larp that is here
            if (!darner && chosenLayer != "darner" && Unshelve(repo)) { RevertLayerPills(); return; }
            SetLarpRepo(repo, lookUp: true, custom: false);
            RevertLayerPills();
        }

        /// <summary>A build picked that is on the shelf comes back at once: the one here goes onto the shelf in its place,
        /// and the mods, VISE and ReShade come along as an update brings them. Then GitHub is asked whether it has a newer
        /// release. False when nothing is shelved for it, or the larp here came from a zip or folder (the shelf can't tell
        /// that one apart); then it downloads as before.</summary>
        bool Unshelve(string repo)
        {
            if (pkg.IsDarner || !Shelf.Has(pkg.Root, repo) || !File.Exists(pkg.LarpExe)) return false;
            var ini = Package.ReadIni(pkg.LauncherIni);
            string hereRepo = ini.TryGetValue("larp_repo_installed", out string hr) ? hr : GitHub.DefaultLarpRepo;
            string hereTag = ini.TryGetValue("larp_tag_installed", out string ht) ? ht : "";
            if (hereTag.Length == 0 || hereRepo.Equals(repo, StringComparison.OrdinalIgnoreCase)) return false;
            string shelf = Shelf.Dir(pkg.Root, repo), from = Path.Combine(shelf, "bin"), tag = Shelf.Tag(pkg.Root, repo);
            string parked = Path.Combine(pkg.Root, ".shelf-swap");
            try
            {
                Vise.CarryOver(pkg.Bin, from);
                new ModInstaller(pkg.Larp, () => null).CarryOver(from);
                ReShade.CarryOver(pkg.Bin, from);
                if (Directory.Exists(parked)) Directory.Delete(parked, true);
                Directory.Move(pkg.Bin, parked);
                try { Directory.Move(from, pkg.Bin); }
                catch { Directory.Move(parked, pkg.Bin); throw; }
            }
            catch (Exception ex) { Log("switch from the shelf: " + ex.Message); return false; }
            try { Directory.Delete(shelf, true); } catch { }
            try { Shelf.Put(pkg.Root, hereRepo, hereTag, parked); }
            catch (Exception ex)
            {
                Log("the build switched from couldn't go onto the shelf: " + ex.Message);
                try { Directory.Delete(parked, true); } catch { }
            }
            try
            {
                Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string>
                    { ["larp_repo_installed"] = repo, ["larp_tag_installed"] = tag, ["larp_pin"] = "" });
            }
            catch (Exception ex) { Log("launcher.ini: " + ex.Message); }
            SetLarpRepo(repo, lookUp: false, custom: false);
            string info = pkg.BuildInfo();
            Log("switched to " + repo + " " + tag + " from the shelf; " + hereRepo + " " + hereTag + " went onto it");
            if (buildNote != null) buildNote.Text = BuildText(info);
            try { LoadSettings(); } catch { }
            UpdateVersionNote();
            SetStatus(L.F("Switched to {0}. Ignition keeps the other build for a quick switch back.", PackageUpdate.Describe(info) ?? GitHub.Builds[Math.Max(0, LarpBuild)].Label), Theme.Good);
            StartGitHubCheck(false);
            return true;
        }

        /// <summary>Opens or closes Custom's panel, sliding (at once while the page is being built).</summary>
        void ShowCustomPanel(bool open)
        {
            if (customPanel == null) return;
            if (!open && !customPanel.Visible) return;
            if (open && !customPanel.Visible)
            {
                // shown at no height first, so the layout gives it its width and the text in it wraps as it will
                customPanel.Height = 0;
                customPanel.Visible = true;
                customPanel.Parent?.PerformLayout();
                customPanel.PerformLayout();
            }
            int to = open ? customBody.Height : 0; // docked at the top, it is as tall as its text at this width
            if (!customPanel.IsHandleCreated)
            {
                customPanel.Height = to;
                customPanel.Visible = open;
                return;
            }
            customSliding = true;
            int from = customPanel.Height;
            double start = Anim.Now;
            Anim.Run(() =>
            {
                if (customPanel.IsDisposed) { customSliding = false; return false; }
                float t = (float)((Anim.Now - start) / 220);
                customPanel.Height = from + (int)Math.Round((to - from) * Anim.Ease(t));
                if (t < 1) return true;
                customPanel.Height = open ? customBody.Height : 0; // the text as it wrapped in the end
                if (!open) customPanel.Visible = false;
                customSliding = false;
                return false;
            });
        }

        Control BuildCustomPanel()
        {
            customPanel = new Panel { Dock = DockStyle.Top, Height = 0, Visible = false, Margin = new Padding(0), BackColor = Theme.Dialog };
            var body = new TableLayoutPanel { ColumnCount = 1, Dock = DockStyle.Top, AutoSize = true, Margin = new Padding(0), BackColor = Theme.Dialog };
            body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            void Add(Control c) { body.RowStyles.Add(new RowStyle(SizeType.AutoSize)); body.Controls.Add(c); }
            AddLarpSourceSection(Add);
            // the fork from a zip, or from the folder it was unzipped into
            var links = new FlowLayoutPanel { AutoSize = true, WrapContents = true, Margin = new Padding(S(1), S(2), 0, S(10)), BackColor = Theme.Dialog };
            LinkLabel Link(string text, bool folder)
            {
                var l = new LinkLabel
                {
                    Text = text, AutoSize = true, Font = Theme.Body, UseMnemonic = false, Margin = new Padding(0, 0, S(18), 0),
                    LinkColor = Theme.Link, ActiveLinkColor = Theme.LinkHover, VisitedLinkColor = Theme.Link, LinkBehavior = LinkBehavior.HoverUnderline,
                };
                l.LinkClicked += (s, e) => ChooseFork(folder);
                links.Controls.Add(l);
                return l;
            }
            Link(L.T("Is your fork not on GitHub? Choose a zip"), false);
            Link(L.T("Choose a folder"), true);
            Add(links);
            customBody = body;
            customPanel.Controls.Add(body);
            // the open panel follows the text in it (a note that changes, a narrower window)
            body.SizeChanged += (s, e) => { if (customPanel.Visible && !customSliding) customPanel.Height = body.Height; };
            customPanel.HandleCreated += (s, e) => { if (customChosen) ShowCustomPanel(true); };
            if (customChosen) customPanel.Visible = true;
            return customPanel;
        }

        /// <summary>"Is your fork not on GitHub? Choose a zip" (or "Choose a folder"): the fork installed from its zip or
        /// folder as a larp zip is, the zip or folder kept where it is. With Darner, Ignition starts again with larp
        /// once it is in.</summary>
        void ChooseFork(bool folder)
        {
            if (game != null || updating || layerInstalling != null)
            {
                SetStatus(game != null ? L.T("Stop the game first, then pick the translation layer.") : L.T("Ignition is installing an update. Pick the translation layer when it's done."), Theme.PictureWarn);
                return;
            }
            string file = ForkZipWindow.Pick(this, folder);
            if (file == null) return;
            Cursor = Cursors.WaitCursor;
            var u = PackageUpdate.ReadChosen(file, pkg.Root, out string problem);
            Cursor = Cursors.Default;
            if (u == null) { RepoProblem(problem); return; }
            string name = Path.GetFileName(file.TrimEnd('\\'));
            string which = PackageUpdate.Describe(u.BuildLine) ?? name;
            string mine = PackageUpdate.Describe(pkg.BuildInfo()) ?? (File.Exists(pkg.LarpExe) ? L.T("unknown") : L.T("none"));
            string body = (u.IsFolder ? L.F("Yours: {0}\nIn the folder: {1}", mine, which) : L.F("Yours: {0}\nIn the zip: {1}", mine, which)) + "\n\n"
                        + u.Findings(pkg) + "\n\n"
                        + (u.IsFolder ? L.T("Ignition keeps your saves, settings, options and game folder, and it leaves the folder where it is.")
                                      : L.T("Ignition keeps your saves, settings, options and game folder, and it leaves the zip where it is."))
                        + (u.IsFork ? "\n\n" + L.T("Ignition starts the fork with its own options (options.ini and bin\\extra-env.txt). Your saves and settings stay in Ignition's data folder. If the fork kept saves somewhere else, bring them over with Saves > Transfer saves. Ignition doesn't offer larp updates while a fork is installed, but Check now in Settings still finds them.") : "");
            if (Dialog.Show(this, L.T("Install the fork"), body, new[] { L.T("Cancel"), L.T("Install the fork") }) != 1) return;
            // a fork from a zip: no repository of its own, so larp's updates are left as they were
            try { Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string> { ["larp_repo"] = GitHub.DefaultLarpRepo, ["larp_repo_installed"] = GitHub.DefaultLarpRepo }); }
            catch (Exception ex) { Log("launcher.ini: " + ex.Message); }
            if (repoBox != null) repoBox.Text = GitHub.DefaultLarpRepo;
            UpdateRepoNote();
            u.KeepZip = true;
            if (darner) layerInstalling = "larp";
            customChosen = true;
            ApplyUpdate(u);
        }

        void RepoProblem(string text)
        {
            if (repoNote == null) { SetStatus(text, Theme.Bad); return; }
            repoNote.Text = text;
            repoNote.ForeColor = Theme.Bad;
        }

        void UpdateLayerNote()
        {
            if (layerNote == null) return;
            if (chosenLayer != pkg.Layer)
                layerNote.Text = L.F("Ignition starts with {0} the next time it opens.", chosenLayer == "darner" ? "Darner" : "larp");
            else if (darner)
                layerNote.Text = L.F("The game starts with {0}, from Darner's GitHub releases ({1}). Darner keeps its settings, saves and shader cache in its own folder ({2}) instead of this one. If you pick larp, Ignition restarts with larp.",
                                     Darner.Describe(pkg), Darner.Repo, Darner.Shown(Darner.Home()));
            else
                layerNote.Text = L.F("The game starts with larp. Darner is another translation layer, made by different authors. If you pick it, Ignition downloads darner.exe from Darner's GitHub releases ({0}) if it isn't here yet, then restarts with it. Your larp stays as it is.",
                                     Darner.Repo);
        }

        void PickLayer(string target)
        {
            if (target == chosenLayer) return;
            if (game != null || updating || layerInstalling != null)
            {
                RevertLayerPills();
                SetStatus(game != null ? L.T("Stop the game first, then pick the translation layer.") : L.T("Ignition is installing an update. Pick the translation layer when it's done."), Theme.PictureWarn);
                return;
            }
            if (target == "darner" && !File.Exists(pkg.DarnerExe))
            {
                if (!ConfirmDarnerDownload(null)) { RevertLayerPills(); return; }
                layerInstalling = "darner";
                InstallDarner(null, update: false);
                return;
            }
            if (target == "larp" && !File.Exists(pkg.LarpExe))
            {
                if (Dialog.Show(this, L.T("Download larp?"),
                        L.T("larp isn't in this folder yet. Ignition downloads it from larp's releases, installs it here and restarts with it. Darner stays as it is."),
                        new[] { L.T("Cancel"), L.T("Download larp") }) != 1) { RevertLayerPills(); return; }
                layerInstalling = "larp";
                DownloadLarpForLayer();
                return;
            }
            SetLayer(target);
        }

        /// <summary>Saves the layer Ignition starts with and (<paramref name="ask"/>) offers to start again with it.
        /// False when it couldn't be saved.</summary>
        bool SetLayer(string target, bool ask = true)
        {
            try { Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string> { ["layer"] = target }); }
            catch (Exception ex)
            {
                Log("launcher.ini: " + ex.Message);
                SetStatus(ex.Message, Theme.Bad);
                RevertLayerPills();
                return false;
            }
            chosenLayer = target;
            RevertLayerPills();
            UpdateLayerNote();
            if (target == pkg.Layer) { SetStatus(L.F("Ignition stays with {0}.", LayerName), Theme.Good); return false; }
            if (ask) BeginInvoke(new Action(() => { if (!IsDisposed) Restart(); })); // the settings of the layer picked show at once
            return true;
        }

        /// <summary>A download meant to switch the layer ended: switched if it got in, else the pills go back. Returns
        /// whether the layer was switched (to start Ignition again with it).</summary>
        bool LayerInstallEnded(bool installed, bool ask = true)
        {
            string target = layerInstalling;
            layerInstalling = null;
            if (target == null) return false;
            bool there = target == "darner" ? File.Exists(pkg.DarnerExe) : File.Exists(pkg.LarpExe);
            if (installed && there) return SetLayer(target, ask);
            RevertLayerPills();
            return false;
        }

        /// <summary>larp's newest release for this PC (as Settings > larp build picks it), then the usual larp update,
        /// which installs it here as a whole.</summary>
        void DownloadLarpForLayer()
        {
            string flavour = GitHub.Flavour(LarpBuildChoice), repo = LarpRepo;
            SetStatus(L.T("Looking up larp's releases…"), Color.FromArgb(220, 220, 220));
            Task.Run(() => GitHub.FindLarp(GitHub.Releases(repo), flavour, null)).ContinueWith(t =>
            {
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (t.IsFaulted || t.Result == null)
                        {
                            string why = t.IsFaulted ? t.Exception.GetBaseException().Message : L.F("larp's GitHub page has no Windows {0} build to download.", flavour == "amd" ? "AMD" : "NVIDIA");
                            Log("larp download: " + why);
                            SetStatus(L.T("The download failed; nothing was changed."), Theme.Bad);
                            Dialog.Show(this, L.T("Download failed"), L.T("Nothing was changed.") + "\n\n" + why);
                            LayerInstallEnded(false);
                            return;
                        }
                        t.Result.Repo = repo;
                        if (!UpdateLarp(t.Result)) LayerInstallEnded(false);
                    }));
                }
                catch { }
            });
        }

        // ---------------------------------------------------------------- installing and updating darner.exe

        Darner.Offer darnerOffer, lastDarnerOffer;

        /// <summary>Asks before darner.exe is downloaded the first time.</summary>
        bool ConfirmDarnerDownload(Darner.Offer o) => Darner.Confirm(this, o);

        /// <summary>Play with no darner.exe: offers to get it.</summary>
        void OfferDarnerInstall(bool missing)
        {
            if (updating) return;
            if (!ConfirmDarnerDownload(null)) return;
            InstallDarner(null, update: false);
        }

        /// <summary>Downloads darner.exe (<paramref name="o"/>, or the newest release) into darner\. An update backs up
        /// the saves first. darner.exe can't be replaced while it runs, so not while the game does.</summary>
        void InstallDarner(Darner.Offer o, bool update)
        {
            if (updating) return;
            if (game != null)
            {
                SetStatus(L.T("Stop the game first, because Ignition can't replace darner.exe while it runs."), Theme.Bad);
                LayerInstallEnded(false);
                return;
            }
            updating = true;
            UpdatePresence();
            playButton.Enabled = false;
            consoleBox.Enabled = false;
            var grey = Color.FromArgb(220, 220, 220);
            SetStatus(L.T("Looking up Darner's releases on GitHub…"), grey);
            Darner.Offer offer = o;
            Action<string> say = text => { try { BeginInvoke((Action)(() => SetStatus(text, grey))); } catch { } };
            Action<double> progress = p => say(L.F("Downloading {0}…", "Darner " + offer.Tag) + "  " + (int)(p * 100) + "%");
            Task.Run(() =>
            {
                if (offer == null)
                    offer = Darner.Newest(GitHub.Releases(Darner.Repo)) ?? throw new InvalidOperationException(L.T("Darner's GitHub page has no darner.exe to download."));
                if (update && darner)
                {
                    // an update never touches the saves (they are in Darner's own folder), but a copy costs little
                    say(L.T("Backing up your saves…"));
                    try { Tools.BackupSaves(pkg); }
                    catch (Exception ex) { throw new IOException(L.T("Ignition couldn't back up your saves, so it didn't start the update.") + " " + ex.Message, ex); }
                }
                say(L.F("Downloading {0}…", "Darner " + offer.Tag));
                Darner.Install(pkg, offer, progress, System.Threading.CancellationToken.None);
                return offer;
            }).ContinueWith(t =>
            {
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        updating = false;
                        UpdatePresence();
                        playButton.Enabled = true;
                        consoleBox.Enabled = game == null;
                        UpdateBackupNote();
                        if (t.IsFaulted)
                        {
                            var ex = t.Exception.GetBaseException();
                            Log("Darner install failed: " + ex);
                            SetStatus(L.T("Darner wasn't installed, and nothing changed."), Theme.Bad);
                            Dialog.Show(this, L.T("Darner wasn't installed"), L.T("Nothing was changed.") + "\n\n" + ex.Message
                                + (ex is IOException || ex is UnauthorizedAccessException ? "\n\n" + L.T("darner.exe may be open in another program.") : ""));
                            LayerInstallEnded(false);
                            return;
                        }
                        lastDarnerOffer = null;
                        if (darner && buildNote != null) buildNote.Text = Darner.Describe(pkg);
                        UpdateLayerNote();
                        UpdateShellState();
                        SetStatus(L.F("Installed {0}.", Darner.Describe(pkg)), Theme.Good);
                        LayerInstallEnded(true);
                    }));
                }
                catch { }
            });
        }

        /// <summary>For the GitHub check (off the UI thread): the newest Darner release when it is newer than the one
        /// installed (or the installed one's version is unknown), else null. Nothing while darner.exe isn't here.</summary>
        Darner.Offer FindDarnerUpdate(bool fresh)
        {
            if (!File.Exists(pkg.DarnerExe)) return null;
            var newest = Darner.Newest(GitHub.Releases(Darner.Repo, fresh));
            if (newest == null) return null;
            string mine = Darner.InstalledTag(pkg);
            return mine == null || newest.Version > Darner.TagVersion(mine) ? newest : null;
        }

        /// <summary>Asks about a new Darner the GitHub check found.</summary>
        void OfferDarnerUpdate(Darner.Offer o)
        {
            string mine = Darner.InstalledTag(pkg) ?? L.T("unknown");
            string notes = Tools.PlainNotes(o.Release.Body);
            string mb = o.Asset.Size > 0 ? " (" + Math.Max(1, (int)Math.Round(o.Asset.Size / 1048576.0)) + " MB)" : "";
            int a = Dialog.Show(this, L.F("Darner {0} is out", o.Tag),
                L.F("Yours: {0}\nNew: {1}, released {2}", mine, o.Tag, o.Release.Published.ToLocalTime().ToString("d MMM yyyy", L.Culture))
                + (notes != null ? "\n\n" + L.T("What's new:") + "\n" + notes : "")
                + "\n\n" + L.F("Ignition downloads darner.exe{0} from Darner's GitHub releases ({1}) and replaces yours with it. It backs up your saves first and keeps Darner's settings and your game folder. The first start of a new Darner prepares every shader before the game opens, which takes a while.", mb, Darner.Repo),
                new[] { L.T("Skip this version"), L.T("Not now"), L.T("Download and update") }, primary: 2, cancel: 1);
            if (a == 0) RememberSkip("skip_darner", o.Version);
            if (a == 2) InstallDarner(o, update: true);
        }

        // ---------------------------------------------------------------- Settings > Darner

        bool darnerToolRunning;

        void AddDarnerSection(Action<Control> add)
        {
            add(SectionLabel(L.T("DARNER")));
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), Dock = DockStyle.Top };
            var folder = Pill(L.T("OPEN DARNER'S FOLDER"));
            folder.Click += (s, e) => OpenFolder(Darner.Home());
            var zip = Pill(L.T("ZIP LOGS"));
            zip.Margin = new Padding(S(12), 0, 0, 0);
            zip.Click += (s, e) => RunDarnerTool("zip-logs", L.T("Zipping Darner's logs…"), L.T("Ignition zipped Darner's logs. File Explorer shows the zip so you can attach it to a bug report."));
            row.Controls.Add(folder);
            row.Controls.Add(zip);
            add(row);
            add(Note(L.T("Darner's picture settings are in Settings > Graphics, and its F1 menu in the game has all of them. Zip logs packs Darner's newest logs for a bug report.")));

            var files = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, S(6), 0, 0), Dock = DockStyle.Top };
            bool nvidia = Tools.Gpus().Any(g => g.Vendor == "nvidia");
            if (nvidia)
            {
                var dlss = Pill(L.T("GET DLSS FILES"));
                dlss.Click += (s, e) =>
                {
                    if (Dialog.Show(this, L.T("Get NVIDIA's DLSS files?"),
                            L.T("Darner downloads NVIDIA's DLSS and frame generation files (about 70 MB) from NVIDIA's own GitHub page (github.com/NVIDIA-RTX/Streamline). NVIDIA owns and licenses them. They aren't part of Darner or Ignition."),
                            new[] { L.T("Cancel"), L.T("Download") }) == 1)
                        RunDarnerTool("get-dlss", L.T("Getting NVIDIA's DLSS files…"), L.T("NVIDIA's DLSS files are in. Turn DLSS on in F1 in the game."));
                };
                files.Controls.Add(dlss);
            }
            var fsr = Pill(L.T("GET FSR FILES"));
            if (nvidia) fsr.Margin = new Padding(S(12), 0, 0, 0);
            fsr.Click += (s, e) =>
            {
                if (Dialog.Show(this, L.T("Get AMD's FSR 3 files?"),
                        L.T("Darner downloads AMD's FSR 3 frame generation files (about 85 MB) from AMD's own GitHub page (github.com/GPUOpen-LibrariesAndSDKs/FidelityFX-SDK). AMD owns and licenses them. They aren't part of Darner or Ignition."),
                        new[] { L.T("Cancel"), L.T("Download") }) == 1)
                    RunDarnerTool("get-fsr", L.T("Getting AMD's FSR 3 files…"), L.T("AMD's FSR 3 files are in. Pick FSR 3 frame generation in F1 in the game."));
            };
            files.Controls.Add(fsr);
            add(files);
            add(Note(L.T("When Ignition starts Darner, Darner doesn't stop to ask about these downloads, so the game runs without them until you get them here. Turning DLSS on in F1 also downloads NVIDIA's files at the next start.")));
        }

        /// <summary>Runs one of darner.exe's own commands, its output into the Log tab.</summary>
        void RunDarnerTool(string command, string busy, string done, Action after = null)
        {
            if (darnerToolRunning || updating) return;
            if (!File.Exists(pkg.DarnerExe)) { OfferDarnerInstall(missing: true); return; }
            if (game != null && command != "zip-logs") { SetStatus(L.T("Stop the game first, because Darner's files are in use while it runs."), Theme.PictureWarn); return; }
            var psi = new ProcessStartInfo(pkg.DarnerExe, command)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                WorkingDirectory = pkg.DarnerDir,
            };
            foreach (string k in new[] { "DARNER_MENU_PLAY", "DARNER_MENU_EXE", "DARNER_MENU_CWD", "DARNER_MENU_ARGS", "DARNER_RELAUNCHED_FROM" })
                psi.EnvironmentVariables.Remove(k);
            AccountData(psi);
            darnerToolRunning = true;
            SetStatus(busy, Color.FromArgb(220, 220, 220));
            pending.Enqueue("darner.exe " + command);
            Task.Run(() =>
            {
                using (var p = new Process { StartInfo = psi })
                {
                    p.OutputDataReceived += (s, e) => { if (e.Data != null) pending.Enqueue(e.Data); };
                    p.ErrorDataReceived += (s, e) => { if (e.Data != null) pending.Enqueue(e.Data); };
                    p.Start();
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(15 * 60 * 1000)) { try { p.Kill(); } catch { } return -1; }
                    p.WaitForExit(); // the output to its end
                    return p.ExitCode;
                }
            }).ContinueWith(t =>
            {
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        darnerToolRunning = false;
                        try { after?.Invoke(); } catch { }
                        if (t.IsFaulted) { pending.Enqueue("darner.exe " + command + ": " + t.Exception.GetBaseException().Message); SetStatus(L.T("Darner couldn't be started. See the Log tab."), Theme.Bad); return; }
                        if (t.Result == 0) SetStatus(done, Theme.Good);
                        else SetStatus(L.F("darner.exe {0} ended with code {1}. The Log tab has what it said.", command, t.Result), Theme.Bad);
                    }));
                }
                catch { }
            });
        }

        // ---------------------------------------------------------------- Darner's settings (its F1 rows) in Settings

        sealed class DarnerRowView
        {
            public DarnerSettings.Setting Row;
            public TableLayoutPanel Line;
            public IChoice Choice;
            public List<string> Values; // the row's values, and its own value from the file if F1 doesn't list it
        }

        readonly List<DarnerRowView> darnerRows = new List<DarnerRowView>();
        bool darnerRowsLoading;
        Label darnerPresetNote;

        /// <summary>The rows of one of F1's pages (DarnerSettings.Rows), each a line as the game's graphics options are.</summary>
        void AddDarnerRows(Action<Control> add, string section)
        {
            foreach (var r in DarnerSettings.Rows.Where(x => x.Section == section))
            {
                var v = new DarnerRowView { Row = r, Values = r.Values.Select(x => x.Value).ToList() };
                v.Line = OptionRow(L.Sentence(L.T(r.Caption)), (Control)MakeDarnerChoice(v));
                darnerRows.Add(v);
                add(v.Line);
                if (r.Key == DarnerSettings.Preset)
                {
                    darnerPresetNote = Note("");
                    add(darnerPresetNote);
                }
            }
        }

        IChoice MakeDarnerChoice(DarnerRowView v)
        {
            var names = v.Values.Select(x =>
            {
                int i = Array.FindIndex(v.Row.Values, y => y.Value == x);
                return i >= 0 ? L.T(v.Row.Values[i].Name) : x.Length == 0 ? L.T("Not set") : x;
            }).ToArray();
            IChoice c = v.Row.Picker ? (IChoice)new Picker(names) : new Segments(names);
            c.Changed += (s, e) => { if (!darnerRowsLoading && c.Index >= 0 && c.Index < v.Values.Count) ChangeDarnerRow(v, v.Values[c.Index]); };
            v.Choice = c;
            return c;
        }

        /// <summary>Shows what Darner's settings file says: each row's value (one F1 doesn't list gets a choice of its
        /// own), the rows of the console in use, the preset's note.</summary>
        void ReloadDarnerRows()
        {
            if (darnerRows.Count == 0) return;
            Dictionary<string, string> f;
            try { f = Darner.ReadSettings(); }
            catch (Exception ex) { Log("Darner's settings file: " + ex.Message); return; }
            bool s = DarnerSettings.SeriesS(f);
            darnerRowsLoading = true;
            try
            {
                foreach (var v in darnerRows)
                {
                    string cur = DarnerSettings.Current(v.Row, f);
                    if (!v.Values.Contains(cur))
                    {
                        // set by hand (or by a newer Darner): kept as a choice, so it isn't changed unseen
                        v.Values = v.Row.Values.Select(x => x.Value).Concat(new[] { cur }).ToList();
                        var old = (Control)v.Choice;
                        var fresh = (Control)MakeDarnerChoice(v);
                        fresh.Dock = old.Dock; fresh.Margin = old.Margin;
                        v.Line.Controls.Remove(old);
                        old.Dispose();
                        v.Line.Controls.Add(fresh, 1, 0);
                    }
                    v.Choice.Index = v.Values.IndexOf(cur);
                    v.Line.Visible = v.Row.Console == null || (v.Row.Console == "s") == s;
                }
                if (darnerPresetNote != null)
                {
                    string preset = DarnerSettings.PresetOf(f);
                    darnerPresetNote.Text = preset == "ultra"
                        ? L.T("Ultra performance plays as a Series S at 960×540. It also turns off ray tracing, the water light, the light, reflection and fog estimates, repainted textures and the gray shadow lift, whatever the rows below say. It keeps video memory under 6 GB.")
                        : L.T("A preset sets the console, resolution, DLSS, ray tracing, light and texture rows all at once, from Ultra performance (most frames) to Max (best picture). If you change one of those rows yourself, the preset becomes Custom.");
                }
            }
            finally { darnerRowsLoading = false; }
        }

        /// <summary>A row changed here: written into Darner's settings file as F1 writes it (a preset sets its rows, a row
        /// of a preset makes it Custom, Series S keeps its size and DLSS's mode together), then everything read back.</summary>
        void ChangeDarnerRow(DarnerRowView v, string value)
        {
            string note;
            try
            {
                SyncDarnerChoices(write: true); // the console, frame rate and intro changed here first, so none is lost
                var f = Darner.ReadSettings();
                var set = DarnerSettings.Change(v.Row, value, f, out note);
                Darner.WriteSettings(set);
                Log("Darner's settings: " + string.Join(", ", set.Select(kv => kv.Key + "=" + kv.Value)));
            }
            catch (Exception ex)
            {
                Log("Darner's settings file: " + ex.Message);
                SetStatus(L.T("Darner's settings file couldn't be written.") + " " + ex.Message, Theme.Bad);
                ReloadDarnerSettings();
                return;
            }
            ReloadDarnerSettings();
            if (note != null) SetStatus(L.T(note), Theme.PictureWarn);
            else SetStatus(game != null ? L.T("Saved. The game uses it the next time it starts.") : L.T("Saved."), Theme.Good);
            NoteGameRestart();
        }

        /// <summary>Everything Ignition shows of Darner's settings, read again from its file.</summary>
        void ReloadDarnerSettings()
        {
            try { SyncDarnerChoices(write: false); }
            catch (Exception ex) { Log("Darner's settings file: " + ex.Message); }
        }

        /// <summary>Settings > Graphics with Darner: its picture, frame generation, light, screen effects, memory and
        /// display rows, and auto-detect.</summary>
        void AddDarnerGraphics(Action<Control> add)
        {
            add(Note(L.T("These are Darner's own settings, the same ones as in its F1 menu in the game. When you change one here, Ignition saves it to Darner's settings file right away, and the game uses it the next time it starts. Anything you save in F1 shows up here.")));
            add(SectionLabel(L.T("PICTURE")));
            AddDarnerRows(add, "picture");
            var auto = Pill(L.T("AUTO-DETECT FOR THIS PC"));
            auto.Click += (s, e) =>
            {
                if (Dialog.Show(this, L.T("Auto-detect Darner's settings?"),
                        L.T("Darner looks at this PC (graphics card, video memory, memory and monitor) and picks a preset and settings for it. They replace all the picture settings you set yourself."),
                        new[] { L.T("Cancel"), L.T("Auto-detect") }) == 1)
                    RunDarnerTool("rig --apply", L.T("Darner is picking settings for this PC…"), L.T("Darner picked settings for this PC. The Log tab says what changed and why."),
                                  after: ReloadDarnerSettings);
            };
            add(auto);
            add(SectionLabel(L.T("FRAME GENERATION")));
            AddDarnerRows(add, "framegen");
            add(Note(L.T("Frame generation adds frames between the game's own. The picture gets smoother, with a little more delay. 3× and higher need an RTX 50 card. FSR 3 needs DLSS on.")));
            add(SectionLabel(L.T("LIGHTING")));
            AddDarnerRows(add, "lighting");
            add(SectionLabel(L.T("SCREEN EFFECTS")));
            AddDarnerRows(add, "effects");
            add(Note(L.T("Turning an effect off makes Darner translate the game's shaders again, once.")));
            add(SectionLabel(L.T("MEMORY")));
            AddDarnerRows(add, "memory");
            add(SectionLabel(L.T("DISPLAY")));
            AddDarnerRows(add, "display");
            add(Note(L.T("HDR needs HDR turned on in Windows first.")));
        }

        /// <summary>Settings > Game with Darner: its controls rows (the keys themselves are set in F1).</summary>
        void AddDarnerControls(Action<Control> add)
        {
            add(SectionLabel(L.T("CONTROLS")));
            AddDarnerRows(add, "controls");
            add(Note(L.T("These are Darner's own controls. You change the mouse and keyboard keys in its F1 menu in the game (Controls > Key bindings).")));
        }

        // ---------------------------------------------------------------- the choices shared with F1

        bool darnerSynced, darnerSyncedS, darnerSyncedIntro, darnerReading;

        /// <summary>The console switch moved with Darner: written into its settings file at once (a preset becomes
        /// Custom, as in F1), so the Series X or Series S rows show.</summary>
        void DarnerConsoleChanged()
        {
            if (!darner || darnerReading || !darnerSynced || seriesS == darnerSyncedS) return;
            try
            {
                Darner.WriteChoices(seriesS, null, null);
                darnerSyncedS = seriesS;
            }
            catch (Exception ex) { Log("Darner's settings file: " + ex.Message); return; } // written when the game starts
            ReloadDarnerRows();
        }
        int darnerSyncedFps;

        static int NearestFpsStop(int fps)
        {
            int best = 0;
            for (int i = 1; i < FpsStops.Length; i++) if (Math.Abs(FpsStops[i] - fps) < Math.Abs(FpsStops[best] - fps)) best = i;
            return best;
        }

        /// <summary>Reads the console, the frame rate cap and the intro video from Darner's settings file into the
        /// controls (where it has them), or, with <paramref name="write"/>, puts into it those changed in Ignition since
        /// it was read: a value F1 saved that Ignition's controls can't show (a cap of 100) stays as long as it isn't
        /// changed here. Returns a line for the log, or null.</summary>
        string SyncDarnerChoices(bool write)
        {
            if (write)
            {
                int fps = FpsStops[fpsSlider.Index];
                bool intro = introBox.Checked;
                bool? s = !darnerSynced || seriesS != darnerSyncedS ? seriesS : (bool?)null;
                int? f = !darnerSynced || fps != darnerSyncedFps ? fps : (int?)null;
                bool? skip = !darnerSynced || intro != darnerSyncedIntro ? !intro : (bool?)null;
                if (s == null && f == null && skip == null) return null;
                Darner.WriteChoices(s, f, skip);
                darnerSynced = true; darnerSyncedS = seriesS; darnerSyncedFps = fps; darnerSyncedIntro = intro;
                var said = new List<string>();
                if (s != null) said.Add(Darner.ConsoleKey + "=" + (s.Value ? "series-s" : "series-x"));
                if (f != null) said.Add(Darner.FpsKey + "=" + f.Value);
                if (skip != null) said.Add(Darner.SkipIntroKey + (skip.Value ? "=1" : " (taken out)"));
                return "Darner's settings: " + string.Join(", ", said);
            }
            var c = Darner.ReadChoices();
            darnerReading = true;
            try
            {
                if (c.SeriesS.HasValue) SetConsole(c.SeriesS.Value);
                if (c.Fps.HasValue) fpsSlider.Index = NearestFpsStop(c.Fps.Value);
                if (c.SkipIntro.HasValue) introBox.Checked = !c.SkipIntro.Value;
            }
            finally { darnerReading = false; }
            // where the file says nothing, Darner's own default applies: Series X, no cap, the intro video
            darnerSynced = true;
            darnerSyncedS = c.SeriesS ?? false;
            darnerSyncedFps = FpsStops[NearestFpsStop(c.Fps ?? 1000)];
            darnerSyncedIntro = !(c.SkipIntro ?? false);
            ReloadDarnerRows();
            return null;
        }
    }
}
