// Starting victory-bogdy (git.gtahub.st/ByBogdy/victory-bogdy), a fork of VODKA whose program, victory-amd.exe, takes
// larp's command line but reads its switches as BOGDY_ (ForkLaunch.Mirror sets those). Its own start script,
// scripts\PLAY_AMD.ps1, needs PowerShell 7 and keeps the saves in its own folder, so Ignition starts the program itself
// and does here what that script and scripts\ENV_AMD.ps1 do: the values its author tested for AMD cards (read from
// ENV_AMD.ps1, so a new version's are used), the output size, the ultrawide choice and ray tracing's safe "off".
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text.RegularExpressions;

namespace Ignition
{
    static class Bogdy
    {
        /// <summary>The program's name in its package; Ignition installs it as larp.exe.</summary>
        public const string Exe = "victory-amd.exe";

        /// <summary>The output sizes it takes (crates/bogdy-game/src/settings.rs).</summary>
        public static readonly string[] Resolutions =
        {
            "5120x1440", "3840x2400", "3840x2160", "3840x1600", "3440x1440", "2560x1600", "2560x1440", "2560x1080",
            "1920x1200", "1920x1080", "1680x1050", "1664x936", "1280x800", "1280x720",
        };

        static string Script(Package pkg, string name) => Path.Combine(pkg.Bin, "scripts", name);

        /// <summary>Whether the installed larp is victory-bogdy.</summary>
        public static bool Is(Package pkg) => !pkg.IsDarner && IsIn(pkg.Bin);

        /// <summary>The same for a bin\ folder that isn't installed yet.</summary>
        public static bool IsIn(string bin) =>
            File.Exists(Path.Combine(bin, "scripts", "ENV_AMD.ps1")) && PackageUpdate.EnvPrefixes(Path.Combine(bin, "larp.exe")).Contains("BOGDY");

        /// <summary>Puts NVIDIA's DLSS and Streamline files into <paramref name="bin"/>. Its package leaves them out; its
        /// author publishes them as a zip of their own (dlss\ and streamline\) with the releases of their launcher.</summary>
        public static void AddDlss(string bin, Action<string> say)
        {
            var pack = GitHub.Releases(GitHub.BogdyRepo).SelectMany(r => r.Assets)
                .FirstOrDefault(a => Regex.IsMatch(a.Name, @"^NVIDIA-DLSS-Streamline-[\d.]+\.zip$", RegexOptions.IgnoreCase))
                ?? throw new FileNotFoundException("NVIDIA-DLSS-Streamline.zip");
            string file = GitHub.Download(pack, p => say(L.F("Downloading… {0}%", (int)(p * 100))), System.Threading.CancellationToken.None);
            try
            {
                using (var zip = ZipFile.OpenRead(file))
                    foreach (var e in zip.Entries)
                    {
                        var m = Regex.Match(e.FullName, @"^(dlss|streamline)/([\w.-]+\.(?:dll|txt))$", RegexOptions.IgnoreCase);
                        if (!m.Success) continue;
                        string folder = Path.Combine(bin, m.Groups[1].Value);
                        Directory.CreateDirectory(folder);
                        e.ExtractToFile(Path.Combine(folder, m.Groups[2].Value), true);
                    }
            }
            finally { File.Delete(file); }
        }

        /// <summary>The memory limit for streamed textures its script gives a small AMD card, in MB, or null: cards of 6
        /// and 8 GB ran out of memory without it.</summary>
        public static string StreamBudget(Hardware.Card card)
        {
            long mb = card != null && card.Amd ? card.Memory >> 20 : 0;
            return mb <= 0 ? null : mb <= 6656 ? "2000" : mb <= 8704 ? "2500" : null;
        }

