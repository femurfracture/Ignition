// The game's own graphics options in Settings > Graphics: written into larp's settings file, data\<title id>\
// settings.ini, which larp makes with every option at "default" the first time the game runs and reads when it
// starts. The [picture] options are ones larp knows work; the [untested] ones (shadows, ray tracing, reflections …)
// are the game's own quality settings, which larp passes on without knowing what each changes.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace Ignition
{
    partial class MainForm
    {
        /// <summary>What a value of an option is called: a render or grass distance as a percentage of the game's own.</summary>
        static string ValueName(LarpSettings.Option o, string v) =>
            v == "default" ? L.T("Default")
            : (o.Key == "object_detail_distance" || o.Key == "grass_lod") && double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double d) ? (d * 100).ToString("0", System.Globalization.CultureInfo.InvariantCulture) + " %"
            : ValueNames.TryGetValue(v, out string n) ? L.T(n) : v;

        static readonly Dictionary<string, string> ValueNames = new Dictionary<string, string>
        {
            ["off"] = "Off", ["on"] = "On", ["boost"] = "Boost", ["dlss"] = "DLSS", ["fsr"] = "FSR",
            ["quality"] = "Quality", ["balanced"] = "Balanced", ["performance"] = "Performance", ["ultra performance"] = "Ultra perf.",
            ["full"] = "Full", ["1 level down"] = "1 level down", ["2 levels down"] = "2 levels down",
            ["low"] = "Low", ["medium"] = "Medium", ["high"] = "High", ["ultra"] = "Ultra",
            ["native"] = "Native", ["ultra quality"] = "Ultra quality", ["centered"] = "Centered", ["screen edges"] = "Screen edges",
            ["dlaa"] = "DLAA", ["dittosr"] = "DittoSR", ["mvfg"] = "MVFG", ["ditto"] = "DittoSR", ["dynamic"] = "Dynamic",
        };

        readonly List<Control> gameOptionRows = new List<Control>();
        /// <summary>Locks larp's graphics settings while the game runs, and reads them again after (null without them).</summary>
        Action<bool> gameGraphicsRunning;

        /// <summary>larp's settings file: data\&lt;title id&gt;\settings.ini, or where it will be (null before the first run).</summary>
        string GameSettingsFile()
        {
            try
            {
                if (!Directory.Exists(pkg.DataDir)) return null;
                var dirs = Directory.GetDirectories(pkg.DataDir)
                    .Where(d => Path.GetFileName(d).Length == 8 && (File.Exists(Path.Combine(d, "settings.ini")) || Directory.Exists(Path.Combine(d, "storage"))))
                    .ToList();
                var withFile = dirs.FirstOrDefault(d => File.Exists(Path.Combine(d, "settings.ini")));
                var dir = withFile ?? dirs.FirstOrDefault();
                return dir == null ? null : Path.Combine(dir, "settings.ini");
            }
            catch { return null; }
        }

        // Ignition installs vodka.exe as larp.exe. Its companion launcher or the installed
        // fork's BUILD.txt identifies it even after a local install (no GitHub selection).
        // Tequila, a fork of VODKA, has the same settings, sizes and switches.
        bool VodkaGraphics() => !pkg.IsDarner && (IsBuild("vodka") || IsBuild("tequila"));

        bool IsBuild(string name) => File.Exists(Path.Combine(pkg.Bin, name + "-launcher.exe"))
            || Regex.IsMatch(PackageUpdate.ForkName(pkg.BuildInfo()) ?? "", "^" + name + @"(?:$|[\s._-])", RegexOptions.IgnoreCase);

        /// <summary>A text about VODKA, with Tequila's name in it when that is the build installed.</summary>
        string VodkaText(string text) => IsBuild("tequila") ? text.Replace("VODKA", "Tequila").Replace("System > Runtimes", "Runtimes") : text;

        string VodkaResolution()
        {
            if (!VodkaGraphics() || !ReadSectioned(GameSettingsFile()).TryGetValue("picture/resolution", out string value))
                return null;
            return LarpSettings.VodkaResolutions.FirstOrDefault(r => r.Equals(value, StringComparison.OrdinalIgnoreCase));
        }

        internal static Dictionary<string, string> ReadSectioned(string file)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (file == null || !File.Exists(file)) return d;
            string sec = "";
            foreach (var raw in File.ReadAllLines(file))
            {
                var t = raw.Trim();
                if (t.StartsWith("[") && t.EndsWith("]")) { sec = t.Substring(1, t.Length - 2).Trim(); continue; }
                if (t.Length == 0 || t[0] == ';' || t[0] == '#') continue;
                int eq = t.IndexOf('=');
                if (eq < 0) continue;
                string v = t.Substring(eq + 1).Split(';', '#')[0].Trim();
                d[sec + "/" + t.Substring(0, eq).Trim()] = v;
            }
            return d;
        }

        /// <summary>Sets one option, keeping the file's other lines and comments.</summary>
        internal static void WriteSectioned(string file, string section, string key, string value)
        {
            var lines = File.Exists(file) ? File.ReadAllLines(file).ToList() : new List<string>();
            // ReadSectioned takes the last value, including in a repeated section.
            int head = lines.FindLastIndex(l => l.Trim().Equals("[" + section + "]", StringComparison.OrdinalIgnoreCase));
            if (head < 0) { lines.Add(""); lines.Add("[" + section + "]"); lines.Add(key + " = " + value); }
            else
            {
                int end = lines.FindIndex(head + 1, l => l.Trim().StartsWith("["));
                if (end < 0) end = lines.Count;
                int at = -1;
                for (int i = end - 1; i > head; i--)
                {
                    var t = lines[i].Trim();
                    int eq = t.IndexOf('=');
                    if (t.Length > 0 && t[0] != ';' && t[0] != '#' && eq > 0 && t.Substring(0, eq).Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) { at = i; break; }
                }
                if (at >= 0) lines[at] = key + " = " + value;
                else
                {
                    while (end > head + 1 && lines[end - 1].Trim().Length == 0) end--; // before the blank lines at its end
                    lines.Insert(end, key + " = " + value);
                }
            }
            File.WriteAllLines(file, lines);
        }

        /// <summary>The option's name on the left, its choices on the right, one line.</summary>
        TableLayoutPanel OptionRow(string name, Control seg)
        {
            var row = new TableLayoutPanel { ColumnCount = 2, RowCount = 1, Dock = DockStyle.Top, Height = S(44), Margin = new Padding(0, 0, 0, S(6)) };
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(190)));
            row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            row.Controls.Add(new Label
            {
                Text = name, AutoSize = false, Dock = DockStyle.Fill, TextAlign = System.Drawing.ContentAlignment.MiddleLeft,
                ForeColor = Theme.Text, Font = Theme.Body, Margin = new Padding(S(1), 0, S(8), 0), UseMnemonic = false,
            }, 0, 0);
            seg.Dock = DockStyle.Fill; seg.Margin = new Padding(0, S(3), 0, S(3));
            row.Controls.Add(seg, 1, 0);
            return row;
        }

        /// <summary>The notes under a group's title.</summary>
        static string GroupNote(string group, bool tested)
        {
            switch (group)
            {
                case "picture": return "Options larp knows work. Default leaves the game's own.";
                case "framegen": return "Frame generation adds frames between the game's own: smoother, with a little more delay.";
                case "distance": return "How far away things keep their detail, as a part of the game's own distance.";
                case "quality": return "The game's own quality levels.";
                case "shadows": return "The game itself has no Off for sun shadows, light shadows and ray tracing: Low is the least it does. Lowest sets every one of them to Low and switches the others off.";
                case "reflections": return "The game has no Off for reflections and mirrors either: Low is the least. Water reflections can be switched off.";
                case "effects": return tested ? "Motion blur is the game's own." : null;
                case "textures": return tested ? "Texture detail lowers what larp asks the card for: less video memory, softer textures." : "The game's own texture settings.";
                default: return null;
            }
        }

        /// <summary>An option's value in larp's settings file, under its key or the key an older larp gave it.</summary>
        static string Cur(Dictionary<string, string> read, LarpSettings.Option o) =>
            read.TryGetValue(o.Section + "/" + o.Key, out string v) ? v
            : LarpSettings.OldKeys.TryGetValue(o.Key, out string old) && read.TryGetValue(o.Section + "/" + old, out v) ? v
            : "default";

        /// <summary>Sets an option under the key the file already has for it: an older larp's file keeps its old key, which
        /// larp 1.2.4 still reads and an older larp needs.</summary>
        static void WriteOption(string file, LarpSettings.Option o, string value)
        {
            var read = ReadSectioned(file);
            string key = LarpSettings.OldKeys.TryGetValue(o.Key, out string old) && !read.ContainsKey(o.Section + "/" + o.Key)
                         && read.ContainsKey(o.Section + "/" + old) ? old : o.Key;
            WriteSectioned(file, o.Section, key, value);
        }

        /// <summary>A line under an option on what it does.</summary>
        Label Hint(string text) => new Label
        {
            Text = text, Font = Theme.Small, ForeColor = Theme.DialogText, AutoSize = true, UseMnemonic = false,
            MaximumSize = new System.Drawing.Size(S(660), 0), Margin = new Padding(S(1), 0, 0, S(12)),
        };

        /// <summary>Each side of the render size, as a part of the screen's, in an upscaler mode (larp's upscaler_mode).</summary>
        static double ModeScale(string mode)
        {
            switch (mode)
            {
                case "native":
                case "dlaa": return 1;
                case "ultra quality": return 0.77;
                case "quality": return 2 / 3.0;
                case "balanced": return 0.58;
                case "ultra performance": return 1 / 3.0;
                default: return 0.5;
            }
        }

        /// <summary>The cards of the upscaler or frame generator: who makes each, what it does, and whether it runs here.</summary>
        static OptionCards.Card[] UpscalerCards(string key, string[] values, List<Hardware.Feature> features, string byDefault, bool kelvaroq)
        {
            string Ready(string v)
            {
                var name = key == "upscaler"
                    ? (v == "dlss" ? "DLSS upscaling" : v == "fsr" ? "FSR upscaling" : v == "dittosr" ? "DittoSR upscaling" : null)
                    : (v == "dlss" ? "DLSS frame generation" : v == "fsr" ? "FSR frame generation" : v == "mvfg" ? "MVFG frame generation" : v == "ditto" ? "DittoSR frame generation" : null);
                var f = name == null ? null : features.FirstOrDefault(x => x.Name == name);
                if (f == null) return null;
                if (f.Yes) return L.T("Ready on this PC");
                string a = L.T(f.Answer);
                return a.Length == 0 ? a : char.ToUpper(a[0], L.Culture) + a.Substring(1);
            }
            bool Can(string v) => Hardware.LarpCan(features, key, v) != false;
            string Name(string v) => ValueNames.TryGetValue(v, out string n) ? L.T(n) : v;
            return values.Select(v =>
            {
                var c = new OptionCards.Card { Title = v == "default" ? L.T("Default") : Name(v) };
                string src = v == "default" ? byDefault : v;
                c.Status = v == "off" ? null : Ready(src);
                c.Good = Can(src);
                switch (key + "/" + v)
                {
                    case "upscaler/default": c.Maker = L.T("larp's pick"); c.About = L.F("{0} on this PC. larp uses DLSS if the card supports it, and FSR otherwise.", Name(byDefault)); break;
                    case "upscaler/off": c.Maker = L.T("The game's own"); c.About = L.T("The game's own upscaler, from two thirds of the screen's size."); break;
                    case "upscaler/dlss": c.Maker = "NVIDIA"; c.About = L.T("AI upscaling, the sharpest picture. NVIDIA RTX cards."); break;
                    case "upscaler/fsr": c.Maker = "AMD"; c.About = L.T("FSR 4 on the AMD cards that have it, else FSR 3.1. Runs on any card."); break;
                    case "upscaler/dittosr": c.Maker = L.T("Add-on"); c.About = L.T("An upscaler of its own, in bin\\dittosr, set up by its dittosr.ini."); break;
                    case "frame_generator/default": c.Maker = L.T("larp's pick"); c.About = L.F("{0} on this PC. larp uses DLSS if the card supports it, and FSR otherwise.", Name(byDefault)); break;
                    case "frame_generator/dlss":
                        c.Maker = "NVIDIA";
                        c.About = kelvaroq ? L.T("Available multipliers depend on the card and driver.") : L.T("Up to 6x on RTX 50 cards, 2x on RTX 40.");
                        break;
                    case "frame_generator/fsr": c.Maker = "AMD"; c.About = L.T("2x, on any card."); break;
                    case "frame_generator/mvfg": c.Maker = L.T("larp's own"); c.About = L.T("Up to 6x, on any card."); break;
                    case "frame_generator/ditto": c.Maker = L.T("Add-on"); c.About = L.T("2x, with frame_gen=1 in its dittosr.ini."); break;
                }
                return c;
            }).ToArray();
        }

        /// <summary>larp's graphics options (LarpSettings), group by group as Darner's: what the game will use first, then a
        /// preset and auto-detect, then a row of choices each (Default, the game's own, and larp's values) with a line on
        /// what it does, cards for the upscaler and the frame generator, and a Lowest button on the groups where less work
        /// is a choice.</summary>
        // ---- widescreen: the CNF Ultrawide mod's settings, under Resolution while the mod is installed

        Control[] widescreenRows;
        Action widescreenRead; // puts the file's values into the rows
        static readonly string[] WideModes = { "off", "21:9", "32:9" };
        static readonly string[] WideSizes = { "auto", "2560x1080", "3440x1440", "3840x1600", "5120x1440", "5120x2160", "3840x1080" };
        static readonly string[] WideFov = { "0.8", "0.85", "0.9", "0.95", "1.0", "1.1", "1.2" };
        static readonly string[] WideHud = { "16:9", "21:9", "32:9" };

        /// <summary>The widescreen mod's settings file (mods\ultrawide\settings.ini in the larp folder).</summary>
        string WideFile => Path.Combine(pkg.Root, "mods", "ultrawide", "settings.ini");

        /// <summary>Whether the widescreen mod is installed (on or off).</summary>
        bool WideInstalled()
        {
            try { return new ModInstaller(pkg, () => null).Installed("ultrawide") != null; }
            catch { return false; }
        }

        /// <summary>Widescreen turned off here: the mod stays installed, but the game starts at 16:9.</summary>
        bool WideOff => Package.ReadIni(pkg.LauncherIni).TryGetValue("ultrawide", out string v) && v.Trim().Equals("off", StringComparison.OrdinalIgnoreCase);

        string WideGet(string key) => IniGet(WideFile, key);
        void WideSet(string key, string value) => IniSet(WideFile, key, value);

        /// <summary>A key of a mod's settings file: its value, or null (comments start with ;, # or //).</summary>
        static string IniGet(string file, string key)
        {
            try
            {
                if (!File.Exists(file)) return null;
                foreach (string line in File.ReadAllLines(file))
                {
                    string t = Regex.Replace(line, "([;#]|//).*$", "").Trim();
                    int eq = t.IndexOf('=');
                    if (eq > 0 && t.Substring(0, eq).Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) return t.Substring(eq + 1).Trim();
                }
            }
            catch { }
            return null;
        }

        /// <summary>Sets a key of a mod's settings file, keeping its comments and other lines.</summary>
        static void IniSet(string file, string key, string value)
        {
            var lines = File.Exists(file) ? File.ReadAllLines(file).ToList() : new List<string>();
            var rx = new Regex(@"^\s*" + Regex.Escape(key) + @"\s*=", RegexOptions.IgnoreCase);
            int at = lines.FindIndex(l => rx.IsMatch(l));
            if (at >= 0) lines[at] = key + " = " + value; else lines.Add(key + " = " + value);
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllLines(file, lines);
        }

        // ---- VODKA's built-in ultrawide (VI-Ultrawide by outcome): LARP_ULTRAWIDE=1 at launch, its options in
        // bin\ultrawide\uw-options.ini, which vodka.exe tops up with the options it lacks

        string VodkaWideFile => Path.Combine(pkg.Bin, "ultrawide", "uw-options.ini");
        bool VodkaWideOn => Package.ReadIni(pkg.LauncherIni).TryGetValue("vodka_ultrawide", out string v) && v.Trim().Equals("on", StringComparison.OrdinalIgnoreCase);
        static readonly string[] VodkaWideSizes =
        {
            "auto", "2560x1080", "3440x1440", "3840x1600", "5120x1440", "5120x2160",
            "2752x2064", "2732x2048", "2420x1668", "2360x1640", "2560x1600", "1920x1200", "1920x1080",
        };
        static readonly Dictionary<string, string> VodkaWideDevices = new Dictionary<string, string>
        {
            ["2752x2064"] = "iPad Pro 13", ["2732x2048"] = "iPad Pro 12.9", ["2420x1668"] = "iPad Pro 11", ["2360x1640"] = "iPad Air 11",
        };
        static readonly string[] VodkaWideFill = { "", "true", "stretch" };

        void AddVodkaUltrawide(Action<Control> add)
        {
            string file = VodkaWideFile;
            // a size typed into the file by hand shows in the list as it is
            string x = IniGet(file, "res_x"), y = IniGet(file, "res_y");
            string mine = int.TryParse(x, out int w) && int.TryParse(y, out int h) ? w + "x" + h : "auto";
            var sizes = VodkaWideSizes.Contains(mine) ? VodkaWideSizes : VodkaWideSizes.Concat(new[] { mine }).ToArray();
            var mode = new Segments(new[] { L.T("Off"), L.T("On") }) { Index = VodkaWideOn ? 1 : 0 };
            var size = new Picker(sizes.Select(v => v == "auto" ? L.T("Your monitor's size")
                : v.Replace("x", " × ") + (VodkaWideDevices.TryGetValue(v, out string d) ? " (" + d + ")" : "")).ToArray()) { Index = Array.IndexOf(sizes, mine) };
            string fill = (IniGet(file, "borderless_fullscreen") ?? "").ToLowerInvariant();
            var fit = new Segments(new[] { L.T("Off"), L.T("Keep shape"), L.T("Stretch") })
            { Index = fill == "stretch" || fill == "fill" ? 2 : fill == "true" || fill == "fit" || fill == "1" || fill == "yes" || fill == "on" ? 1 : 0 };
            double.TryParse((IniGet(file, "fov_scale") ?? "1.0").Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double f);
            int fi = Array.FindIndex(WideFov, v => Math.Abs(double.Parse(v, System.Globalization.CultureInfo.InvariantCulture) - f) < 0.001);
            var fov = new Picker(WideFov.Select(v => v == "1.0" ? L.F("Default ({0})", v) : v).ToArray()) { Index = fi < 0 ? Array.IndexOf(WideFov, "1.0") : fi };
            void Enable() { size.Enabled = fit.Enabled = fov.Enabled = mode.Index == 1; }
            void Save(Action write)
            {
                try { write(); }
                catch (Exception ex) { SetStatus("uw-options.ini: " + ex.Message, Theme.Bad); return; }
                Enable();
                SetStatus(game != null ? L.T("Saved. The game uses it the next time it starts.") : L.T("Saved."), Theme.Good);
                NoteGameRestart();
            }
            mode.Changed += (s, e) => Save(() => Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string> { ["vodka_ultrawide"] = mode.Index == 1 ? "on" : "off" }));
            size.Changed += (s, e) => Save(() =>
            {
                string v = sizes[size.Index];
                bool auto = v == "auto";
                IniSet(file, "auto_res", auto ? "true" : "false");
                IniSet(file, "res_x", auto ? "" : v.Split('x')[0]);
                IniSet(file, "res_y", auto ? "" : v.Split('x')[1]);
            });
            fit.Changed += (s, e) => Save(() => IniSet(file, "borderless_fullscreen", VodkaWideFill[fit.Index]));
            fov.Changed += (s, e) => Save(() => IniSet(file, "fov_scale", WideFov[fov.Index] == "1.0" ? "" : WideFov[fov.Index]));
            add(OptionRow(L.T("Ultrawide"), mode));
            add(Hint(VodkaText(L.T("VODKA's built-in VI-Ultrawide by outcome. It runs the game at the size of your screen, like an ultrawide monitor or a tablet you stream to."))));
            add(OptionRow(L.T("Screen size"), size));
            add(Hint(L.T("3440 × 1440 and the 16:10 sizes in Resolution win over this size. Leave Resolution at Default or a 16:9 size. For any other size, type res_x and res_y into bin\\ultrawide\\uw-options.ini.")));
            add(OptionRow(L.T("Fill the screen"), fit));
            add(Hint(L.T("Keep shape fits the picture with black bars where the shapes differ. Stretch fills the whole screen and can distort the picture.")));
            add(OptionRow(L.T("Field of view"), fov));
            add(Hint(L.T("Below 1 moves the camera closer, above 1 moves it further away. At 32:9, try 0.85 or 0.9.")));
            Enable();
        }

        /// <summary>Shows the widescreen rows while the mod is installed, with the file's values.</summary>
        void ShowWidescreen()
        {
            if (widescreenRows == null) return;
            bool have = WideInstalled();
            if (have) widescreenRead?.Invoke();
            foreach (var c in widescreenRows) c.Visible = have;
        }

        void AddWidescreen(Action<Control> add)
        {
            var mode = new Segments(new[] { L.T("Off"), "21:9", "32:9" });
            var size = new Picker(WideSizes.Select(v => v == "auto" ? L.T("Auto (from Resolution)") : v.Replace("x", " × ")).ToArray());
            var fov = new Picker(WideFov.Select(v => v == "1.0" ? L.F("Default ({0})", v) : v).ToArray());
            var hud = new Segments(WideHud);
            bool reading = false;
            int Find(string[] values, string v, int fallback) { int i = Array.FindIndex(values, x => x.Equals((v ?? "").Trim(), StringComparison.OrdinalIgnoreCase)); return i < 0 ? fallback : i; }
            void Enable() { size.Enabled = fov.Enabled = hud.Enabled = mode.Index != 0; }
            widescreenRead = () =>
            {
                reading = true;
                try
                {
                    mode.Index = WideOff ? 0 : Find(WideModes, WideGet("aspect_ratio"), 1);
                    size.Index = Find(WideSizes, WideGet("display"), 0);
                    // 1,0 and 1.00 are the same as 1.0
                    double.TryParse((WideGet("fov_scale") ?? "1.0").Replace(',', '.'), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double f);
                    int fi = Array.FindIndex(WideFov, v => Math.Abs(double.Parse(v, System.Globalization.CultureInfo.InvariantCulture) - f) < 0.001);
                    fov.Index = fi < 0 ? Array.IndexOf(WideFov, "1.0") : fi; // a value set by hand that isn't listed shows as the default
                    hud.Index = Find(WideHud, WideGet("hud_aspect"), 0);
                    foreach (var c in new Control[] { mode, size, fov, hud }) c.Invalidate();
                    Enable();
                }
                finally { reading = false; }
            };
            void Save(Action write)
            {
                if (reading) return;
                try { write(); }
                catch (Exception ex) { SetStatus("ultrawide settings.ini: " + ex.Message, Theme.Bad); return; }
                Enable();
                SetStatus(game != null ? L.T("Saved. The game uses it the next time it starts.") : L.T("Saved."), Theme.Good);
                NoteGameRestart();
            }
            mode.Changed += (s, e) => Save(() =>
            {
                Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string> { ["ultrawide"] = mode.Index == 0 ? "off" : "on" });
                if (mode.Index > 0) WideSet("aspect_ratio", WideModes[mode.Index]);
            });
            size.Changed += (s, e) => Save(() => WideSet("display", WideSizes[size.Index]));
            fov.Changed += (s, e) => Save(() => WideSet("fov_scale", WideFov[fov.Index]));
            hud.Changed += (s, e) => Save(() => WideSet("hud_aspect", WideHud[hud.Index]));
            var rows = new List<Control>
            {
                OptionRow(L.T("Widescreen"), mode),
                Hint(L.T("From the CNF Ultrawide mod. It stretches the picture to 21:9 or 32:9 for an ultrawide monitor. Off starts the game at 16:9 and keeps the mod installed.")),
                OptionRow(L.T("Screen size"), size),
                Hint(L.T("Auto widens Resolution, so 2560 × 1440 becomes 3440 × 1440 at 21:9. Pick your monitor's own size if it isn't one of those.")),
                OptionRow(L.T("Field of view"), fov),
                Hint(L.T("Below 1 moves the camera closer, above 1 moves it further away. At 32:9, try 0.85 or 0.9.")),
                OptionRow(L.T("HUD width"), hud),
                Hint(L.T("How far the minimap, money and hints spread out. Menus and the map stay 16:9 in the middle.")),
            };
            foreach (var c in rows) add(c);
            widescreenRows = rows.ToArray();
            ShowWidescreen();
        }

        /// <summary>Kelvaroq's F10 menu saves to a file of its own: what it or Ignition changed last goes into both.</summary>
        void SyncKelvaroq()
        {
            try { if (Kelvaroq.Is(pkg)) Kelvaroq.SyncGraphics(pkg, GameSettingsFile()); }
            catch (Exception ex) { Log("Kelvaroq's graphics.json: " + ex.Message); }
        }

        void AddGameGraphics(Action<Control> add)
        {
            string file = GameSettingsFile();
            bool kelvaroq = Kelvaroq.Is(pkg);
            if (game == null) SyncKelvaroq();
            var now = ReadSectioned(file);
            var resolutions = kelvaroq ? Kelvaroq.Values(Opt("resolution")) : Bogdy.Is(pkg) ? Bogdy.Resolutions : VodkaGraphics() ? LarpSettings.VodkaResolutions : Opt("resolution").Values;
            var segs = new Dictionary<string, (IChoice Seg, string[] Values)>();
            // what this PC can't run is marked on the upscaler and frame generator cards
            var card = LarpCard();
            var features = Hardware.LarpFeatures(card, pkg.Bin);
            // what larp takes when they are left at Default: DLSS where the card has it, else FSR (larp's layer_default)
            string upscalerDefault = Hardware.LarpCan(features, "upscaler", "dlss") == true ? "dlss" : "fsr";
            string generatorDefault = Hardware.LarpCan(features, "frame_generator", "dlss") == true ? "dlss" : "fsr";
            bool showing = false;
            // DLSS's model and FSR's auto exposure, under the upscaler cards: each shown while its upscaler is the one used
            Control[] dlssRows = null, fsrRows = null, neuralRows = null;
            Action<Dictionary<string, string>> showNeural = null; // VODKA's DLSS 5 rows, from settings.ini as read
            var launcherIni = Package.ReadIni(pkg.LauncherIni);
            // launcher.ini's value for the key, as the allowed value it names (any case), else default
            string LauncherValue(string key, string[] allowed) =>
                launcherIni.TryGetValue(key, out string v) ? allowed.FirstOrDefault(a => a.Equals(v.Trim(), StringComparison.OrdinalIgnoreCase)) ?? "default" : "default";
            string[] dlssModels = { "default", "J", "K", "L", "M" }, fsrExposures = { "default", "off" };
            string dlssPreset = LauncherValue("dlss_preset", dlssModels), fsrExposure = LauncherValue("fsr_auto_exposure", fsrExposures);
            // the model DLSS will use: the one picked, else M, which larp asks for by itself (LARP_DLSS_PRESET unset)
            string DlssModel() => dlssPreset == "default" ? "M (" + L.T("larp's default") + ")" : dlssPreset;
            string[] presets = { "default", "low", "medium", "high", "ultra" };
            var presetSeg = new Segments(presets.Select(v => v == "default" ? L.T("Default") : L.T(ValueNames[v])).Concat(new[] { L.T("Custom") }).ToArray());
            presetSeg.Enabled = file != null;
            LarpSettings.Option Opt(string key) => LarpSettings.Options.First(x => x.Key == key);

            // ---- what the game will use: the upscaler, frame generation, Reflex and texture detail, with Default resolved
            string Picked(string key) { var x = segs[key]; return x.Values[x.Seg.Index]; }
            string Effective(string key)
            {
                string v = Picked(key);
                if (v != "default") return v;
                if (key == "upscaler") return upscalerDefault;
                if (key == "frame_generator") return generatorDefault;
                return LarpSettings.DefaultValue.TryGetValue(key, out string d) ? d : v;
            }
            add(SectionLabel(L.T("WHAT THE GAME USES")));
            var use = new TableLayoutPanel { ColumnCount = 2, Dock = DockStyle.Top, AutoSize = true, Margin = new Padding(0, 0, 0, S(4)) };
            use.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, S(190)));
            use.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            var useValue = new Dictionary<string, Label>();
            foreach (var (key, caption) in new[] { ("upscaler", "UPSCALER"), ("frame_generation", "FRAME GENERATION"), ("reflex", "NVIDIA REFLEX"), ("texture_detail", "TEXTURE DETAIL") })
            {
                use.RowStyles.Add(new RowStyle(SizeType.AutoSize));
                use.Controls.Add(new Label
                {
                    Text = L.Sentence(L.T(caption)), AutoSize = true, Font = Theme.Body, ForeColor = Theme.Text, UseMnemonic = false,
                    Margin = new Padding(S(1), S(6), S(8), S(6)),
                });
                var v = new Label
                {
                    AutoSize = true, Font = Theme.BodyBold, ForeColor = Theme.Heading, UseMnemonic = false,
                    MaximumSize = new System.Drawing.Size(S(470), 0), Margin = new Padding(0, S(6), 0, S(6)),
                };
                use.Controls.Add(v);
                useValue[key] = v;
            }
            add(use);
            add(Note(L.T("Read when the game starts. Default is what larp picks by itself, shown in brackets.")));

            void ShowUse()
            {
                string Tag(string key) => Picked(key) == "default" ? " (" + L.T("larp's default") + ")" : "";
                string NotHere(string key, string v)
                {
                    if (Hardware.LarpCan(features, key, v) != false) return "";
                    string name = key == "upscaler" ? (v == "dlss" ? "DLSS upscaling" : v == "fsr" ? "FSR upscaling" : "DittoSR upscaling")
                        : v == "dlss" ? "DLSS frame generation" : v == "fsr" ? "FSR frame generation" : v == "mvfg" ? "MVFG frame generation" : "DittoSR frame generation";
                    var f = features.FirstOrDefault(x => x.Name == name);
                    return "\n" + L.F("Not on this PC: {0}.", f == null ? "" : L.T(f.Answer));
                }

                // the upscaler and its mode, with the size it renders at
                string up = Effective("upscaler"), text;
                bool bad = false;
                if (up == "off") text = L.T("Off: the game's own upscaler");
                else
                {
                    string mode = Effective("upscaler_mode");
                    double sc = ModeScale(mode);
                    text = ValueName(Opt("upscaler"), up) + ", " + ValueName(Opt("upscaler_mode"), mode) + Tag("upscaler");
                    if (up == "dlss") text += "\n" + L.F("Model {0}", DlssModel());
                    var res = Picked("resolution").Split('x');
                    if (res.Length == 2 && int.TryParse(res[0], out int w) && int.TryParse(res[1], out int h))
                    {
                        int rw = (int)Math.Round(w * sc / 16) * 16, rh = (int)Math.Round(h * sc / 16) * 16;
                        text += "\n" + L.F("Renders at {0} and fills {1}.", rw + " × " + rh, w + " × " + h);
                    }
                    else text += "\n" + L.F("Renders at {0} % of the game's resolution each way, then fills the screen.", Math.Round(sc * 100));
                    string missing = NotHere("upscaler", up);
                    bad = missing.Length > 0;
                    text += missing;
                }
                useValue["upscaler"].Text = text;
                useValue["upscaler"].ForeColor = bad ? Theme.Bad : Theme.Heading;

                // frame generation: how many, by what, and why it may not run
                string n = Effective("frame_generation");
                bad = false;
                if (n == "off") text = L.T("Off") + Tag("frame_generation");
                else if (up == "off") { text = L.F("{0}, but it needs an upscaler, so it's off while the upscaler is off.", ValueName(Opt("frame_generation"), n)); bad = true; }
                else
                {
                    string gen = Effective("frame_generator");
                    text = L.F("{0} by {1}", ValueName(Opt("frame_generation"), n), ValueName(Opt("frame_generator"), gen)) + Tag("frame_generator");
                    if ((gen == "fsr" || gen == "ditto") && n != "2x") text += "\n" + L.T("FSR and DittoSR make 2x at most.");
                    string missing = NotHere("frame_generator", gen);
                    bad = missing.Length > 0;
                    text += missing;
                }
                useValue["frame_generation"].Text = text;
                useValue["frame_generation"].ForeColor = bad ? Theme.Bad : Theme.Heading;

                string reflex = Effective("reflex");
                useValue["reflex"].Text = ValueName(Opt("reflex"), reflex) + Tag("reflex")
                    + (reflex != "off" && card != null && !card.Nvidia ? "\n" + L.T("NVIDIA cards only, so it does nothing on this card.") : "");
                useValue["texture_detail"].Text = ValueName(Opt("texture_detail"), Effective("texture_detail")) + Tag("texture_detail");

                // the upscaler's own options, for the upscaler the game will use
                if (dlssRows != null) foreach (var c in dlssRows) c.Visible = up == "dlss";
                if (fsrRows != null) foreach (var c in fsrRows) c.Visible = up == "fsr";
                if (neuralRows != null) foreach (var c in neuralRows) c.Visible = up != "off"; // it works on top of an upscaler
            }

            // Ignition's own (launcher.ini), passed to larp when the game starts (AddExtraEnvironment): not in larp's
            // settings file, so not locked while the game runs, and not part of a preset
            bool SaveLauncher(string key, string value)
            {
                try { Package.WriteIni(pkg.LauncherIni, new Dictionary<string, string> { [key] = value }); return true; }
                catch (Exception ex) { SetStatus("launcher.ini: " + ex.Message, Theme.Bad); return false; }
            }
            void AddUpscalerOptions()
            {
                var model = new Picker(dlssModels.Select(m => m == "default" ? L.F("Default ({0})", "M")
                                                             : m + " · " + (m == "J" || m == "K" ? "DLSS 4" : "DLSS 4.5")).ToArray());
                model.Index = Array.IndexOf(dlssModels, dlssPreset);
                model.Changed += (s, e) =>
                {
                    dlssPreset = dlssModels[model.Index];
                    if (!SaveLauncher("dlss_preset", dlssPreset)) return;
                    ShowUse(); Saved();
                };
                var modelRow = OptionRow(L.T("DLSS model"), model);
                var modelHint = Hint(L.T("The AI model DLSS uses to draw the picture. J and K are from DLSS 4. L and M are the newer DLSS 4.5 models. M is made for Performance and L for Ultra Performance. larp picks M by default."));
                add(modelRow); add(modelHint);
                dlssRows = new Control[] { modelRow, modelHint };

                var exposure = new Segments(new[] { L.T("Default"), L.T("Off") });
                exposure.Index = Array.IndexOf(fsrExposures, fsrExposure);
                exposure.Changed += (s, e) =>
                {
                    fsrExposure = fsrExposures[exposure.Index];
                    if (!SaveLauncher("fsr_auto_exposure", fsrExposure)) return;
                    Saved();
                };
                var exposureRow = OptionRow(L.T("FSR auto exposure"), exposure);
                var exposureHint = Hint(L.T("FSR can work out the picture's brightness itself when the game asks it to. Off leaves that to the game. This is experimental, so try Off if the brightness looks wrong with FSR."));
                add(exposureRow); add(exposureHint);
                fsrRows = new Control[] { exposureRow, exposureHint };

                // VODKA 0.7.3's DLSS 5 Neural Rendering: two lines of settings.ini's [picture] that the game reads itself.
                // No launch switch, so turning it on or off never makes VODKA prepare its pipelines again (see
                // AddExtraEnvironment).
                if (!VodkaGraphics()) return;
                string[] nrScales = { "100%", "75%", "50%" };
                var nr = new Segments(new[] { L.T("Off"), L.T("On") });
                var nrScale = new Segments(nrScales);
                showNeural = d =>
                {
                    nr.Index = d.TryGetValue("picture/neural_rendering", out string v) && v.Equals("on", StringComparison.OrdinalIgnoreCase) ? 1 : 0;
                    int i = d.TryGetValue("picture/neural_rendering_scale", out string sv) ? Array.FindIndex(nrScales, x => x.Equals(sv, StringComparison.OrdinalIgnoreCase)) : 0;
                    nrScale.Index = i < 0 ? 0 : i;
                    nr.Invalidate(); nrScale.Invalidate();
                };
                showNeural(now);
                void SaveNeural(string key, string value)
                {
                    try { WriteSectioned(GameSettingsFile() ?? file, "picture", key, value); }
                    catch (Exception ex) { SetStatus("settings.ini: " + ex.Message, Theme.Bad); return; }
                    Saved();
                }
                nr.Changed += (s, e) => SaveNeural("neural_rendering", nr.Index == 1 ? "on" : "off");
                nrScale.Changed += (s, e) => SaveNeural("neural_rendering_scale", nrScales[nrScale.Index]);
                Lockable(nr); Lockable(nrScale);
                bool rtx = card != null && card.Rtx, rtx50 = rtx && card.RtxSeries >= 50;
                bool nrFile = File.Exists(Path.Combine(pkg.Bin, Hardware.NeuralRenderingFile(card)));
                string nrAbout = L.T("NVIDIA's AI relights the picture and adds fine detail on top of the upscaler. It's experimental, and it costs frames and video memory. It runs on native Windows only.")
                    + (rtx && !rtx50 ? " " + L.T("On RTX 20, 30 and 40 cards, VODKA uses openNR, a community file NVIDIA didn't sign. VODKA checks the file before it loads it. It needs NVIDIA driver 610.88 or newer.") : "")
                    + "\n" + (!rtx ? L.T("Needs an NVIDIA RTX card.") : nrFile ? L.T("Its files are in.") : L.T("Get its files first. Open VODKA's own launcher and pick System > Runtimes."));
                var nrRow = OptionRow(L.T("DLSS 5 Neural Rendering"), nr);
                var nrHint = Hint(VodkaText(nrAbout));
                var scaleRow = OptionRow(L.T("Neural Rendering scale"), nrScale);
                var scaleHint = Hint(L.T("Lower sizes cost fewer frames but keep less fine detail."));
                add(nrRow); add(nrHint); add(scaleRow); add(scaleHint);
                neuralRows = new Control[] { nrRow, nrHint, scaleRow, scaleHint };
            }

            void ShowPreset()
            {
                int at = Array.FindIndex(presets, p => LarpSettings.Options.All(o =>
                {
                    string want = LarpSettings.PresetValue(p, o);
                    if (want == null) return true;
                    var x = segs[o.Key];
                    return x.Values[x.Seg.Index].Equals(want, StringComparison.OrdinalIgnoreCase);
                }));
                presetSeg.Index = at < 0 ? presets.Length : at;
                presetSeg.Invalidate();
                ShowUse();
            }
            void Saved()
            {
                SetStatus(game != null ? L.T("Saved. The game uses it the next time it starts.") : L.T("Saved."), Theme.Good);
                NoteGameRestart();
            }
            // several options at once, the rows following
            bool SetMany(IEnumerable<KeyValuePair<string, string>> values)
            {
                try
                {
                    showing = true;
                    foreach (var kv in values)
                    {
                        var o = Opt(kv.Key);
                        var x2 = segs[o.Key];
                        int i = Array.FindIndex(x2.Values, v => v.Equals(kv.Value, StringComparison.OrdinalIgnoreCase));
                        if (i < 0) continue;
                        x2.Seg.Index = i;
                        WriteOption(GameSettingsFile() ?? file, o, x2.Values[i]);
                    }
                }
                catch (Exception ex) { SetStatus("settings.ini: " + ex.Message, Theme.Bad); return false; }
                finally { showing = false; }
                ShowPreset();
                return true;
            }

            // every control of this section, locked while the game runs: larp's F10 menu saves the file as it read it at
            // start (crates/larp-hle/src/settings/menu.rs), which would undo a change made here meanwhile
            var locked = new List<Control>();
            void Lockable(Control c) { c.Enabled = file != null; locked.Add(c); }

            add(SectionLabel(L.T("PRESET")));
            add(Note(file == null
                ? L.T("Ignition writes these into larp's settings file. larp creates that file the first time the game runs, so start the game once, then set them here.")
                : L.T("The game reads these when it starts. While it runs, they're locked here, so change them in its F10 menu, which saves them as well. Default keeps the game's own value.")));
            presetSeg.Changed += (s, e) =>
            {
                if (presetSeg.Index >= presets.Length) { ShowPreset(); return; } // Custom: what the options below say
                string preset = presets[presetSeg.Index];
                if (SetMany(LarpSettings.Options.Select(o => new KeyValuePair<string, string>(o.Key, LarpSettings.PresetValue(preset, o))).Where(kv => kv.Value != null))) Saved();
            };
            Lockable(presetSeg);
            add(OptionRow(L.T("Preset"), presetSeg));
            add(Note(L.T("A preset sets texture detail and the game's quality levels, which are among the untested settings below.")));
            var auto = Pill(L.T("AUTO-DETECT FOR THIS PC"));
            Lockable(auto);
            auto.Click += (s, e) =>
            {
                if (Dialog.Show(this, L.T("Auto-detect larp's settings?"),
                        L.T("Ignition looks at this PC (graphics card, video memory, screen) and picks the resolution, the upscaler and its mode, Reflex, texture detail and a preset for it. They replace all the settings you set yourself."),
                        new[] { L.T("Cancel"), L.T("Auto-detect") }) != 1) return;
                var screen = System.Windows.Forms.Screen.FromControl(this).Bounds;
                var (values, why) = LarpSettings.Detect(LarpSettings.DetectCard(), screen.Width, screen.Height, resolutions);
                Log("auto-detect: " + why);
                if (SetMany(values)) { SetStatus(L.T("Picked settings for this PC. The Log tab says what and why."), Theme.Good); NoteGameRestart(); }
            };
            add(auto);

            // larp's own split: the options whose effect it read in the game's code first, then those it passes on
            // untested (larp_game::settings, Page::Picture and Page::Untested)
            foreach (bool tested in new[] { true, false })
            {
                if (!tested)
                {
                    add(SectionLabel(L.T("UNTESTED GAME SETTINGS")));
                    add(Note(L.T("larp puts these into the game's own settings when it starts, but larp's authors haven't confirmed that the game uses them. Many may change nothing, including render distance and shadows. For more frames, lower the resolution, the upscaler mode or texture detail above.")));
                }
                foreach (var (group, title) in LarpSettings.Groups)
                {
                    var mine = LarpSettings.Options.Where(x => x.Group == group && (x.Section == "picture") == tested).ToList();
                    if (mine.Count == 0) continue;
                    add(SectionLabel(L.T(title)));
                    string note = GroupNote(group, tested);
                    if (note != null) add(Note(L.T(note)));
                    var lowered = mine.Select(o => new KeyValuePair<string, string>(o.Key, LarpSettings.Lowest(o))).Where(kv => kv.Value != null).ToList();
                    if (LarpSettings.LowestGroups.Contains(group) && lowered.Count > 0)
                    {
                        var lowest = Pill(group == "shadows" ? L.T("OFF / LOWEST") : L.T("LOWEST"));
                        Lockable(lowest);
                        lowest.Click += (s, e) => { if (SetMany(lowered)) Saved(); };
                        add(lowest);
                    }
                    foreach (var o in mine)
                    {
                        var values = new[] { "default" }.Concat(o.Key == "resolution" ? resolutions : kelvaroq ? Kelvaroq.Values(o) : o.Values).ToArray();
                        bool cards = o.Key == "upscaler" || o.Key == "frame_generator";
                        IChoice seg;
                        if (cards)
                            seg = new OptionCards(UpscalerCards(o.Key, values, features, o.Key == "upscaler" ? upscalerDefault : generatorDefault, kelvaroq));
                        else
                        {
                            // Default says what it gives where larp knows; an upscaler mode says how much of the screen it renders
                            var names = values.Select(v =>
                                v == "default" && LarpSettings.DefaultValue.TryGetValue(o.Key, out string d) ? L.F("Default ({0})", ValueName(o, d))
                                : o.Key == "upscaler_mode" && v != "default" ? ValueName(o, v) + " · " + Math.Round(ModeScale(v) * 100) + " %"
                                : ValueName(o, v)).ToArray();
                            // a switch for a few short values, a dropdown for the rest
                            seg = values.Length > 5 || o.Key == "upscaler_mode" || o.Key == "upscaler_sharpening" ? (IChoice)new Picker(names) : new Segments(names);
                        }
                        int sel = Array.FindIndex(values, v => v.Equals(Cur(now, o), StringComparison.OrdinalIgnoreCase));
                        seg.Index = sel < 0 ? 0 : sel;
                        Lockable((Control)seg);
                        var opt = o;
                        segs[o.Key] = (seg, values);
                        seg.Changed += (s, e) =>
                        {
                            if (showing) return;
                            ShowPreset();
                            try { WriteOption(GameSettingsFile() ?? file, opt, values[seg.Index]); }
                            catch (Exception ex) { SetStatus("settings.ini: " + ex.Message, Theme.Bad); return; }
                            Saved();
                        };
                        if (cards)
                        {
                            add(new Label
                            {
                                Text = L.Sentence(L.T(o.Caption)), AutoSize = true, Font = Theme.Body, ForeColor = Theme.Text, UseMnemonic = false,
                                Margin = new Padding(S(1), S(6), 0, S(8)),
                            });
                            var c = (Control)seg;
                            c.Dock = DockStyle.Top; c.Margin = new Padding(0, 0, 0, S(12));
                            gameOptionRows.Add(c);
                            add(c);
                            if (o.Key == "upscaler") AddUpscalerOptions();
                        }
                        else
                        {
                            var row = OptionRow(L.Sentence(L.T(o.Caption)), (Control)seg);
                            gameOptionRows.Add(row);
                            add(row);
                            if (LarpSettings.About.TryGetValue(o.Key, out string about)) add(Hint(L.T(about)));
                            if (o.Key == "resolution") { AddWidescreen(add); if (VodkaGraphics()) AddVodkaUltrawide(add); }
                        }
                    }
                }
            }

            // locked while the game runs; after it, what F10 saved meanwhile shows here
            gameGraphicsRunning = running =>
            {
                string f = GameSettingsFile();
                foreach (var c in locked) c.Enabled = !running && f != null;
                if (running || f == null) return;
                SyncKelvaroq();
                var read = ReadSectioned(f);
                showing = true;
                try
                {
                    foreach (var o in LarpSettings.Options)
                    {
                        var x = segs[o.Key];
                        int i = Array.FindIndex(x.Values, val => val.Equals(Cur(read, o), StringComparison.OrdinalIgnoreCase));
                        x.Seg.Index = i < 0 ? 0 : i;
                        ((Control)x.Seg).Invalidate();
                    }
                }
                finally { showing = false; }
                showNeural?.Invoke(read);
                ShowPreset();
            };
            if (game != null) gameGraphicsRunning(true);
            ShowPreset();
        }
    }

    /// <summary>The upscalers or frame generators side by side as cards: each with its name, who makes it, what it does
    /// and whether it runs on this PC; the chosen one outlined and ticked in the accent.</summary>
    sealed class OptionCards : Control, IChoice
    {
        public sealed class Card { public string Title, Maker, About, Status; public bool Good = true; }
        static readonly System.Drawing.Font TitleFont = Theme.Pick("Text Bold", 11f);
        static readonly System.Drawing.Font MakerFont = Theme.Pick("Text Bold", 8f);
        static readonly System.Drawing.Font AboutFont = Theme.Pick("Text Regular", 8.25f);
        readonly Card[] cards;
        int index, hot = -1;
        bool sizing;
        public event EventHandler Changed;

        public OptionCards(Card[] cards)
        {
            this.cards = cards;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Dialog;
            Cursor = Cursors.Hand;
            Height = 140;
        }

        public int Index { get => index; set { index = value; Invalidate(); } }
        float K => DeviceDpi / 96f * Theme.Zoom;
        float Gap => 8 * K;
        float Pad => 12 * K;
        float CellWidth => (Width - Gap * (cards.Length - 1)) / cards.Length;
        System.Drawing.RectangleF Cell(int i) => new System.Drawing.RectangleF(i * (CellWidth + Gap) + 1, 1, CellWidth - 2, Height - 2);
        int At(System.Drawing.Point p) { for (int i = 0; i < cards.Length; i++) if (Cell(i).Contains(p)) return i; return -1; }

        // as tall as the longest card's text needs at this width
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (sizing || Width <= 0) return;
            float k = K;
            int textW = Math.Max(10, (int)(CellWidth - Pad * 2));
            int about = cards.Max(c => TextRenderer.MeasureText(c.About ?? "", Theme.Z(AboutFont), new System.Drawing.Size(textW, 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height);
            int status = cards.Max(c => c.Status == null ? 0 : TextRenderer.MeasureText(c.Status, Theme.Z(AboutFont), new System.Drawing.Size(textW - (int)(12 * k), 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height);
            int h = (int)(Pad * 2 + TitleFont.GetHeight() * k * 1.15f + MakerFont.GetHeight() * k * 1.1f + 8 * k + about + 10 * k + status);
            if (h != Height) { sizing = true; Height = h; sizing = false; }
        }

        protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.Location); if (h != hot) { hot = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (!Enabled || e.Button != MouseButtons.Left) return;
            int i = At(e.Location);
            if (i < 0 || i == index) return;
            index = i;
            Invalidate();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float k = K;
            for (int i = 0; i < cards.Length; i++)
            {
                var c = cards[i];
                var r = Cell(i);
                bool on = i == index, over = i == hot && Enabled && !on;
                var accent = Enabled ? Theme.Accent : Theme.Muted;
                using (var path = Theme.Rounded(r, 10 * k))
                {
                    var fill = on ? Blend(Theme.Field, accent, 0.12f) : over ? Theme.FieldHover : Theme.Field;
                    using (var b = new System.Drawing.SolidBrush(fill)) g.FillPath(b, path);
                    using (var pen = new System.Drawing.Pen(on ? accent : Theme.DialogLine, on ? 2f * k : 1f)) g.DrawPath(pen, path);
                }
                if (on) // a tick in the corner
                {
                    float d = 18 * k, x = r.Right - Pad - d + 4 * k, y = r.Y + Pad - 2 * k;
                    using (var b = new System.Drawing.SolidBrush(accent)) g.FillEllipse(b, x, y, d, d);
                    using (var pen = new System.Drawing.Pen(Theme.OnAccent, 1.8f * k) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round, LineJoin = System.Drawing.Drawing2D.LineJoin.Round })
                        g.DrawLines(pen, new[] { new System.Drawing.PointF(x + d * 0.28f, y + d * 0.52f), new System.Drawing.PointF(x + d * 0.44f, y + d * 0.68f), new System.Drawing.PointF(x + d * 0.73f, y + d * 0.35f) });
                }
                int left = (int)(r.X + Pad), width = (int)(r.Width - Pad * 2), top = (int)(r.Y + Pad);
                var titleF = Theme.Z(TitleFont);
                TextRenderer.DrawText(g, c.Title, titleF, new System.Drawing.Rectangle(left, top, width - (int)(22 * k), (int)(titleF.GetHeight() * 1.15f)),
                    !Enabled ? Theme.Muted : on ? Theme.Heading : Theme.Text, TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                top += (int)(titleF.GetHeight() * 1.15f);
                var makerF = Theme.Z(MakerFont);
                TextRenderer.DrawText(g, Theme.Case(c.Maker ?? ""), makerF, new System.Drawing.Rectangle(left, top, width, (int)(makerF.GetHeight() * 1.1f)),
                    Enabled && on ? accent : Theme.Label, TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                top += (int)(makerF.GetHeight() * 1.1f + 8 * k);
                var aboutF = Theme.Z(AboutFont);
                int statusH = c.Status == null ? 0 : TextRenderer.MeasureText(c.Status, aboutF, new System.Drawing.Size(width - (int)(12 * k), 0), TextFormatFlags.WordBreak | TextFormatFlags.NoPadding).Height;
                int bottom = (int)(r.Bottom - Pad);
                TextRenderer.DrawText(g, c.About ?? "", aboutF, new System.Drawing.Rectangle(left, top, width, bottom - statusH - (int)(10 * k) - top),
                    Enabled ? Theme.DialogText : Theme.Muted, TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
                if (c.Status != null) // whether it runs here, by a dot in green or red
                {
                    var ink = !Enabled ? Theme.Muted : c.Good ? Theme.Good : Theme.Bad;
                    int sy = bottom - statusH;
                    float dot = 6 * k;
                    using (var b = new System.Drawing.SolidBrush(ink)) g.FillEllipse(b, left, sy + aboutF.GetHeight() / 2f - dot / 2, dot, dot);
                    TextRenderer.DrawText(g, c.Status, aboutF, new System.Drawing.Rectangle(left + (int)(12 * k), sy, width - (int)(12 * k), statusH), ink,
                        TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
                }
            }
        }

        static System.Drawing.Color Blend(System.Drawing.Color a, System.Drawing.Color b, float t) =>
            System.Drawing.Color.FromArgb((int)(a.R + (b.R - a.R) * t), (int)(a.G + (b.G - a.G) * t), (int)(a.B + (b.B - a.B) * t));
    }

    /// <summary>A row of choices on one rounded track, the chosen one filled in the accent: the game's graphics options.</summary>
    /// <summary>A choice among values: a row of segments or a dropdown.</summary>
    interface IChoice { int Index { get; set; } event EventHandler Changed; }

    sealed class Segments : Control, IChoice
    {
        static readonly System.Drawing.Font Face = Theme.Pick("Text Medium", 8.75f);
        static readonly System.Drawing.Font Bold = Theme.Pick("Text Bold", 8.75f);
        readonly string[] items;
        int index, hot = -1;
        readonly Fader slide;
        float from;
        public event EventHandler Changed;

        public Segments(string[] items)
        {
            this.items = items;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Dialog;
            Cursor = Cursors.Hand;
            slide = new Fader(this, 180);
        }

        public int Index { get => index; set { from = index; index = value; Invalidate(); } }

        float Cell => (Width - S(8)) / (float)items.Length;
        float S(float v) => v * DeviceDpi / 96f * Theme.Zoom;
        int At(System.Drawing.Point p) => Math.Max(0, Math.Min(items.Length - 1, (int)((p.X - S(4)) / Cell)));

        protected override void OnMouseMove(MouseEventArgs e) { int h = At(e.Location); if (h != hot) { hot = h; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (!Enabled || e.Button != MouseButtons.Left) return;
            int i = At(e.Location);
            if (i == index) return;
            from = index; index = i;
            slide.Set(false); slide.To(true); // the fill slides from the old choice to the new one
            Invalidate();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var r = new System.Drawing.RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            using (var path = Theme.RoundedExact(r, r.Height / 2))
            using (var b = new System.Drawing.SolidBrush(Theme.Field))
            using (var pen = new System.Drawing.Pen(Theme.DialogLine, 1f))
            {
                g.FillPath(b, path);
                g.DrawPath(pen, path);
            }
            float w = Cell, top = S(4), h = Height - S(8);
            if (hot >= 0 && hot != index && Enabled)
                using (var path = Theme.RoundedExact(new System.Drawing.RectangleF(S(4) + hot * w, top, w, h), h / 2))
                using (var b = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(22, Theme.Heading))) g.FillPath(b, path);
            float t = slide.Value, x = S(4) + (from + (index - from) * (t <= 0 ? 1 : t)) * w;
            using (var path = Theme.RoundedExact(new System.Drawing.RectangleF(x, top, w, h), h / 2))
            using (var b = new System.Drawing.SolidBrush(Enabled ? Theme.Accent : Theme.Muted)) g.FillPath(b, path);
            for (int i = 0; i < items.Length; i++)
            {
                var cell = System.Drawing.Rectangle.Round(new System.Drawing.RectangleF(S(4) + i * w, top, w, h));
                bool on = i == index;
                var ink = on ? Theme.OnAccent : !Enabled ? Theme.Muted : i == hot ? Theme.Heading : Theme.DialogText;
                TextRenderer.DrawText(g, items[i], Theme.Z(on ? Bold : Face), cell, ink,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            }
        }
    }

    /// <summary>A dropdown on the settings card, in the design's colors: the chosen value and an arrow; a click opens the
    /// list.</summary>
    sealed class Picker : Control, IChoice
    {
        static readonly System.Drawing.Font Face = Theme.Pick("Text Medium", 9.25f);
        readonly string[] items;
        int index;
        ToolStripDropDown popup;
        bool open, hover;
        double closedAt = -1000;
        public event EventHandler Changed;

        public Picker(string[] items)
        {
            this.items = items;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Dialog;
            Cursor = Cursors.Hand;
        }

        public int Index { get => index; set { index = value; Invalidate(); } }
        float K => DeviceDpi / 96f * Theme.Zoom;

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (!Enabled) return;
            if (open) { popup?.Close(); return; }
            if (Anim.Now - closedAt < 250) return;
            popup?.Dispose();
            float k = K;
            var list = new ChoiceList(items, index, (int)(14 * k)) { Font = Theme.Z(Face) };
            list.Size = new System.Drawing.Size(Width, list.HeightFor(k));
            list.Picked += i =>
            {
                popup.Close();
                if (i != index) { index = i; Invalidate(); Changed?.Invoke(this, EventArgs.Empty); }
            };
            var host = new ToolStripControlHost(list) { Margin = Padding.Empty, Padding = Padding.Empty, AutoSize = false, Size = list.Size };
            popup = new ToolStripDropDown { Padding = Padding.Empty, Margin = Padding.Empty, DropShadowEnabled = false, AutoSize = false, Size = list.Size };
            popup.Items.Add(host);
            popup.Closed += (s, ev) => { open = false; closedAt = Anim.Now; Invalidate(); };
            open = true; Invalidate();
            popup.Show(this, new System.Drawing.Point(0, Height + (int)(4 * k)));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float k = K;
            var r = new System.Drawing.RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            using (var path = Theme.RoundedExact(r, r.Height / 2))
            using (var b = new System.Drawing.SolidBrush(hover || open ? Theme.FieldHover : Theme.Field))
            using (var pen = new System.Drawing.Pen(open ? Theme.Accent : Theme.DialogLine, 1f))
            {
                g.FillPath(b, path);
                g.DrawPath(pen, path);
            }
            var ink = Enabled ? Theme.Heading : Theme.Muted;
            TextRenderer.DrawText(g, items.Length > 0 ? items[index] : "", Theme.Z(Face),
                new System.Drawing.Rectangle((int)(16 * k), 0, Width - (int)(48 * k), Height), ink,
                TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            float ax = Width - 22 * k, ay = Height / 2f, a = 4 * k;
            using (var pen = new System.Drawing.Pen(Enabled ? Theme.Text : Theme.Muted, 1.6f * k) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round, LineJoin = System.Drawing.Drawing2D.LineJoin.Round })
                g.DrawLines(pen, new[] { new System.Drawing.PointF(ax - a, ay - a / 2), new System.Drawing.PointF(ax, ay + a / 2), new System.Drawing.PointF(ax + a, ay - a / 2) });
        }
    }

    /// <summary>A slider over a few stops (the frame rates), the value written at its right end.</summary>
    sealed class StopSlider : Control
    {
        static readonly System.Drawing.Font Face = Theme.Pick("Text Bold", 9.25f);
        readonly string[] labels;
        int index;
        bool drag, hover;
        public event EventHandler Changed;

        public StopSlider(string[] labels)
        {
            this.labels = labels;
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Theme.Dialog;
            Cursor = Cursors.Hand;
            TabStop = true;
        }

        public int Index { get => index; set { index = Math.Max(0, Math.Min(labels.Length - 1, value)); Invalidate(); } }
        float K => DeviceDpi / 96f * Theme.Zoom;
        float ValueWidth => 96 * K;
        float TrackLeft => 10 * K;
        float TrackRight => Width - ValueWidth - 14 * K;
        float X(int i) => TrackLeft + (TrackRight - TrackLeft) * i / Math.Max(1, labels.Length - 1);

        void Pick(int x)
        {
            int i = (int)Math.Round((x - TrackLeft) / Math.Max(1f, TrackRight - TrackLeft) * (labels.Length - 1));
            i = Math.Max(0, Math.Min(labels.Length - 1, i));
            if (i == index) return;
            index = i; Invalidate();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        protected override void OnMouseDown(MouseEventArgs e) { if (Enabled && e.Button == MouseButtons.Left) { drag = true; Focus(); Pick(e.X); } base.OnMouseDown(e); }
        protected override void OnMouseMove(MouseEventArgs e) { if (drag) Pick(e.X); base.OnMouseMove(e); }
        protected override void OnMouseUp(MouseEventArgs e) { drag = false; base.OnMouseUp(e); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { Cursor = Enabled ? Cursors.Hand : Cursors.Default; Invalidate(); base.OnEnabledChanged(e); }
        protected override bool IsInputKey(Keys k) => k == Keys.Left || k == Keys.Right || base.IsInputKey(k);
        protected override void OnKeyDown(KeyEventArgs e)
        {
            int to = e.KeyCode == Keys.Left ? index - 1 : e.KeyCode == Keys.Right ? index + 1 : index;
            if (Enabled && to != index && to >= 0 && to < labels.Length) { index = to; Invalidate(); Changed?.Invoke(this, EventArgs.Empty); }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            float k = K, cy = Height / 2f, th = 4 * k;
            using (var path = Theme.RoundedExact(new System.Drawing.RectangleF(TrackLeft, cy - th / 2, TrackRight - TrackLeft, th), th / 2))
            using (var b = new System.Drawing.SolidBrush(Theme.Field)) g.FillPath(b, path);
            float x = X(index);
            var accent = Enabled ? Theme.Accent : Theme.Muted;
            using (var path = Theme.RoundedExact(new System.Drawing.RectangleF(TrackLeft, cy - th / 2, Math.Max(th, x - TrackLeft), th), th / 2))
            using (var b = new System.Drawing.SolidBrush(accent)) g.FillPath(b, path);
            for (int i = 0; i < labels.Length; i++) // the stops
                using (var b = new System.Drawing.SolidBrush(i <= index ? accent : Theme.DialogLine))
                    g.FillEllipse(b, X(i) - 2 * k, cy - 2 * k, 4 * k, 4 * k);
            float r = (hover || drag ? 10 : 9) * k;
            using (var b = new System.Drawing.SolidBrush(accent)) g.FillEllipse(b, x - r, cy - r, r * 2, r * 2);
            using (var b = new System.Drawing.SolidBrush(Theme.Dialog)) g.FillEllipse(b, x - r / 2.6f, cy - r / 2.6f, r / 1.3f, r / 1.3f);
            TextRenderer.DrawText(g, labels[index], Theme.Z(Face),
                new System.Drawing.Rectangle((int)(Width - ValueWidth), 0, (int)ValueWidth, Height), Enabled ? Theme.Heading : Theme.Muted,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Right | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
        }
    }
}
