// The window's later additions: the Crash page, the play time on the Play page, the Play page's layouts, Discord
// presence, mods, the language and where larp is downloaded from.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Ignition
{
    sealed partial class MainForm
    {
        // ---------------------------------------------------------------- Crash page

        TextBox crashCodeBox;
        Label crashName, crashFix;
        LinkLabel crashUnknown;
        LinkLabel crashLink;
        string crashLinkUrl;

        Panel BuildCrashCard()
        {
            var card = DarkCard(L.T("Crash"), out var body, scroll: true);
            var t = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, BackColor = Theme.Dialog };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            body.Controls.Add(t);
            void Add(Control c) { t.RowStyles.Add(new RowStyle(SizeType.AutoSize)); t.Controls.Add(c); }

            Add(GroupHeading(L.T("Look up a crash code"), first: true));
            Add(Note(darner
                ? L.F("Type the code the game ended with (the Play page and the Log tab show it as \"exit …\"), or the +0x… number from {0}.", Darner.Shown(Path.Combine(pkg.DataDir, "7952987A", "crashes.log")))
                : L.T("Type the code the game ended with (the Play page and the Log tab show it as \"exit …\"), or the +0x… number from data\\7952987A\\crashes.log.")));
            Add(SectionLabel(L.T("EXIT OR ERROR CODE")));
            var row = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Top, AutoSize = true, Margin = new Padding(0) };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            crashCodeBox = new TextBox { Dock = DockStyle.Fill, BackColor = Theme.Field, ForeColor = Theme.Text, BorderStyle = BorderStyle.None, Margin = new Padding(0) };
            crashCodeBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; LookUpCrash(); } };
            var look = Pill(L.T("LOOK UP"));
            look.Click += (s, e) => LookUpCrash();
            row.Controls.Add(Field(crashCodeBox, look.Height), 0, 0);
            row.Controls.Add(look, 1, 0);
            Add(row);

            crashName = new Label { AutoSize = true, Font = Theme.BodyBold, ForeColor = Theme.Text, MaximumSize = new Size(S(660), 0), Margin = new Padding(S(1), S(14), 0, 0), Visible = false };
            crashFix = Note("");
            crashFix.Visible = false;
            crashUnknown = new LinkLabel
            {
                AutoSize = true, Font = Theme.Body, ForeColor = Theme.DialogText, LinkColor = Theme.Accent, ActiveLinkColor = Theme.AccentHover,
                VisitedLinkColor = Theme.Accent, MaximumSize = new Size(S(660), 0), Margin = new Padding(S(1), S(14), 0, S(8)), Visible = false,
            };
            crashUnknown.LinkClicked += (s, e) => OpenUrl(darner ? Darner.DiscordInvite : CrashHelp.FluxerUrl);
            // what the fix needs to download, when it needs something
            crashLink = Link("", () => { if (crashLinkUrl != null && crashLinkUrl.StartsWith("https://")) OpenUrl(crashLinkUrl); });
            crashLink.Margin = new Padding(S(1), S(10), 0, S(8));
            crashLink.Font = Theme.BodyBold; // the one thing to do next: it stands out
            crashLink.LinkColor = crashLink.VisitedLinkColor = Theme.Accent;
            crashLink.ActiveLinkColor = Theme.AccentHover;
            crashLink.Visible = false;
            // in a box of their own: the table moved them around as they were shown and hidden
            var result = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Dock = DockStyle.Top, Margin = new Padding(0), BackColor = Theme.Dialog };
            result.Controls.AddRange(new Control[] { crashName, crashFix, crashLink, crashUnknown });
            Add(result);

            Add(GroupHeading(L.T("Common issues")));
            Add(Note(darner
                ? L.T("Problems people often meet with Darner, and what helps.")
                : L.T("Problems people often run into, especially when they come from other launchers or the .cmd scripts.")));
            foreach (var (problem, solution) in CrashHelp.Common(darner))
            {
                Add(new Label { Text = L.T(problem), AutoSize = true, Font = Theme.BodyBold, ForeColor = Theme.Text, MaximumSize = new Size(S(660), 0), Margin = new Padding(S(1), S(16), 0, 0) });
                var n = Note(L.T(solution));
                n.Margin = new Padding(S(1), S(4), 0, S(4));
                Add(n);
            }
            var more = darner
                ? Link(L.T("Ask in Darner's Discord server"), () => OpenUrl(Darner.DiscordInvite))
                : Link(L.T("Ask in larp's Fluxer server"), () => OpenUrl(CrashHelp.FluxerUrl));
            more.Margin = new Padding(S(1), S(20), 0, S(8));
            Add(more);
            return card;
        }

        void LookUpCrash()
        {
            string text = crashCodeBox.Text;
            crashName.Visible = crashFix.Visible = crashUnknown.Visible = crashLink.Visible = false;
            if (string.IsNullOrWhiteSpace(text)) return;
            if (CrashHelp.TryLookUp(text, darner, out string code, out var entry) && entry != null)
            {
                crashName.Text = code + ":  " + L.T(entry.Name);
                crashFix.Text = L.T(entry.Fix);
                crashName.Visible = crashFix.Visible = true;
                crashLinkUrl = entry.Link;
                if (entry.Link != null) { crashLink.Text = L.T(entry.LinkText ?? "Open"); crashLink.Visible = true; }
                return;
            }
            // not a code, or one this list doesn't know
            string place = darner ? L.T("Darner Discord server") : L.T("larp Fluxer server");
            string msg = L.F("Ignition doesn't know this error code, or it's uncommon. Please ask for help in the {0}.", place);
            crashUnknown.Text = msg;
            int at = msg.IndexOf(place, StringComparison.Ordinal);
            crashUnknown.LinkArea = at >= 0 ? new LinkArea(at, place.Length) : new LinkArea(0, msg.Length);
            crashUnknown.Visible = true;
        }

        /// <summary>After a crash: the code is put in the Crash page's box and looked up, ready when it is opened.</summary>
        void ShowCrashCode(int code)
        {
            if (crashCodeBox == null) return;
            crashCodeBox.Text = code.ToString(CultureInfo.InvariantCulture);
            LookUpCrash();
        }

        void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { SetStatus(ex.Message, Theme.Bad); }
        }

        // ---------------------------------------------------------------- play time on the Play page

        static readonly Font PlaytimeFont = Theme.Pick("Display Bold", 22f);
        OverlayLabel playtimeCaption, playtimeValue;
        Timer playtimeTick;

        void BuildPlaytime()
        {
            playtimeCaption = new OverlayLabel(Theme.Section, Color.FromArgb(220, 220, 220));
            playtimeValue = new OverlayLabel(PlaytimeFont, Theme.OnPicture);
            hero.Controls.AddRange(new Control[] { playtimeCaption, playtimeValue });
            playtimeTick = new Timer { Interval = 30000 };
            playtimeTick.Tick += (s, e) => UpdatePlaytime();
            UpdatePlaytime();
        }

        // ---- time spent building shaders is not play time
        // larp writes each pipeline it compiles into cache\ as a file of its own. While it builds them (the first runs,
        // and after a larp or driver update) many appear every few seconds; while playing, few or none. Each 15 s with
        // 10 new files or more counts as loading, not as play.
        const int ShaderTick = 15, LoadingFiles = 10;
        FileSystemWatcher shaderWatch;
        Timer shaderTick;
        int shaderFiles;
        double loadingSeconds;
        bool shaderLoading;

        void StartShaderWatch()
        {
            StopShaderWatch();
            loadingSeconds = 0; shaderFiles = 0; shaderLoading = false;
            try
            {
                if (darner && !Directory.Exists(pkg.CacheDir)) throw new DirectoryNotFoundException("Darner's cache folder isn't made yet");
                if (!darner) Directory.CreateDirectory(pkg.CacheDir); // Darner's own folder is Darner's to make
                shaderWatch = new FileSystemWatcher(pkg.CacheDir) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.FileName, InternalBufferSize = 64 * 1024 };
                shaderWatch.Created += (s, e) => System.Threading.Interlocked.Increment(ref shaderFiles);
                shaderWatch.Error += (s, e) => System.Threading.Interlocked.Add(ref shaderFiles, LoadingFiles); // too many to count: loading
                shaderWatch.EnableRaisingEvents = true;
            }
            catch (Exception ex) { Log("shader watch: " + ex.Message); }
            shaderTick = new Timer { Interval = ShaderTick * 1000 };
            shaderTick.Tick += (s, e) =>
            {
                bool loading = System.Threading.Interlocked.Exchange(ref shaderFiles, 0) >= LoadingFiles;
                if (loading) loadingSeconds += ShaderTick;
                if (loading != shaderLoading) { shaderLoading = loading; UpdatePresence(); }
            };
            shaderTick.Start();
        }

        void StopShaderWatch()
        {
            shaderWatch?.Dispose(); shaderWatch = null;
            shaderTick?.Dispose(); shaderTick = null;
            shaderLoading = false;
        }

        /// <summary>The running session's play time: since the start, less the time spent building shaders.</summary>
        TimeSpan PlayedSession() => !gameStarted.HasValue ? TimeSpan.Zero
            : TimeSpan.FromSeconds(Math.Max(0, (DateTime.Now - gameStarted.Value).TotalSeconds - loadingSeconds));

        long TotalPlaySeconds()
        {
            var ini = Package.ReadIni(pkg.LauncherIni);
            return ini.TryGetValue("play_seconds", out string s) && long.TryParse(s, out long v) ? v : 0;
        }

        /// <summary>The play time block: the total (with the running session counted), and the session while it runs.</summary>
        void UpdatePlaytime()
        {
            if (playtimeValue == null) return;
            long total = TotalPlaySeconds();
            var session = PlayedSession();
            var all = TimeSpan.FromSeconds(total) + session;
            playtimeCaption.Text = Theme.Case(L.T("PLAY TIME"));
            playtimeValue.Text = all.TotalSeconds < 60 && !gameStarted.HasValue ? L.T("Not played yet")
                               : Tools.Duration(all) + (gameStarted.HasValue ? "   ·   " + L.F("this session {0}", Tools.Duration(session)) : "");
            if (gameStarted.HasValue) playtimeTick.Start(); else playtimeTick.Stop();
            if (Shelled && brand != null) UpdateShellState();
            else if (crashCard != null) LayoutHero(); // laid out with the rest while the window is still being built
        }

        // ---------------------------------------------------------------- Play page layouts

        /// <summary>launcher.ini's layout: "classic" (the tiles beside), "minimal" (no tiles) or "centered".</summary>
        string playLayout = "classic";
        static readonly string[] Layouts = { "classic", "minimal", "centered" };

        void LoadLayout()
        {
            string v = Package.ReadIni(pkg.LauncherIni).TryGetValue("layout", out string s) ? s.ToLowerInvariant() : "classic";
            playLayout = Layouts.Contains(v) ? v : "classic";
        }

        /// <summary>The play time block under the left column (classic and minimal).</summary>
        void LayoutPlaytimeLeft(Graphics g, int left, int y, int textW)
        {
            if (playtimeValue == null) return;
            var cs = playtimeCaption.Measure(g, textW);
            playtimeCaption.Bounds = new Rectangle(left + Z(1), y + Z(18), Math.Min(cs.Width, textW), cs.Height);
            var vs = playtimeValue.Measure(g, textW);
            playtimeValue.Bounds = new Rectangle(left - Z(1), playtimeCaption.Bottom + Z(4), Math.Min(vs.Width, textW), vs.Height);
        }

        /// <summary>Everything in one centred column, the game's logo at the top; no tiles.</summary>
        void LayoutCentered(Graphics g, int W, int H)
        {
            int cx = W / 2, width = Math.Min(W - Z(80), Z(720));
            int y = Math.Max(Z(96), (H - Z(600)) / 2);
            if (heroTitle.Picture != null)
            {
                var ps = heroTitle.PictureSize(Z(170));
                heroTitle.Bounds = new Rectangle(cx - ps.Width / 2, y, ps.Width, ps.Height);
            }
            else
            {
                var ts = heroTitle.Measure(g, W);
                heroTitle.Bounds = new Rectangle(cx - ts.Width / 2, y, ts.Width, ts.Height);
            }
            int groupW = Z(207) + Z(5) + Z(49);
            playButton.Bounds = new Rectangle(cx - groupW / 2, heroTitle.Bottom + Z(20), Z(207), Z(63));
            menuButton.Bounds = new Rectangle(playButton.Right + Z(5), playButton.Top, Z(49), Z(63));
            consoleBox.Bounds = new Rectangle(playButton.Left, playButton.Bottom + Z(12), groupW, Z(54));
            y = consoleBox.Bottom + Z(16);
            foreach (var l in new[] { heroSub, heroStatus, heroFolder })
            {
                var sz = l.Measure(g, width);
                l.Bounds = new Rectangle(cx - Math.Min(sz.Width, width) / 2, y, Math.Min(sz.Width, width), sz.Height);
                y = l.Bottom + Z(4);
            }
            if (playtimeValue != null)
            {
                var cs = playtimeCaption.Measure(g, width);
                playtimeCaption.Bounds = new Rectangle(cx - cs.Width / 2, y + Z(14), cs.Width, cs.Height);
                var vs = playtimeValue.Measure(g, width);
                playtimeValue.Bounds = new Rectangle(cx - Math.Min(vs.Width, width) / 2, playtimeCaption.Bottom + Z(4), Math.Min(vs.Width, width), vs.Height);
            }
        }

        void SetLayout(string layout)
        {
            playLayout = layout;
            try { Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string> { ["layout"] = layout }); }
            catch (Exception ex) { Log("launcher.ini: " + ex.Message); }
            LayoutHero();
        }

        // ---------------------------------------------------------------- Discord presence

        DiscordPresence presence;
        BoxCheck discordBox;

        string DiscordAppId =>
            Package.ReadIni(pkg.LauncherIni).TryGetValue("discord_app_id", out string id) && id.Trim().Length > 0 ? id.Trim() : DiscordPresence.DefaultAppId;

        bool DiscordOn => !(Package.ReadIni(pkg.LauncherIni).TryGetValue("discord", out string v) && v == "0") && DiscordPresence.HasAppId(DiscordAppId);

        readonly DateTime launcherOpened = DateTime.UtcNow;
        string presenceDoing;            // what a window or task over the page is doing ("Changing the controls"), or null
        string lastSession;              // how long the last game ran, while the Play page still shows its end
        DateTime lastSessionEnd;
        Timer presenceTick;

        /// <summary>Shows on Discord what you're doing: playing (with the session's time), or where you are in the
        /// launcher (with the time since it opened); and under it, your GTA VI play time in all.</summary>
        void UpdatePresence()
        {
            if (!DiscordOn) { presence?.Dispose(); presence = null; return; }
            presence = presence ?? new DiscordPresence(DiscordAppId) { LayerName = this.LayerName };
            if (presenceTick == null)
            {
                // once a minute: the play time in all grows while playing, and "Just played" goes after half an hour
                presenceTick = new Timer { Interval = 60000 };
                presenceTick.Tick += (s, e) => { if (presence != null) UpdatePresence(); };
                presenceTick.Start();
            }
            var session = PlayedSession();
            long total = TotalPlaySeconds() + (long)session.TotalSeconds;
            string played = total < 60 ? L.T("GTA VI: not played yet") : L.F("GTA VI: {0} played", Tools.Duration(TimeSpan.FromSeconds(total)));
            if (game != null && gameStarted.HasValue)
            {
                // the timer shows the play time, without the time spent building shaders
                presence.Set(shaderLoading ? L.T("GTA VI: building shaders") : L.T("Playing GTA VI"),
                    played + " · " + L.F("Xbox Series {0}, {1} fps", seriesS ? "S" : "X", FpsShown), (DateTime.Now - session).ToUniversalTime());
                return;
            }
            string doing = presenceDoing
                ?? (updating ? L.T("Installing an update")
                : currentPage == tabSettings ? L.T("In the settings")
                : currentPage == tabLog ? L.T("Reading the game's log")
                : currentPage == tabCrash ? L.T("Looking up a crash")
                : currentPage == tabMods ? L.T("Browsing mods")
                : currentPage == tabSaves ? L.T("Looking at saves")
                : currentPage == tabOnline ? L.T("Browsing servers")
                : lastSession != null && DateTime.Now - lastSessionEnd < TimeSpan.FromMinutes(30) ? L.F("Just played for {0}", lastSession)
                : L.T("In the launcher"));
            presence.Set(doing, played, launcherOpened);
        }

        /// <summary>Discord says <paramref name="doing"/> while <paramref name="work"/> runs (a window over the page).</summary>
        void WithPresence(string doing, Action work)
        {
            presenceDoing = doing; UpdatePresence();
            try { work(); }
            finally { presenceDoing = null; UpdatePresence(); }
        }

        // ---------------------------------------------------------------- mods

        string ModsDir => pkg.ModsFolder; // larp's mods\, or Darner's own
        FlowLayoutPanel modList;
        Label modNote;
        BoxCheck noModsBox;
        const string Off = ".off";

        /// <summary>The mods in mods\: .dll and .asi files, and those turned off here (with .off after the name).</summary>
        IEnumerable<string> ModFiles()
        {
            if (!Directory.Exists(ModsDir)) return Enumerable.Empty<string>();
            // the files of mods from the Mods tab are left to it (it turns them on and off itself)
            var owned = new ModInstaller(pkg, () => null).Files();
            return Directory.GetFiles(ModsDir).Where(f =>
            {
                string n = f.EndsWith(Off, StringComparison.OrdinalIgnoreCase) ? f.Substring(0, f.Length - Off.Length) : f;
                return (n.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || (!darner && n.EndsWith(".asi", StringComparison.OrdinalIgnoreCase))) && !owned.Contains(Path.GetFullPath(n));
            }).OrderBy(f => Path.GetFileName(f), StringComparer.OrdinalIgnoreCase);
        }

        void FillModList()
        {
            if (modList == null) return;
            modList.SuspendLayout();
            foreach (Control c in modList.Controls.Cast<Control>().ToList()) { modList.Controls.Remove(c); c.Dispose(); }
            var files = ModFiles().ToList();
            foreach (string f in files)
            {
                bool on = !f.EndsWith(Off, StringComparison.OrdinalIgnoreCase);
                string name = Path.GetFileName(on ? f : f.Substring(0, f.Length - Off.Length));
                var box = new BoxCheck(name) { Checked = on, Margin = new Padding(0, S(6), 0, S(4)), Enabled = game == null };
                string file = f;
                box.CheckedChanged += (s, e) => ToggleMod(file, box.Checked);
                modList.Controls.Add(box);
            }
            modList.ResumeLayout(true);
            modNote.Text = darner
                ? (files.Count == 0 ? L.T("No mods yet. When the game starts, Darner loads the .dll files in its mods folder (%LOCALAPPDATA%\\darner\\mods).")
                                    : L.T("Darner loads the ticked mods when it starts the game. Unticked mods stay in its mods folder but don't load."))
                : files.Count == 0
                ? L.T("No mods yet. When the game starts, larp builds with the mods loader load the .dll and .asi files in mods\\.")
                : L.T("larp builds with the mods loader load the ticked mods when the game starts. Unticked mods stay in mods\\ but don't load.");
        }

        void ToggleMod(string file, bool on)
        {
            try
            {
                string target = on ? file.Substring(0, file.Length - Off.Length) : file + Off;
                if (on == !file.EndsWith(Off, StringComparison.OrdinalIgnoreCase)) return;
                File.Move(file, target);
            }
            catch (Exception ex) { SetStatus(L.T("Couldn't change the mod:") + " " + ex.Message, Theme.Bad); }
            BeginInvoke((Action)FillModList);
        }

        void AddModsSection(Action<Control> add)
        {
            add(SectionLabel(L.T("MODS")));
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), Dock = DockStyle.Top };
            var browse = Pill(L.T("BROWSE MODS"));
            browse.Click += (s, e) => { SetModsSub(0); ShowPage(tabMods); };
            var open = Pill(L.T("OPEN MODS FOLDER"));
            open.Margin = new Padding(S(12), 0, 0, 0);
            open.Click += (s, e) => OpenFolder(ModsDir);
            var refresh = Pill(L.T("REFRESH"));
            refresh.Margin = new Padding(S(12), 0, 0, 0);
            refresh.Click += (s, e) => FillModList();
            row.Controls.Add(browse);
            row.Controls.Add(open);
            row.Controls.Add(refresh);
            add(row);
            modList = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Dock = DockStyle.Top, Margin = new Padding(0, S(8), 0, 0) };
            add(modList);
            noModsBox = new BoxCheck(L.T("Start the game without any mods")) { Margin = new Padding(0, S(6), 0, S(4)) };
            noModsBox.Checked = Package.ReadIni(pkg.LauncherIni).TryGetValue("no_mods", out string nm) && nm == "1";
            noModsBox.CheckedChanged += (s, e) =>
            {
                try { Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string> { ["no_mods"] = noModsBox.Checked ? "1" : "0" }); }
                catch (Exception ex) { Log("launcher.ini: " + ex.Message); }
            };
            add(noModsBox);
            modNote = Note("");
            add(modNote);
            FillModList();
        }

        // ---------------------------------------------------------------- launcher settings: language, layout, Discord, larp source

        void AddLanguageSection(Action<Control> add)
        {
            var lang = new Picker(L.Languages.Select(x => x.Item2).ToArray());
            lang.Index = Math.Max(0, Array.FindIndex(L.Languages, x => x.Item1 == L.Code));
            lang.Changed += (s, e) => PickLanguage(L.Languages[lang.Index].Item1);
            add(OptionRow(L.Sentence(L.T("LANGUAGE")), lang));
            add(Note(L.T("Ignition restarts in the new language. The translations are new, so tell me in the Fluxer server if something reads wrong.")));
        }

        void PickLanguage(string code)
        {
            if (code == L.Code) return;
            try { Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string> { ["language"] = code }); }
            catch (Exception ex) { Log("launcher.ini: " + ex.Message); return; }
            if (game != null) { SetStatus(L.T("Ignition uses the new language the next time it starts."), Theme.Good); return; }
            AskRestart();
        }

        /// <summary>Asks before starting Ignition again for a new language or look; the choice is already saved either way.</summary>
        void AskRestart()
        {
            BeginInvoke(new Action(() =>
            {
                if (IsDisposed || Disposing) return;
                int r = Dialog.Show(this, L.T("Restart Ignition?"),
                    L.T("Ignition has to restart to use this. Your choice is saved, so you can restart later."),
                    new[] { L.T("Later"), L.T("Restart now") });
                if (r == 1) Restart();
                else SetStatus(L.T("Saved. Ignition uses it the next time it starts."), Theme.Good);
            }));
        }

        bool gameRestartShown;

        /// <summary>Once per run: says a change made while GTA VI runs is only used the next time it starts.</summary>
        void NoteGameRestart()
        {
            if (game == null || gameRestartShown) return;
            gameRestartShown = true;
            BeginInvoke(new Action(() => Dialog.Show(this, L.T("Restart GTA VI to see this"),
                L.T("GTA VI reads these settings when it starts. Ignition saved your change, and the game uses it the next time you start it."))));
        }

        /// <summary>Starts Ignition again (for a new language, design or translation layer), with the settings saved
        /// first. The new window opens where this one is, on the Settings page, without the opening animation.</summary>
        void Restart()
        {
            try { SaveSettings(); } catch { }
            try
            {
                var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
                string at = Tools.ReopenArg + "=" + string.Join(",", b.X, b.Y, b.Width, b.Height, WindowState == FormWindowState.Maximized ? 1 : 0);
                Process.Start(new ProcessStartInfo(Application.ExecutablePath, at) { WorkingDirectory = pkg.Root });
                Close();
            }
            catch (Exception ex) { SetStatus(ex.Message, Theme.Bad); }
        }

        /// <summary>Set when Ignition was started again by Restart: where the old window was, and whether it was maximized.</summary>
        public Rectangle? ReopenAt { get; set; }
        public bool ReopenMaximized { get; set; }

        /// <summary>From Restart's argument (x,y,width,height,maximized): the place to open at, if it is on a screen.</summary>
        public static bool ParseReopen(string arg, out Rectangle at, out bool maximized)
        {
            at = Rectangle.Empty; maximized = false;
            var n = (arg ?? "").Split(',');
            if (n.Length != 5) return false;
            var v = new int[5];
            for (int i = 0; i < 5; i++) if (!int.TryParse(n[i], out v[i])) return false;
            if (v[2] < 200 || v[3] < 200) return false;
            at = new Rectangle(v[0], v[1], v[2], v[3]);
            maximized = v[4] == 1;
            var r = at;
            return Screen.AllScreens.Any(sc => sc.WorkingArea.IntersectsWith(r));
        }

        void AddDesignSection(Action<Control> add)
        {
            var cur = Design.Current;
            // the design: how the window is arranged, its fonts, corners and letter case
            var style = new Segments(Design.Styles.Select(d => L.T(d.Name)).ToArray());
            style.Index = Math.Max(0, Design.Styles.FindIndex(d => d.Code == cur.Code));
            style.Changed += (s, e) => PickLook(Design.Styles[style.Index].Code, cur.ColorsCode);
            add(OptionRow(L.Sentence(L.T("DESIGN")), style));
            add(Note(L.T("How the window is laid out, with its own fonts and corners. Classic has the sidebar, the picture and labels in capitals. Showcase has a top bar and a play card. Dashboard frames the picture beside a status column. Library has an icon rail, a banner and posters.")));

            // the colors, apart from the design
            var colors = new Picker(Design.Palettes.Select(d => L.T(d.Name)).ToArray());
            colors.Index = Math.Max(0, Design.Palettes.FindIndex(d => d.Code == cur.ColorsCode));
            colors.Changed += (s, e) => PickLook(cur.Code, Design.Palettes[colors.Index].Code);
            add(OptionRow(L.Sentence(L.T("COLORS")), colors));
            add(Note(L.T("Any colors work with any design. Ignition restarts to use them.")));
        }

        /// <summary>Saves the design and colors (both, so changing one keeps the other) and starts Ignition again in them.</summary>
        void PickLook(string design, string colors)
        {
            var cur = Design.Current;
            if (design == cur.Code && colors == cur.ColorsCode) return;
            try { Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string> { ["design"] = design, ["colors"] = colors }); }
            catch (Exception ex) { Log("launcher.ini: " + ex.Message); SetStatus(ex.Message, Theme.Bad); return; }
            if (game != null) { SetStatus(L.T("Ignition uses the new design the next time it starts."), Theme.Good); return; }
            AskRestart();
        }

        void AddLayoutSection(Action<Control> add)
        {
            add(SectionLabel(L.T("PLAY PAGE LAYOUT")));
            var classic = new PillRadio(L.T("CLASSIC")); var minimal = new PillRadio(L.T("MINIMAL")); var centered = new PillRadio(L.T("CENTERED"));
            (playLayout == "minimal" ? minimal : playLayout == "centered" ? centered : classic).Checked = true;
            classic.CheckedChanged += (s, e) => { if (classic.Checked) SetLayout("classic"); };
            minimal.CheckedChanged += (s, e) => { if (minimal.Checked) SetLayout("minimal"); };
            centered.CheckedChanged += (s, e) => { if (centered.Checked) SetLayout("centered"); };
            add(SegmentRow(classic, minimal, centered));
            if (Shelled) foreach (var p in new[] { classic, minimal, centered }) p.Enabled = false;
            add(Note(Shelled ? L.F("{0} lays out the window its own way. These layouts are for the Classic design.", L.T(Design.Current.Name))
                             : L.T("Classic puts Play on the left with shortcut tiles beside it. Minimal shows only the left column. Centered puts everything in the middle, over the picture.")));
        }

        void AddDiscordSection(Action<Control> add)
        {
            add(SectionLabel(L.T("DISCORD")));
            bool hasId = DiscordPresence.HasAppId(DiscordAppId);
            discordBox = new BoxCheck(L.T("Show in Discord what you're playing")) { Margin = new Padding(0, S(6), 0, S(4)), Enabled = hasId };
            discordBox.Checked = hasId && !(Package.ReadIni(pkg.LauncherIni).TryGetValue("discord", out string v) && v == "0");
            discordBox.CheckedChanged += (s, e) =>
            {
                try { Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string> { ["discord"] = discordBox.Checked ? "1" : "0" }); }
                catch (Exception ex) { Log("launcher.ini: " + ex.Message); }
                UpdatePresence();
            };
            add(discordBox);
            add(Note(hasId
                ? L.T("Your Discord profile shows what you're doing (playing, or where you are in the launcher) and your GTA VI play time. Ignition only talks to the Discord app on this PC.")
                : L.T("This build doesn't support it, because it has no Discord application ID (discord_app_id in launcher.ini).")));
        }

        TextBox repoBox;
        Label repoNote;

        /// <summary>The GitHub repository larp is downloaded from: launcher.ini's larp_repo, or larp's own.</summary>
        string LarpRepo
        {
            get
            {
                if (!reposMoved) { reposMoved = true; GitHub.MoveRepos(pkg.LauncherIni); }
                string v = Package.ReadIni(pkg.LauncherIni).TryGetValue("larp_repo", out string s) ? s.Trim() : "";
                return GitHub.ValidRepo(v) ? v : GitHub.DefaultLarpRepo;
            }
        }

        bool reposMoved;

        /// <summary>Custom's panel in Settings > Translation layer: the GitHub repository of a larp fork.</summary>
        void AddLarpSourceSection(Action<Control> add)
        {
            add(SectionLabel(L.T("FORK ON GITHUB")));
            var row = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Top, AutoSize = true, Margin = new Padding(0) };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            string repo = LarpRepo;
            repoBox = new TextBox
            {
                Dock = DockStyle.Fill, BackColor = Theme.Field, ForeColor = Theme.Text, BorderStyle = BorderStyle.None, Margin = new Padding(0),
                Text = GitHub.KnownLarp(repo) ? "" : repo,
            };
            var use = Pill(L.T("USE"));
            use.Click += (s, e) => SetLarpRepo(repoBox.Text);
            repoBox.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SetLarpRepo(repoBox.Text); } };
            row.Controls.Add(Field(repoBox, use.Height), 0, 0);
            row.Controls.Add(use, 1, 0);
            add(row);
            repoNote = Note("");
            add(repoNote);
            UpdateRepoNote();
        }

        void UpdateRepoNote()
        {
            if (repoNote == null) return;
            string repo = LarpRepo;
            repoNote.ForeColor = Theme.DialogText;
            string fork = PackageUpdate.ForkName(pkg.BuildInfo());
            repoNote.Text = !GitHub.KnownLarp(repo)
                ? L.F("Updates come from {0}, whatever the layout of its zips. If you pick larp, updates come from {1} again.", repo, GitHub.DefaultLarpRepo)
                : fork != null
                ? L.F("Ignition installed {0} from a zip or folder. Install a newer one the same way, by choosing it below or by putting its zip next to {1}.", PackageUpdate.Describe(pkg.BuildInfo()), Path.GetFileName(Application.ExecutablePath))
                : L.T("Type the GitHub repository of a larp fork as owner/name, or paste its link, then press Use. Ignition finds its newest release and offers to install it in place of yours. It backs up your saves first.");
        }

        /// <summary>Takes a fork's repository (owner/name or its link) for larp's downloads and updates; with
        /// <paramref name="lookUp"/>, its newest release is looked up and offered at once (with Darner: installed, then
        /// Ignition starts again with it).</summary>
        void SetLarpRepo(string text, bool lookUp = true, bool custom = true)
        {
            string repo = ForkRepoWindow.ParseRepo(text);
            if (repo == null)
            {
                repoNote.Text = (text ?? "").Trim().Length == 0 ? L.T("Type the fork's repository first.")
                              : L.T("That isn't a GitHub repository. Type it as owner/name, for example gamingwithhomie/larp.");
                repoNote.ForeColor = Theme.Bad;
                return;
            }
            if (lookUp && (game != null || updating || layerInstalling != null))
            {
                SetStatus(game != null ? L.T("Stop the game first, then pick the translation layer.") : L.T("Ignition is installing an update. Pick the translation layer when it's done."), Theme.PictureWarn);
                return;
            }
            try { Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string> { ["larp_repo"] = repo }); }
            catch (Exception ex) { Log("launcher.ini: " + ex.Message); SetStatus(ex.Message, Theme.Bad); return; }
            repoBox.Text = GitHub.KnownLarp(repo) ? "" : repo;
            UpdateRepoNote();
            if (!lookUp) return;
            customChosen = custom;
            if (darner)
            {
                layerInstalling = "larp";
                DownloadLarpForLayer();
            }
            else StartGitHubCheck(true); // the fork's newest release, offered as an update
        }

        /// <summary>Whether the installed larp came from another repository than the one chosen now (then the newest
        /// release there is offered, whatever its version).</summary>
        bool LarpSourceChanged =>
            !string.Equals(Package.ReadIni(pkg.LauncherIni).TryGetValue("larp_repo_installed", out string s) ? s : GitHub.DefaultLarpRepo, LarpRepo, StringComparison.OrdinalIgnoreCase);

        // ---------------------------------------------------------------- the launch: the extra switches

        /// <summary>The LARP_* switches for controls, prompts, DualSense and mods, from launcher.ini.</summary>
        void AddExtraEnvironment(ProcessStartInfo psi)
        {
            // once: larp's built-in keys put Shift on jump and Space on reload in GTA VI's Default control scheme
            try
            {
                // larp-dilih reads controls.ini as its own keymap: larp's layout in it (from an older Ignition) goes aside
                if (ControlsWindow.OwnKeymap(pkg) && ControlsWindow.RepairOwnKeymap(pkg) is string moved)
                    Log("controls: an older Ignition wrote larp's keys into dilih's controls.ini, and dilih read them as other actions. That file is now " + moved + ", and dilih uses its own keys again.");
            }
            catch (Exception ex) { Log("controls.ini: " + ex.Message); }
            try
            {
                if (ControlsWindow.MoveToPcLayoutOnce(pkg))
                    Log("controls: the PC layout is in controls.ini now (Space jumps, Shift runs, Ctrl crouches, R reloads), in place of larp's default keys. Settings > Edit controls changes it.");
            }
            catch (Exception ex) { Log("controls.ini: " + ex.Message); }
            var ini = Package.ReadIni(pkg.LauncherIni);
            foreach (var kv in ControlsWindow.Environment(ini)) psi.EnvironmentVariables[kv.Key] = kv.Value;
            // larp-dilih has the DualSense's haptics off unless told otherwise, so the ticked box in Controls has to say it
            // (not when dilih's own F10 menu or launcher set them: settings.ini has the line then)
            if (!psi.EnvironmentVariables.ContainsKey("LARP_DS_HAPTICS") && ControlsWindow.OwnKeymap(pkg) && !HapticsChosenInGame())
                psi.EnvironmentVariables["LARP_DS_HAPTICS"] = "1";
            // dilih reads the trigger strength as a percentage and takes larp's words for 100 %
            if (psi.EnvironmentVariables.ContainsKey("LARP_DS_TRIGGER_STRENGTH") && ControlsWindow.OwnKeymap(pkg))
                psi.EnvironmentVariables["LARP_DS_TRIGGER_STRENGTH"] = psi.EnvironmentVariables["LARP_DS_TRIGGER_STRENGTH"] == "weak" ? "25%" : "50%";
            if (ini.TryGetValue("no_mods", out string nm) && nm == "1") psi.EnvironmentVariables["LARP_NO_MODS"] = "1";
            // the upscaler's own options from Settings > Graphics: DLSS's model (J to M; larp asks M when unset) and
            // FSR's automatic exposure switched off
            if (ini.TryGetValue("dlss_preset", out string dp) && System.Text.RegularExpressions.Regex.IsMatch(dp.Trim(), "^[JKLMjklm]$"))
                psi.EnvironmentVariables["LARP_DLSS_PRESET"] = dp.Trim().ToUpperInvariant();
            if (ini.TryGetValue("fsr_auto_exposure", out string fe) && fe.Trim().Equals("off", StringComparison.OrdinalIgnoreCase))
                psi.EnvironmentVariables["LARP_FSR_AUTO_EXPOSURE"] = "0";
            string controls = Path.Combine(pkg.Root, "controls.ini");
            if (File.Exists(controls)) psi.EnvironmentVariables["LARP_CONTROLS_INI"] = controls;
            // a frame waits a few milliseconds for a pipeline being compiled instead of going on without it, then
            // drawing it with a hitch later
            if (ini.TryGetValue("smooth_shaders", out string sm) && sm == "1") psi.EnvironmentVariables["LARP_PIPELINE_WAIT_MS"] = "8";
            // the larp-dilih box in Settings (empty leaves it to larp-dilih's own settings)
            string dilihText = DilihBoxText();
            if (dilihText.Length > 0) psi.EnvironmentVariables["LARP_OWNED"] = dilihText;
            // VISE's own mouse and keyboard fights larp's (Vise.SetMnk): off unless turned on in Controls
            try { Vise.SetMnk(pkg, ini.TryGetValue("vise_mnk", out string vm) && vm == "1"); }
            catch (Exception ex) { Log("could not write VISE's vise-mnk.ini: " + ex.Message); }
            // a fork of larp: what its own launch script passes (options.ini's extra keys, bin\extra-env.txt, ...)
            try { if (ForkLaunch.Apply(pkg, psi) is string fork) Log(fork); }
            catch (Exception ex) { Log("the fork's switches: " + ex.Message); }
            // VODKA's pipeline warm-up (crates/larp-gpu/src/pipeline/manifest.rs) keeps a list of the pipelines it made,
            // filed under a fingerprint of the exe, the shader replacements and every LARP_ switch outside its
            // RUNTIME_ONLY list. A new switch here, or a new value of one, gives a new fingerprint, and then the next
            // start prepares every pipeline again (1.15.0 did that once by passing LARP_RESOLUTION). Of Ignition's switches,
            // LARP_RESOLUTION, LARP_ULTRAWIDE, LARP_SKIP_INTRO, LARP_SKIP_BINK, LARP_CONTROLS_INI, LARP_CACHE_DIR,
            // LARP_DLSS_PATH and LARP_FSR_PATH are in it. So a new VODKA option goes into settings.ini (like DLSS 5
            // Neural Rendering) or uses a switch in RUNTIME_ONLY, and these keep their names and values.
            // VODKA ignores the resolution in settings.ini. Pass it at launch unless the
            // fork's script or extra-env.txt already supplied an explicit value.
            try
            {
                if (!psi.EnvironmentVariables.ContainsKey("LARP_RESOLUTION") && VodkaResolution() is string size)
                    psi.EnvironmentVariables["LARP_RESOLUTION"] = size;
                // its built-in ultrawide, as VODKA's own launcher's Ultrawide switch turns it on
                if (!psi.EnvironmentVariables.ContainsKey("LARP_ULTRAWIDE") && VodkaGraphics() && VodkaWideOn)
                    psi.EnvironmentVariables["LARP_ULTRAWIDE"] = "1";
                // VODKA loads mods from bin\mods by itself, so it gets larp's mods folder, where Ignition puts them
                if (!psi.EnvironmentVariables.ContainsKey("LARP_MODS_DIR") && VodkaGraphics() && Directory.Exists(pkg.ModsFolder))
                    psi.EnvironmentVariables["LARP_MODS_DIR"] = pkg.ModsFolder;
            }
            catch (Exception ex) { Log("VODKA's switches: " + ex.Message); }
        }

        /// <summary>Whether larp's settings.ini sets ds_haptics itself.</summary>
        bool HapticsChosenInGame()
        {
            try { return GameSettingsFile() is string f && File.Exists(f) && File.ReadLines(f).Any(l => System.Text.RegularExpressions.Regex.IsMatch(l, @"^\s*ds_haptics\s*=\s*(on|off|1|0|true|false|yes|no)\b", System.Text.RegularExpressions.RegexOptions.IgnoreCase)); }
            catch { return false; }
        }

        // ---------------------------------------------------------------- the quit hotkey

        HotkeyButton quitKeyButton;

        /// <summary>The keys that close the game from inside it: launcher.ini's quit_hotkey, Alt+F4 when not set.</summary>
        Keys QuitKeys => QuitHotkey.Parse(Package.ReadIni(pkg.LauncherIni).TryGetValue("quit_hotkey", out string v) ? v : QuitHotkey.Default);

        void AddQuitHotkeySection(Action<Control> add)
        {
            add(SectionLabel(L.T("QUIT HOTKEY")));
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), Dock = DockStyle.Top };
            quitKeyButton = new HotkeyButton(QuitKeys) { Margin = new Padding(0) };
            quitKeyButton.Fit = text => new Size(TextRenderer.MeasureText(text, Theme.Z(Theme.Pick("Display Bold", 9.75f))).Width + S(52), S(44));
            quitKeyButton.Keys = quitKeyButton.Keys; // sized by Fit
            void Keep(Keys k)
            {
                try { Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string> { ["quit_hotkey"] = QuitHotkey.Format(k) }); }
                catch (Exception ex) { Log("launcher.ini: " + ex.Message); }
                if (game != null) WatchQuitKeys(); // the new keys from now on
            }
            quitKeyButton.Changed += (s, e) => Keep(quitKeyButton.Keys);
            var reset = Pill(L.T("DEFAULT"));
            reset.Margin = new Padding(S(12), 0, 0, 0);
            reset.Click += (s, e) => { quitKeyButton.Keys = QuitHotkey.Parse(QuitHotkey.Default); Keep(quitKeyButton.Keys); };
            row.Controls.Add(quitKeyButton);
            row.Controls.Add(reset);
            add(row);
            add(Note(darner ? L.T("Press it in the game to close the game the same way Stop does. Darner then keeps the shaders it compiled, so the next start is quicker. Click the button, then press the keys. Backspace turns it off. You lose any progress since your last save.")
                            : L.T("Press it in the game to close the game the same way Stop does. larp then keeps the shaders it compiled, so the next start is quicker. Click the button, then press the keys. Backspace turns it off. You lose any progress since your last save.")));
        }

        Control[] dilihRows;

        /// <summary>The larp-dilih box's text (launcher.ini's owned_addons), passed to the game as LARP_OWNED.</summary>
        string DilihBoxText()
        {
            Package.ReadIni(pkg.LauncherIni).TryGetValue("owned_addons", out string v);
            return (v ?? "").Trim();
        }

        /// <summary>A text box larp-dilih reads at the start; its README says what goes in it.</summary>
        void AddDilihSection(Action<Control> add)
        {
            var box = new TextBox
            {
                Dock = DockStyle.Fill, BackColor = Theme.Field, ForeColor = Theme.Text, BorderStyle = BorderStyle.None, Margin = new Padding(0),
                Text = DilihBoxText(), MaxLength = 2000,
            };
            bool changed = false;
            box.TextChanged += (s, e) =>
            {
                changed = true;
                try { Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string> { ["owned_addons"] = box.Text.Trim() }); }
                catch (Exception ex) { Log("launcher.ini: " + ex.Message); }
            };
            box.Leave += (s, e) => { if (changed) { changed = false; NoteGameRestart(); } };
            var field = Field(box, Pill("X").Height); // as tall as the fork box beside its Use button
            field.Dock = DockStyle.Top;
            field.Margin = new Padding(0, S(4), 0, S(4));
            var rows = new List<Control>
            {
                SectionLabel("LARP-DILIH"),
                field,
                Note(L.T("larp-dilih reads this box when the game starts. Its README says what goes in it.")),
                Link(L.T("Open larp-dilih's README"), () => OpenUrl("https://github.com/" + GitHub.DilihRepo + "#readme")),
            };
            foreach (var c in rows) add(c);
            dilihRows = rows.ToArray();
            ShowDilihRows();
        }

        /// <summary>Shows the larp-dilih box while larp-dilih is the installed larp.</summary>
        void ShowDilihRows()
        {
            if (dilihRows == null) return;
            bool dilih = !darner && ControlsWindow.OwnKeymap(pkg);
            foreach (var c in dilihRows) c.Visible = dilih;
        }

        /// <summary>Whether the frame rate larp writes after the game window's title stays there (launcher.ini's
        /// title_stats; off unless turned on).</summary>
        void AddTitleStatsSection(Action<Control> add)
        {
            add(SectionLabel(L.T("GAME WINDOW TITLE")));
            var box = new BoxCheck(L.T("Show the frame rate in the game window's title")) { Margin = new Padding(0, S(10), 0, S(4)) };
            box.Checked = Package.ReadIni(pkg.LauncherIni).TryGetValue("title_stats", out string v) && v == "1";
            box.CheckedChanged += (s, e) =>
            {
                try { Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string> { ["title_stats"] = box.Checked ? "1" : "0" }); }
                catch (Exception ex) { Log("launcher.ini: " + ex.Message); }
                GameWindow.ShowTitleStats = box.Checked; // a running game too, from its next title change
            };
            add(box);
            add(Note(L.T("larp and its forks write the frame rate, the time per frame and the draw calls after the game window's title, for example \"Grand Theft Auto VI | 60 fps 16.7 ms/frame\". Ignition takes that part out unless you turn this on.")));
        }

        bool watchingTaken; // QuitHotkey.Taken is followed once

        /// <summary>While the game runs: its quit keys, pressed in its window, close it gently; its hide-cursor keys hide
        /// the mouse pointer over it, or show it again.</summary>
        void WatchQuitKeys()
        {
            if (!watchingTaken)
            {
                watchingTaken = true;
                QuitHotkey.Taken += k =>
                {
                    Log("hotkeys: another program has " + QuitHotkey.Format(k) + " registered, so Ignition can't use it in the game");
                    SetStatus(L.F("Another program already uses {0}. Choose other keys for it in Settings.", QuitHotkey.Format(k)), Theme.Bad);
                };
            }
            try
            {
                HiddenCursor.Start(() => game); // already following the game: kept as it is
                MouseLock.Enabled = MouseLockWanted;
                MouseLock.Start(() => game);
                QuitHotkey.Start(new (Keys, Action)[]
                {
                    (QuitKeys, () =>
                    {
                        if (game == null || stopTimer != null) return; // already closing
                        Log("stop: the quit hotkey (" + QuitHotkey.Format(QuitKeys) + ") was pressed in the game");
                        CloseGameGently();
                    }),
                    (CursorKeys, () => { if (game != null) HiddenCursor.Toggle(); }),
                }, () => game, this);
            }
            catch (Exception ex) { Log("quit hotkey: " + ex.Message); }
        }

        // ---------------------------------------------------------------- the hide-cursor hotkey

        /// <summary>The keys that hide the mouse pointer over the game: launcher.ini's cursor_hotkey, Ctrl+H when not set.</summary>
        Keys CursorKeys => QuitHotkey.Parse(Package.ReadIni(pkg.LauncherIni).TryGetValue("cursor_hotkey", out string v) ? v : HiddenCursor.Default);

        void AddCursorHotkeySection(Action<Control> add)
        {
            add(SectionLabel(L.T("HIDE CURSOR HOTKEY")));
            var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0), Dock = DockStyle.Top };
            var keyButton = new HotkeyButton(CursorKeys) { Margin = new Padding(0) };
            keyButton.Fit = text => new Size(TextRenderer.MeasureText(text, Theme.Z(Theme.Pick("Display Bold", 9.75f))).Width + S(52), S(44));
            keyButton.Keys = keyButton.Keys; // sized by Fit
            void Keep(Keys k)
            {
                try { Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string> { ["cursor_hotkey"] = QuitHotkey.Format(k) }); }
                catch (Exception ex) { Log("launcher.ini: " + ex.Message); }
                if (game != null) WatchQuitKeys(); // the new keys from now on
            }
            keyButton.Changed += (s, e) => Keep(keyButton.Keys);
            var reset = Pill(L.T("DEFAULT"));
            reset.Margin = new Padding(S(12), 0, 0, 0);
            reset.Click += (s, e) => { keyButton.Keys = QuitHotkey.Parse(HiddenCursor.Default); Keep(keyButton.Keys); };
            row.Controls.Add(keyButton);
            row.Controls.Add(reset);
            add(row);
            add(Note(L.T("Press it in the game to hide the mouse pointer, and press it again to show it. The pointer comes back on its own when you switch to another window or the game closes. Click the button, then press the keys. Backspace turns it off.")));
        }

        // ---------------------------------------------------------------- the mouse lock

        /// <summary>launcher.ini's mouse_lock: on unless set to 0.</summary>
        bool MouseLockWanted => !(Package.ReadIni(pkg.LauncherIni).TryGetValue("mouse_lock", out string v) && v == "0");

        Label accountNote;

        /// <summary>Settings > ACCOUNTS: who plays now, and MANAGE ACCOUNTS (AccountsWindow.cs). Each account has its
        /// own saves and game settings (Accounts.cs).</summary>
        void AddAccountsSection(Action<Control> add)
        {
            add(SectionLabel(L.T("ACCOUNTS")));
            var manage = Pill(L.T("MANAGE ACCOUNTS"));
            manage.Click += (s, e) => OpenAccounts();
            add(manage);
            accountNote = Note("");
            add(accountNote);
            UpdateAccountNote();
        }

        void UpdateAccountNote() =>
            accountNote.Text = L.F("You play as {0}. Each account has its own saves and game settings.", Accounts.Current(pkg).Name);

        void OpenAccounts()
        {
            string before = Accounts.CurrentId(pkg);
            using (var w = new AccountsWindow(pkg, () => game != null)) w.ShowDialog(this);
            AccountsChanged(before);
        }

        /// <summary>The account button's menu: the accounts (a click switches to one), then Manage accounts.</summary>
        void ShowAccountMenu()
        {
            if (HoverMenu.IsOpen) { HoverMenu.CloseOpen(); return; }
            var all = Accounts.All(pkg);
            string now = Accounts.CurrentId(pkg);
            var choices = all.Select(a => a.Name).Concat(new[] { L.T("Manage accounts…") }).ToArray();
            var pictures = all.Select(a => Accounts.Picture(a)).ToArray(); // null: the first letter of the name
            HoverMenu.Show(accountButton, choices, all.FindIndex(a => a.Id == now), false, i =>
            {
                if (i >= all.Count) { OpenAccounts(); return; }
                if (all[i].Id == now) return;
                if (game != null) { Dialog.Show(this, L.T("Accounts"), L.T("Stop the game first, then switch accounts.")); return; }
                try { Accounts.Use(pkg, all[i].Id); }
                catch (Exception ex) { Log("launcher.ini: " + ex.Message); return; }
                AccountsChanged(now);
            },
            icon: (g, i, r) => { if (i < all.Count) AccountPicture.Draw(g, r, pictures[i], all[i].Name, accountButton.DeviceDpi); },
            closed: () => { foreach (var p in pictures) p?.Dispose(); });
        }

        /// <summary>After the accounts changed: the button, the notes, and the Saves tab when it shows.</summary>
        void AccountsChanged(string before)
        {
            accountButton.Show(Accounts.Current(pkg));
            UpdateAccountNote();
            UpdateBackupNote();
            if (Accounts.CurrentId(pkg) == before) return;
            Log("account: now " + Accounts.Current(pkg).Name + ", saves in " + pkg.DataDir);
            if (currentPage == tabSaves) savesPage.Opened();
        }

        void AddMouseLockSection(Action<Control> add)
        {
            add(SectionLabel(L.T("MOUSE LOCK")));
            var box = new BoxCheck(L.T("Keep the mouse inside the game window")) { Margin = new Padding(0, S(10), 0, S(4)) };
            box.Checked = MouseLockWanted;
            box.CheckedChanged += (s, e) =>
            {
                try { Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string> { ["mouse_lock"] = box.Checked ? "1" : "0" }); }
                catch (Exception ex) { Log("launcher.ini: " + ex.Message); }
                MouseLock.Enabled = box.Checked; // a running game too
            };
            add(box);
            add(Note(L.T("When you click into the game, the mouse pointer stays inside its window and can't slip onto another screen. Alt+Tab or the Windows key lets it go.")));
        }

        // ---------------------------------------------------------------- shader stutter

        BoxCheck smoothBox;

        /// <summary>larp's count at the end of its shader hold ("pipelines: every queued one is made"): how many it
        /// made, how many came from the cache, and how many it compiled anew.</summary>
        (long Made, long Loaded, long Compiled)? lastShaderSummary;

        static long Field(string line, string name)
        {
            var m = System.Text.RegularExpressions.Regex.Match(line, @"\b" + name + @"=(\d+)");
            return m.Success && long.TryParse(m.Groups[1].Value, out long v) ? v : -1;
        }

        /// <summary>Takes larp's count from its log line (off the UI thread), and keeps it with the larp build and the
        /// driver it was made for.</summary>
        void NoteShaderSummary(string line)
        {
            line = System.Text.RegularExpressions.Regex.Replace(line, "\u001b\\[[0-9;]*m", ""); // the log's colors
            long made = Field(line, "made"), loaded = Field(line, "loaded_with_blob"), compiled = Field(line, "created_without_blob");
            if (made < 0 || loaded < 0 || compiled < 0) return;
            lastShaderSummary = (made, loaded, compiled);
            try
            {
                BeginInvoke((Action)(() =>
                {
                    try
                    {
                        Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string>
                        {
                            ["shaders_made"] = made.ToString(),
                            ["shaders_for"] = ShaderKey(),
                        });
                    }
                    catch (Exception ex) { Log("launcher.ini: " + ex.Message); }
                }));
            }
            catch { }
        }

        /// <summary>What a compiled cache is good for: this larp build and this graphics driver.</summary>
        string ShaderKey() => pkg.BuildInfo() + " | " + (Tools.MainGpu(Tools.Gpus())?.DriverVersion ?? "");

        void ForgetShaderSummary()
        {
            try { Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string> { ["shaders_made"] = "", ["shaders_for"] = "" }); }
            catch { }
        }

        /// <summary>Before Prepare shaders: when the last start already had every shader in the cache, for this larp and
        /// driver, there is nothing to compile, and this says so first.</summary>
        bool AskPrepareShaders()
        {
            lastShaderSummary = null;
            var ini = Package.ReadIni(pkg.LauncherIni);
            if (!ini.TryGetValue("shaders_made", out string m) || !long.TryParse(m, out long made) || made <= 0) return true;
            if (!ini.TryGetValue("shaders_for", out string key) || key != ShaderKey()) return true;
            if (!Directory.Exists(pkg.CacheDir)) return true;
            return Dialog.Show(this, L.T("The shaders are compiled already"),
                L.F("The last start found all {0} of the game's shaders in the cache for this larp and this graphics driver, so there's nothing to compile. Each start loads them from the cache. larp compiles them again after a larp or driver update, or after you clear the cache.", made.ToString("N0")),
                new[] { L.T("Cancel"), L.T("Run it anyway") }) == 1;
        }
        PillButton prepareButton;
        bool preloading; // the game is running only to compile its shaders (LARP_PRELOAD)

        /// <summary>Under SHADER CACHE: Prepare shaders (compiles what cache\ knows ahead, then ends), the smoother
        /// loading switch, and a warning when cache\ is on a hard disk.</summary>
        void AddStutterSection(Action<Control> add)
        {
            if (darner)
            {
                // Darner prepares every shader itself at the first start of each version; only the disk is left to say
                if (Tools.OnHardDisk(pkg.CacheDir) == true)
                {
                    add(SectionLabel(L.T("STUTTERING")));
                    var hdd = Note(L.T("Darner's shader cache is on a hard disk instead of an SSD, so loading shaders from it stutters a lot more. In the game, F1 > TOOLS > SHADER CACHE FOLDER moves it to an SSD."));
                    hdd.ForeColor = Theme.Accent;
                    add(hdd);
                }
                return;
            }
            add(SectionLabel(L.T("STUTTERING")));
            prepareButton = Pill(L.T("PREPARE SHADERS"));
            prepareButton.Click += (s, e) => { if (game == null && AskPrepareShaders()) Launch(preload: true); };
            add(prepareButton);
            add(Note(L.T("This compiles every shader the game makes while it loads, without playing, then closes. It only has work to do after a larp or graphics driver update, or after you clear the cache. Otherwise every start loads them all from the cache, and this one does as well.")));
            smoothBox = new BoxCheck(L.T("Smoother shader loading")) { Margin = new Padding(0, S(10), 0, S(4)) };
            smoothBox.Checked = Package.ReadIni(pkg.LauncherIni).TryGetValue("smooth_shaders", out string v) && v == "1";
            smoothBox.CheckedChanged += (s, e) =>
            {
                try { Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string> { ["smooth_shaders"] = smoothBox.Checked ? "1" : "0" }); }
                catch (Exception ex) { Log("launcher.ini: " + ex.Message); }
                NoteGameRestart();
            };
            add(smoothBox);
            add(Note(L.T("A frame waits a moment for a shader that's still compiling instead of skipping it. You get fewer long freezes and a few short hitches instead.")));
            if (Tools.OnHardDisk(pkg.CacheDir) == true)
            {
                var w = Note(L.T("The larp folder is on a hard disk instead of an SSD, so loading shaders from it stutters a lot more. Move the larp folder (with cache and data) to an SSD."));
                w.ForeColor = Theme.Accent;
                add(w);
            }
        }

        void OpenChangelog()
        {
            using (var w = new ChangelogWindow())
                WithPresence(L.T("Reading the changelog"), () => w.ShowDialog(this));
        }

        void OpenControlsWindow()
        {
            using (var w = new ControlsWindow(pkg))
            {
                WithPresence(L.T("Changing the controls"), () => w.ShowDialog(this));
                if (w.Saved) { SetStatus(game != null ? L.T("Controls saved. The game uses them the next time it starts.") : L.T("Controls saved."), Theme.Good); NoteGameRestart(); }
            }
        }
    }
}