        /// <summary>Adds its own switches to <paramref name="psi"/>, after larp's were set under its name, and takes out the
        /// ones it doesn't read (a switch it doesn't know still counts for its list of prepared pipelines, and would make it
        /// prepare them all again). <paramref name="picture"/> is settings.ini as "section/key". Returns a line for the log.</summary>
        public static string Apply(Package pkg, ProcessStartInfo psi, string gameDir, Dictionary<string, string> picture, Hardware.Card card, int ramGb)
        {
            var env = psi.EnvironmentVariables;
            foreach (string k in env.Keys.Cast<string>().Where(k => k.StartsWith("VICTORY_", StringComparison.OrdinalIgnoreCase)).ToList()) env.Remove(k);
            string Saved(string key) => picture.Where(kv => kv.Key.EndsWith("/" + key, StringComparison.OrdinalIgnoreCase)).Select(kv => (kv.Value ?? "").Trim()).FirstOrDefault() ?? "";

            string list = Script(pkg, "engine-switches.txt");
            if (File.Exists(list))
            {
                var known = new HashSet<string>(File.ReadAllLines(list).Select(l => l.Trim()), StringComparer.OrdinalIgnoreCase);
                if (known.Contains("BOGDY_DATA_DIR"))
                    foreach (string k in env.Keys.Cast<string>().Where(k => k.StartsWith("BOGDY_", StringComparison.OrdinalIgnoreCase) && !known.Contains(k)).ToList()) env.Remove(k);
            }

            var set = new List<string>();
            void Put(string name, string value) // a value set already (bin\extra-env.txt, Settings) stays
            {
                if (env.ContainsKey(name) && !string.IsNullOrWhiteSpace(env[name])) return;
                env[name] = value;
                set.Add(name + "=" + value);
            }

            // every card
            Put("BOGDY_GAME_DIR", gameDir.TrimEnd('\\'));
            Put("BOGDY_MODS_DIR", pkg.ModsFolder); // larp's mods folder, beside its own bin\mods
            Put("BOGDY_PROMPTS", "auto");
            Put("BOGDY_PRELOAD_THREADS", "max");
            Put("BOGDY_REVERB_BYPASS", "1");
            env["VICTORY_SKIP_INTRO"] = env.ContainsKey("LARP_SKIP_INTRO") ? env["LARP_SKIP_INTRO"] : "0";
            // it reads the output size only from here, and the ultrawide choice of its F10 menu too
            string size = Resolutions.FirstOrDefault(r => r.Equals(Saved("resolution"), StringComparison.OrdinalIgnoreCase));
            if (size != null) Put("BOGDY_RESOLUTION", size);
            string wide = Saved("ultrawide").ToLowerInvariant();
            env["VICTORY_ULTRAWIDE"] = env.ContainsKey("CNF_ULTRAWIDE") ? "off" : wide == "on" || wide == "off" ? wide : "auto"; // the CNF Ultrawide mod does it instead

            if (card != null && card.Amd)
            {
                // ray tracing fully off hangs Radeon cards from RX 6000 on: the lowest preset takes its place
                if (!env.ContainsKey("BOGDY_RT") && Saved("host_ray_tracing").Equals("off", StringComparison.OrdinalIgnoreCase) && !OlderRadeon(card.Name))
                {
                    Put("BOGDY_RT", "hardware");
                    Put("BOGDY_RT_PRESET", "off");
                    env["VICTORY_RT_OFF_FROM_FILE"] = "1";
                }
                foreach (var kv in AmdValues(File.ReadAllText(Script(pkg, "ENV_AMD.ps1")))) Put(kv.Key, kv.Value);
                if (Environment.ProcessorCount <= 12) Put("BOGDY_SUBRENDER_WORKERS", "6");
                Put("BOGDY_KEPT_MIPS_MB", card.Memory >= 15L << 30 ? "2048" : "1024");
                Put("BOGDY_VRAM_TARGET_PCT", "88");
                Put("BOGDY_FSR_FG_PACING_TUNING", "1");
                if (ramGb >= 16) { Put("BOGDY_KEEP_DRAWN_PIPELINES", "1"); Put("BOGDY_PRELOAD_NO_DEPTH", "all"); }
                if (ramGb >= 32) { Put("BOGDY_KEEP_QUAD", "all"); Put("BOGDY_DSTORAGE_PREFETCH_MB", "6144"); }
            }
            return "victory-bogdy's own switches: " + string.Join(", ", set);
        }

        /// <summary>The values ENV_AMD.ps1 sets on every AMD card: its table `$amd = [ordered]@{ 'BOGDY_NAME' = 'value' ... }`.</summary>
        public static Dictionary<string, string> AmdValues(string script)
        {
            var values = new Dictionary<string, string>();
            var table = Regex.Match(ForkLaunch.Reader.StripComments(script ?? ""), @"\$amd\s*=\s*\[ordered\]@\{(.*?)\}", RegexOptions.Singleline);
            foreach (Match m in Regex.Matches(table.Groups[1].Value, @"'(BOGDY_\w+)'\s*=\s*'([^']*)'")) values[m.Groups[1].Value] = m.Groups[2].Value;
            return values;
        }

        /// <summary>A Radeon from before the RX 6000 series, by its name (ENV_AMD.ps1's Test-BogdyOlderRadeon).</summary>
        static bool OlderRadeon(string name) =>
            !Regex.IsMatch(name ?? "", @"RX\s*(6|7|9)\d{3}", RegexOptions.IgnoreCase)
            && Regex.IsMatch(name ?? "", @"RX\s*(5\d{3}|[45]\d{2})(?!\d)|RX Vega|Radeon\s*(\(TM\))?\s*(Pro\s+)?(RX\s+)?(VII|Vega)|R[79] \d{3}|Radeon HD", RegexOptions.IgnoreCase);
    }
}
