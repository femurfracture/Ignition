// Starting Kelvaroq (github.com/fablinoo/kelvaroq), a layer whose program, native\kelvaroq-engine.exe, takes larp's
// command line and reads its switches as KELVAROQ_ (ForkLaunch.Mirror sets those). Its own launcher isn't used, so
// Ignition does here what that one does before a start. Its F10 menu saves to a file of its own, graphics.json, which
// wins over the settings.ini Ignition's Graphics page writes: SyncGraphics keeps the two the same.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Web.Script.Serialization;

namespace Ignition
{
    static class Kelvaroq
    {
        /// <summary>What it ends with when its F10 menu asks for a restart (KELVAROQ_LAUNCHER_RELAUNCHES).</summary>
        public const int RestartCode = 3011;

        /// <summary>Whether the installed larp is Kelvaroq.</summary>
        public static bool Is(Package pkg) => !pkg.IsDarner && PackageUpdate.EnvPrefixes(pkg.LarpExe).Contains("KELVAROQ");

        static readonly string[] FrameGenerations = { "off", "2x", "3x", "4x", "5x", "6x", "8x", "dynamic" };

        /// <summary>The values it takes for an option of the Graphics page, where they aren't larp's
        /// (crates/kelvaroq-game/src/settings/generated_values.rs).</summary>
        public static string[] Values(LarpSettings.Option o)
        {
            switch (o.Key)
            {
                case "resolution": return new[] { "3840x2160", "2560x1440", "1920x1080", "1664x936", "1280x720" };
                case "frame_generation": return FrameGenerations;
                case "upscaler":
                case "frame_generator": return o.Values.Where(v => v == "off" || v == "dlss" || v == "fsr").ToArray();
                case "upscaler_mode": return new[] { "dlaa", "quality", "balanced", "performance", "ultra performance" };
                default: return o.Values;
            }
        }

        /// <summary>Its command for compiling the shaders ahead, in place of LARP_PRELOAD.</summary>
        public static List<string> PreloadArgs(bool seriesS) => new List<string> { "precompile", "--console", seriesS ? "series-s" : "series-x" };

        static string GraphicsFile(Package pkg) => Path.Combine(pkg.DataDir, "graphics.json");

        /// <summary>Adds its own switches to <paramref name="psi"/>, after larp's were set under its name. Returns a line
        /// for the log.</summary>
        public static string Apply(Package pkg, ProcessStartInfo psi, string gameDir, Hardware.Card card)
        {
            var env = psi.EnvironmentVariables;
            // its DLSS is in bin\streamline, where it looks by itself
            env.Remove("KELVAROQ_DLSS_PATH");
            env.Remove("KELVAROQ_FSR_PATH");

            var set = new List<string>();
            void Put(string name, string value) // a value set already (bin\extra-env.txt) stays
            {
                if (env.ContainsKey(name) && !string.IsNullOrWhiteSpace(env[name])) return;
                env[name] = value;
                set.Add(name + "=" + value);
            }
            Put("KELVAROQ_GAME_DIR", gameDir.TrimEnd('\\'));
            Put("KELVAROQ_LOG_DIR", Path.Combine(pkg.LogsDir, "kelvaroq"));
            Put("KELVAROQ_GRAPHICS_FILE", GraphicsFile(pkg));
            Put("KELVAROQ_LANGUAGE", L.Code);
            Put("KELVAROQ_LAUNCHER_RELAUNCHES", "1");
            Put("KELVAROQ_ALLOCATOR", "system");
            Put("KELVAROQ_AUTO_SEND", "0"); // no reports sent
            Put("KELVAROQ_PIPELINE_SHARE", "0");
            // test.46 has a guard on for AMD cards that costs many frames; its author turned it off since (amd-fps-fix.bat)
            if (card != null && card.Amd) Put("KELVAROQ_INDIRECT_GUARD", "0");
            string switches = Path.Combine(pkg.Bin, "engine-switches.txt");
            if (File.Exists(switches))
                foreach (var kv in Package.ReadIni(switches).Where(kv => kv.Key.StartsWith("KELVAROQ_", StringComparison.OrdinalIgnoreCase)))
                    Put(kv.Key.ToUpperInvariant(), kv.Value);
            string line = "Kelvaroq's own switches: " + string.Join(", ", set);
            if (Directory.Exists(pkg.ModsFolder) && Directory.EnumerateFiles(pkg.ModsFolder, "*.dll").Any())
                line += "\r\nKelvaroq doesn't load the DLLs in larp's mods folder (" + pkg.ModsFolder + ")";
            return line;
        }

        // ---------------------------------------------------------------- graphics.json

