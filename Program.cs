// Ignition, a launcher for larp: a window over what configure.cmd, series-x.cmd, series-s.cmd and options.ini do.
//
// It lives next to bin\ (the package's folder). It writes the same files the scripts read
// (game-dir.txt, options.ini), so the .cmd files keep working, and starts bin\larp.exe the way
// bin\launch.ps1 does: same switches, same LARP_* variables, output into logs\play.log.
// Its own choices (Series X or S, the intro video) are kept in launcher.ini; the picture behind
// the Play page is background.jpg or background.png in the package's folder, if there is one.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Ignition
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            // Windows lets a .NET app open two connections to a site at a time: with two downloads from GitHub running, a
            // third waited for its turn until it timed out. Set before anything connects, as a site keeps the limit it starts with
            System.Net.ServicePointManager.DefaultConnectionLimit = 16;
            StartJitProfile();
            WarmUpFonts();
            // a crash of the launcher itself is written to logs\launcher-crash.log (next to bin\), for a bug report
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            void Report(object ex)
            {
                try
                {
                    string dir = Path.Combine(Package.FindRoot() ?? Path.GetDirectoryName(typeof(Package).Assembly.Location), "logs");
                    Directory.CreateDirectory(dir);
                    File.AppendAllText(Path.Combine(dir, "launcher-crash.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " Ignition " + GitHub.IgnitionVersion + "\r\n" + ex + "\r\n\r\n");
                }
                catch { }
            }
            Application.ThreadException += (s, e) =>
            {
                Report(e.Exception);
                MessageBox.Show(L.T("Ignition ran into a problem and has to close. logs\\launcher-crash.log says what happened.") + "\n\n" + e.Exception.Message, "Ignition");
                Environment.Exit(1);
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                // a problem off the window's thread ends Ignition too: said, so it doesn't just vanish
                Report(e.ExceptionObject);
                if (!e.IsTerminating) return;
                try
                {
                    MessageBox.Show(L.T("Ignition ran into a problem and has to close. logs\\launcher-crash.log says what happened.") + "\n\n"
                                    + ((e.ExceptionObject as Exception)?.Message ?? Convert.ToString(e.ExceptionObject)), "Ignition");
                }
                catch { }
            };
            System.Threading.Tasks.Task.Run(() => GitHub.CleanupOldLauncher()); // the launcher a self-update replaced
            Native.SetProcessAppId();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            // WinForms' own default font (what a control has before it is given one) is looked up by name, which
            // makes System.Drawing list every font on the PC: over 3 seconds with thousands installed, before the
            // window could show. The launcher's own font takes its place.
            try
            {
                typeof(Control).GetField("defaultFont", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)
                    ?.SetValue(null, Theme.Body);
            }
            catch { }

            string root = Package.FindRoot();
            string LanguageIn(string r) =>
                r != null && Package.ReadIni(Path.Combine(r, "launcher.ini")).TryGetValue("language", out string code) ? code : null;
            L.Load(LanguageIn(root));
            bool fresh = false;
            string Arg(string name) => Environment.GetCommandLineArgs().Skip(1).Where(a => a.StartsWith(name + "=", StringComparison.OrdinalIgnoreCase))
                                                   .Select(a => a.Substring(name.Length + 1)).FirstOrDefault();
            string movedFrom = Arg(SetupWindow.MovedArg);
            if (movedFrom != null) SetupWindow.DeleteMovedFrom(movedFrom);
            if (root == null)
            {
                // no larp here yet: install it from a larp.zip next to the launcher, then carry on as usual
                string here = Path.GetDirectoryName(typeof(Package).Assembly.Location);
                using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) Theme.Zoom = Theme.ScreenZoom(Screen.FromPoint(Cursor.Position), (int)g.DpiX);
                using (var setup = new SetupWindow(here) { InstallFrom = Arg(SetupWindow.InstallArg), DownloadRepo = Arg(SetupWindow.DownloadArg) })
                {
                    Application.Run(setup);
                    if (!setup.Installed) return;
                    fresh = true;
                }
                Theme.Zoom = 1f; // the main window is built at 1 and grows to its own
                root = Package.FindRoot();
                if (root == null) return;
            }
            var pkg = new Package(root);
            // a new install takes the player's settings and saves from the install used before; every start is noted
            string carried = null;
            if (fresh) try { carried = Carry.Over(pkg, null); } catch { }
            Carry.Note(root);
            if (carried != null) pkg = new Package(root); // launcher.ini may say more now
            pkg.WriteDefaultArt();
            // mods installed by an older Ignition get its fixed files (the ViceHook bridge) as soon as this one opens,
            // also for a game started from larp's own scripts later (the game's own copy is in use while it runs)
            try { new ModInstaller(pkg, () => null).RefreshBundled(); } catch { }
            try { HiddenCursor.Show(); } catch { } // pointers a crash left blank
            try { ModsHold.Release(pkg); } catch { } // a start without mods the launcher was closed during
            bool play = !fresh && Environment.GetCommandLineArgs().Skip(1).Any(a => a.Equals(Tools.PlayArg, StringComparison.OrdinalIgnoreCase));
            if (carried != null) L.Load(LanguageIn(root)); // the language chosen in the other install
            var form = new MainForm(pkg) { FreshInstall = fresh, Headless = play, CarriedFrom = carried };
            string reopen = Environment.GetCommandLineArgs().Skip(1).FirstOrDefault(a => a.StartsWith(Tools.ReopenArg + "=", StringComparison.OrdinalIgnoreCase));
            if (!play && reopen != null && MainForm.ParseReopen(reopen.Substring(Tools.ReopenArg.Length + 1), out var at, out bool max))
            {
                form.ReopenAt = at;
                form.ReopenMaximized = max;
            }
            Application.Run(form);
        }

        /// <summary>The first look-up of a Windows font (the menu font every dropdown asks for) makes GDI+ read every
        /// installed font, seconds with thousands of them. Done here on a background thread, it no longer freezes the
        /// window at the first click on a dropdown or menu.</summary>
        static void WarmUpFonts() =>
            new System.Threading.Thread(() => { try { System.Drawing.SystemFonts.MenuFont.Dispose(); } catch { } })
            { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal }.Start();

        /// <summary>The launcher isn't precompiled, so its code is compiled as it first runs, which was a good part of
        /// the wait for the window. .NET can note what a start compiles and, on the next start, compile it ahead on
        /// the other cores. The note is kept in %LOCALAPPDATA%\Ignition (not in the package's folder).</summary>
        static void StartJitProfile()
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ignition");
                Directory.CreateDirectory(dir);
                System.Runtime.ProfileOptimization.SetProfileRoot(dir);
                System.Runtime.ProfileOptimization.StartProfile("startup.jit");
            }
            catch { }
        }
    }

    /// <summary>The package's folder and the files in it the launcher reads and writes.</summary>
    sealed class Package
    {
        public const string GameExeName = "game_scarlett_master.exe";
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        static readonly string[] BackgroundExts = { ".jpg", ".jpeg", ".png", ".bmp" };

        public readonly string Root;
        public string Bin => Path.Combine(Root, "bin");
        public string LarpExe => Path.Combine(Bin, "larp.exe");
        public string GameDirFile => Path.Combine(Root, "game-dir.txt");
        public string OptionsIni => Path.Combine(Root, "options.ini");
        public string LauncherIni => Path.Combine(Root, "launcher.ini");
        /// <summary>Darner, the other translation layer: darner\darner.exe, and the release it came from.</summary>
        public string DarnerDir => Path.Combine(Root, "darner");
        public string DarnerExe => Path.Combine(DarnerDir, Darner.ExeName);
        public string DarnerVersionFile => Path.Combine(DarnerDir, "version.txt");
        /// <summary>The translation layer the game starts with, "larp" or "darner" (launcher.ini's layer), chosen in
        /// Settings; Ignition starts again to change it, so it stays the same while it runs.</summary>
        public readonly string Layer;
        public bool IsDarner => Layer == "darner";
        /// <summary>The layer's own exe: bin\larp.exe or darner\darner.exe.</summary>
        public string LayerExe => IsDarner ? DarnerExe : LarpExe;
        /// <summary>The shaders and the game's saves: in the package's folder for larp, in Darner's own folder for Darner.</summary>
        public string CacheDir => IsDarner ? Darner.CacheDir() : Path.Combine(Root, "cache");
        public string DataDir => Accounts.DataDir(this, IsDarner ? Darner.DataDir() : Path.Combine(Root, "data")); // the account's own (Accounts.cs)
        public string LogsDir => Path.Combine(Root, "logs");
        public string LogFile => Path.Combine(LogsDir, "play.log");
        public string BuildFile => Path.Combine(Root, "BUILD.txt");
        public string ReadmeFile => Path.Combine(Root, "README.txt");
        /// <summary>The launcher's pictures and fonts: assets\backgrounds, assets\fonts, assets\logos.</summary>
        public string AssetsDir => Path.Combine(Root, "assets");

        /// <summary>A file or folder under assets\ (where the launcher keeps them), or where an unpacked package
        /// that has not been tidied has it (loose in the package's folder), whichever is there.</summary>
        public static string Asset(string root, string sub, string name = null)
        {
            if (root == null) return null;
            string[] tidy = name == null ? new[] { root, "assets", sub } : new[] { root, "assets", sub, name };
            string loose = name == null ? Path.Combine(root, sub) : Path.Combine(root, name);
            string a = Path.Combine(tidy);
            return (name == null ? Directory.Exists(a) : File.Exists(a)) || !(name == null ? Directory.Exists(loose) : File.Exists(loose)) ? a : loose;
        }

        public Package(string root)
        {
            Root = root;
            Layer = LayerIn(root);
        }

        Package(string root, string layer) { Root = root; Layer = layer; }

        /// <summary>The package as larp sees it, whichever layer is chosen: a larp update deals with bin's mods.</summary>
        public Package Larp => IsDarner ? new Package(Root, "larp") : this;

        /// <summary>Where VISE and ReShade go: beside the layer's exe (bin\ for larp, darner\ for Darner), which loads
        /// their xinput1_4.dll and dxgi.dll.</summary>
        public string ModBin => IsDarner ? DarnerDir : Bin;
        /// <summary>The folder the layer loads mods from by itself: larp's mods\ (ViceHook mods, loaded through VISE's
        /// bridge) or Darner's %LOCALAPPDATA%\darner\mods, every DLL of which Darner loads at start.</summary>
        public string ModsFolder => IsDarner ? Path.Combine(Darner.Home(), "mods") : Path.Combine(Root, "mods");
        /// <summary>A launcher.ini key of Mods, kept apart for each layer (Darner's start with darner_).</summary>
        public string ModKey(string key) => IsDarner ? "darner_" + key : key;

        /// <summary>launcher.ini's layer; without one, larp, or Darner when only Darner is there.</summary>
        static string LayerIn(string root)
        {
            string v = "";
            try { v = ReadIni(Path.Combine(root, "launcher.ini")).TryGetValue("layer", out string s) ? s.Trim().ToLowerInvariant() : ""; }
            catch { }
            if (v == "darner" || v == "larp") return v;
            return !File.Exists(Path.Combine(root, "bin", "larp.exe")) && File.Exists(Path.Combine(root, "darner", Darner.ExeName)) ? "darner" : "larp";
        }

        /// <summary>The artwork built into the launcher (art\backgrounds, art\logos), written into assets\ where the
        /// package has none, so the launcher can be handed on alone. The backgrounds are written only when there is
        /// no backgrounds folder at all: an emptied one is a choice (the single picture instead), and is kept.
        /// A logo is written only when that file is missing. Nothing already there is overwritten.</summary>
        public void WriteDefaultArt()
        {
            try
            {
                // fonts are never included (Helvetica Now is a commercial font): the folder is made, empty, so it is
                // clear where to put them; the launcher uses whatever is put there
                if (!Directory.Exists(Asset(Root, "fonts"))) Directory.CreateDirectory(Path.Combine(AssetsDir, "fonts"));
                var asm = typeof(Package).Assembly;
                var names = asm.GetManifestResourceNames().Where(n => n.StartsWith("art/", StringComparison.Ordinal)).ToList();
                bool needBackgrounds = !Directory.Exists(Asset(Root, "backgrounds"));
                foreach (string res in names)
                {
                    string[] parts = res.Substring(4).Replace('\\', '/').Split('/');
                    if (parts.Length != 2) continue;
                    string group = parts[0], name = parts[1], dest;
                    if (group == "backgrounds")
                    {
                        if (!needBackgrounds) continue;
                        dest = Path.Combine(AssetsDir, "backgrounds", name);
                    }
                    else if (group == "logos")
                    {
                        if (File.Exists(Asset(Root, "logos", name))) continue;
                        dest = Path.Combine(AssetsDir, "logos", name);
                    }
                    else continue;
                    if (File.Exists(dest)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    using (var s = asm.GetManifestResourceStream(res))
                    using (var f = File.Create(dest + ".new"))
                        s.CopyTo(f);
                    File.Move(dest + ".new", dest);
                }
                if (needBackgrounds) try { File.WriteAllText(Path.Combine(AssetsDir, "backgrounds", FetchMarker), ""); } catch { }
                FetchBackgrounds();
            }
            catch { } // the launcher works without them (the default picture, no logos)
        }

        /// <summary>In assets\backgrounds while the rest of the default backgrounds are still to come from GitHub.</summary>
        const string FetchMarker = ".fetching";

        /// <summary>The default backgrounds beyond the one built in, from the repository's art\backgrounds, in the
        /// background; tried again at each start until they are all there. Taking the folder over (deleting the marker
        /// or the folder) stops it.</summary>
        void FetchBackgrounds()
        {
            string dir = Path.Combine(AssetsDir, "backgrounds"), marker = Path.Combine(dir, FetchMarker);
            if (!File.Exists(marker)) return;
            new System.Threading.Thread(() =>
            {
                bool all = true;
                for (int i = 1; i <= 12; i++)
                {
                    string name = "background" + i + ".jpg", dest = Path.Combine(dir, name);
                    if (File.Exists(dest)) continue;
                    try
                    {
                        byte[] bytes = ModCatalog.GetBytes("https://raw.githubusercontent.com/" + GitHub.IgnitionRepo + "/main/art/backgrounds/" + name);
                        if (!File.Exists(marker)) return; // the folder was taken over meanwhile
                        File.WriteAllBytes(dest + ".new", bytes);
                        File.Move(dest + ".new", dest);
                    }
                    catch { all = false; }
                }
                if (all) try { File.Delete(marker); } catch { }
            }) { IsBackground = true, Priority = System.Threading.ThreadPriority.BelowNormal }.Start();
        }

        /// <summary>The launcher's own folder if bin\larp.exe or darner\darner.exe is under it, or its parent when run from bin\.</summary>
        public static string FindRoot()
        {
            string dir = Path.GetDirectoryName(typeof(Package).Assembly.Location);
            if (File.Exists(Path.Combine(dir, "bin", "larp.exe")) || File.Exists(Path.Combine(dir, "darner", Darner.ExeName))) return dir;
            string parent = Path.GetDirectoryName(dir);
            if (parent != null && File.Exists(Path.Combine(dir, "larp.exe"))) return parent;
            return null;
        }

        public static bool IsGameDir(string dir) =>
            !string.IsNullOrWhiteSpace(dir) && File.Exists(Path.Combine(dir, GameExeName));

        public string ReadGameDir()
        {
            if (!File.Exists(GameDirFile)) return "";
            string first = File.ReadAllLines(GameDirFile).FirstOrDefault() ?? "";
            return first.Trim().Trim('﻿').Trim('"');
        }

        public void WriteGameDir(string dir) => File.WriteAllText(GameDirFile, dir + "\r\n", Utf8);

        public string BuildInfo()
        {
            try
            {
                if (!File.Exists(BuildFile)) return "";
                var lines = File.ReadAllLines(BuildFile);
                string first = (lines.FirstOrDefault() ?? "").Trim();
                // Ignition 1.9.2-1 and older didn't know larpcity's "LarpCity v1.2.4 - ..." line as larp's, so it took
                // larp's own FULL zips for a fork and wrote a fork line above larp's. Such a file gets larp's line back.
                if (PackageUpdate.ForkName(first) != null && GitHub.IsLarpZip(PackageUpdate.ForkZip(first)))
                {
                    int own = Array.FindIndex(lines, 1, l => PackageUpdate.LarpVersion(l.Trim()) != null);
                    if (own > 0)
                    {
                        File.WriteAllLines(BuildFile, lines.Skip(own), Utf8);
                        return lines[own].Trim();
                    }
                }
                return first;
            }
            catch { return ""; }
        }

        /// <summary>The pictures in the backgrounds folder, for the slideshow (sorted by name).</summary>
        public string[] SlideshowFiles()
        {
            string dir = Asset(Root, "backgrounds");
            try
            {
                return Directory.Exists(dir)
                    ? Directory.GetFiles(dir).Where(f => BackgroundExts.Contains(Path.GetExtension(f).ToLowerInvariant()))
                               .OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToArray()
                    : new string[0];
            }
            catch { return new string[0]; }
        }

        /// <summary>background.jpg (or .png, .jpeg, .bmp) in the package's folder, or null.</summary>
        public string BackgroundFile =>
            BackgroundExts.SelectMany(e => new[] { Path.Combine(AssetsDir, "background" + e), Path.Combine(Root, "background" + e) })
                          .FirstOrDefault(File.Exists);

        /// <summary>Copies a picture in as the background, in place of any earlier one.</summary>
        public void SetBackground(string source)
        {
            string ext = Path.GetExtension(source).ToLowerInvariant();
            if (!BackgroundExts.Contains(ext)) throw new InvalidOperationException("Pick a .jpg, .png or .bmp picture.");
            Directory.CreateDirectory(AssetsDir);
            string target = Path.Combine(AssetsDir, "background" + ext);
            if (!string.Equals(Path.GetFullPath(source), target, StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(source, target + ".new", true);
                RemoveBackground();
                File.Move(target + ".new", target);
            }
        }

        public void RemoveBackground()
        {
            foreach (string e in BackgroundExts)
            {
                foreach (string f in new[] { Path.Combine(AssetsDir, "background" + e), Path.Combine(Root, "background" + e) })
                    if (File.Exists(f)) File.Delete(f);
            }
        }

        // `key = value` lines, `;` or `#` starts a comment: as bin\launch.ps1 reads them.
        public static Dictionary<string, string> ReadIni(string path)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(path)) return d;
            foreach (string line in File.ReadAllLines(path))
            {
                string t = Regex.Replace(line, "[;#].*$", "").Trim();
                int eq = t.IndexOf('=');
                if (eq <= 0) continue;
                d[t.Substring(0, eq).Trim()] = t.Substring(eq + 1).Trim();
            }
            return d;
        }

        /// <summary>Sets keys in an ini file in place: its comments and other lines are kept.</summary>
        public static void WriteIni(string path, IDictionary<string, string> values)
        {
            var lines = File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();
            foreach (var kv in values)
            {
                var rx = new Regex(@"^\s*" + Regex.Escape(kv.Key) + @"\s*=", RegexOptions.IgnoreCase);
                int i = lines.FindIndex(l => rx.IsMatch(l));
                string line = kv.Key + " = " + kv.Value;
                if (i >= 0) lines[i] = line; else lines.Add(line);
            }
            File.WriteAllText(path, string.Join("\r\n", lines) + "\r\n", Utf8);
        }
    }
}