        /// <summary>graphics.json's fields that stand for a settings.ini key, with the values each can have in settings.ini
        /// (crates/kelvaroq-hle/src/settings/graphics.rs, read_into).</summary>
        static readonly (string Field, string Key, string[] Values)[] Fields =
        {
            ("upscaler", "upscaler", new[] { "off", "dlss", "fsr", "xess" }),
            ("dlss_mode", "upscaler_mode", new[] { "dlaa", "quality", "balanced", "performance", "ultra performance", "custom" }),
            ("sharpen", "upscaler_sharpening", new[] { "off", "0.1", "0.2", "0.3", "0.4", "0.5", "0.6", "0.7", "0.8", "0.9", "1" }),
            ("reflex", "reflex", new[] { "off", "on", "boost" }),
            ("frame_generation", "frame_generation", FrameGenerations),
            ("frame_generator", "frame_generator", new[] { "dlss", "fsr", "xess" }),
            ("texture_detail", "texture_detail", new[] { "full", "1 level down", "2 levels down" }),
        };

        /// <summary>A settings.ini value as graphics.json has it; null is its Default.</summary>
        static object ToJson(string field, string value, string[] values)
        {
            int at = Array.FindIndex(values, v => v.Equals(value, StringComparison.OrdinalIgnoreCase));
            if (at < 0) return null;
            if (field == "sharpen") return at / 10m;
            if (field == "texture_detail") return at;
            return field == "dlss_mode" ? values[at].Replace(' ', '_') : values[at];
        }

        /// <summary>The other way round; null for a value settings.ini has no word for.</summary>
        static string FromJson(string field, Dictionary<string, object> json, string[] values)
        {
            if (!json.TryGetValue(field, out object value)) return null;
            if (value == null) return "default";
            if (field == "frame_generation" && value is string mode)
            {
                // Like graphics.rs, only "on" consults the separate multiplier. F10 can leave an old one behind.
                string word = mode.Trim().ToLowerInvariant();
                if (word == "on")
                {
                    string pick = json.TryGetValue("frame_generation_multiplier", out object m) && m is int n
                        ? n.ToString(CultureInfo.InvariantCulture) + "x" : null;
                    return values.Contains(pick) ? pick : "2x";
                }
                value = word;
            }
            if (field == "sharpen" || field == "texture_detail")
            {
                double n;
                try { n = Convert.ToDouble(value, CultureInfo.InvariantCulture); } catch { return null; }
                int at = (int)Math.Round(field == "sharpen" ? n * 10 : n);
                return at >= 0 && at < values.Length ? values[at] : null;
            }
            string s = value.ToString().Replace('_', ' ');
            if (s == "auto") return "default";
            return values.FirstOrDefault(v => v.Equals(s, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Makes settings.ini and graphics.json say the same: what was changed last, in the F10 menu or in
        /// Ignition, goes into the other file. The frame rate leaves graphics.json, since Ignition sets it at each start.
        /// Only while the game isn't running. Without a graphics.json (F10 never used) there is nothing to do.</summary>
        public static void SyncGraphics(Package pkg, string settingsIni)
        {
            string file = GraphicsFile(pkg);
            if (settingsIni == null || !File.Exists(settingsIni) || !File.Exists(file)) return;
            var ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var json = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(file));
            if (json == null || !json.TryGetValue("format", out object format) || !"kelvaroq-graphics".Equals(format)) return;
            string before = ser.Serialize(json);
            var title = json.TryGetValue("title_settings", out object t) ? t as Dictionary<string, object> : null;
            json.Remove("frame_rate_cap");
            title?.Remove("frame_rate");

            var ini = MainForm.ReadSectioned(settingsIni);
            // settings.ini's line for a key, as "section/key"
            string Line(string key) => ini.Keys.FirstOrDefault(k => k.EndsWith("/" + key, StringComparison.OrdinalIgnoreCase));
            bool fromGame = File.GetLastWriteTimeUtc(file) > File.GetLastWriteTimeUtc(settingsIni);
            void ToIni(string key, string value)
            {
                string line = Line(key);
                if (line == null || value == null || value.Equals(ini[line], StringComparison.OrdinalIgnoreCase)) return;
                MainForm.WriteSectioned(settingsIni, line.Substring(0, line.Length - key.Length - 1), key, value);
            }

            foreach (var (field, key, values) in Fields)
            {
                string line = Line(key);
                if (line == null) continue;
                if (fromGame) ToIni(key, FromJson(field, json, values));
                else json[field] = ToJson(field, ini[line], values);
            }
            if (!fromGame)
            {
                // the number beside "2x" to "8x"
                string fg = json.TryGetValue("frame_generation", out object g) ? g as string : null;
                if (fg != null && fg.EndsWith("x")) json["frame_generation_multiplier"] = int.Parse(fg.TrimEnd('x'), CultureInfo.InvariantCulture);
                else json.Remove("frame_generation_multiplier");
            }
            if (title != null)
                foreach (string key in title.Keys.ToList())
                {
                    string line = Line(key);
                    if (line == null) continue;
                    if (fromGame) ToIni(key, title[key] as string);
                    else title[key] = ini[line];
                }
            string after = ser.Serialize(json);
            if (after != before) File.WriteAllText(file, after);
        }
    }
}
