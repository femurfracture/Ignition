// Finding updates on GitHub: new releases of larp (git.gtahub.st/gamingwithhomie69/larpcity) and of Ignition itself
// (femurfracture/Ignition). Read from GitHub's public releases API, or gtahub's (a Gitea server) for the builds
// there; no account or token is used.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.Win32;

namespace Ignition
{
    static class GitHub
    {
        /// <summary>The Gitea server some builds of larp moved to from GitHub. A repository there is written with the host in
        /// front (git.gtahub.st/owner/name); one without a host is on GitHub.</summary>
        public const string GtaHub = "git.gtahub.st";
        /// <summary>GitLab, where some builds publish their releases (J-BOX): written the same way, gitlab.com/owner/name.</summary>
        public const string GitLab = "gitlab.com";
        public const string BogdyRepo = GtaHub + "/ByBogdy/victory-bogdy";
        public const string VodkaRepo = GtaHub + "/skuza/vodka";

        /// <summary>LarpCity's larp (its CNF build): its releases are named as larp's (larp-v1.2.4-windows-FULL.zip).</summary>
        public const string LarpCityRepo = GtaHub + "/gamingwithhomie69/larpcity";

        /// <summary>The larp Ignition installs, a community version of larp; Settings > Launcher > larp source can name
        /// another repository (a fork). CNF and LarpCity are one repository since the move to gtahub.</summary>
        public const string DefaultLarpRepo = LarpCityRepo;

        /// <summary>The GitHub repositories CNF and LarpCity came from before the move to gtahub (gamingwithhomie/larp
        /// was renamed larpcity/larp, and neither has releases now); launcher.ini may still name them.</summary>
        static readonly string[] OldLarpCityRepos = { "larpcity/larp", "gamingwithhomie/larp" };

        /// <summary>VODKA's repository before it moved to gtahub (GitHub blocks it now).</summary>
        const string OldVodkaRepo = "skuza-oss/vodka";

        /// <summary>GIMZZY larp, a fork: its releases are told by their tag (v4.5.1).</summary>
        public const string GimzzyRepo = GtaHub + "/gimzzy/GimzzyLarp";

        /// <summary>larp-dilih: its controls.ini is its own keymap (sections of actions), not larp's pad buttons.</summary>
        public const string DilihRepo = "RicerBoy/DropItLikeItsHot";

        // the tags of Builds (declared first: static fields are set in the order they are written)
        static readonly string[] Nv = { "NVIDIA" }, Amd = { "AMD" }, NvAmd = { "NVIDIA", "AMD" }, NvAmdArc = { "NVIDIA", "AMD", "ARC" };

        /// <summary>The builds of larp offered by name (Settings > Translation layer > larp, and the first start), each
        /// from its releases (on GitHub, gtahub or GitLab), installed and updated the same way. DelusionFix, dilih and Gimzzy
        /// are forks (their BUILD.txt isn't larp's): their updates are told by the version in their release's tag.
        /// Sorted as portradar.net sorts them, by the cards a build is made for: NVIDIA and AMD, NVIDIA, AMD, then NVIDIA,
        /// AMD and Intel Arc (Arc still a work in progress there), each with those cards as its tags. Kelvaroq, VCRR, VIBox
        /// and J-BOX are programs of their own rather than builds of larp, so they go by their own names.</summary>
        public static readonly (string Label, string Repo, string[] Cards)[] Builds =
        {
            // NVIDIA and AMD
            ("larp [CNF]", DefaultLarpRepo, NvAmd),
            ("larp [No RTX]", "gleb4456/LARP-no-rtx-fix", NvAmd),
            ("VIBox", GtaHub + "/VIBox/VIBox", NvAmd),
            ("larp [larp-more-better]", GtaHub + "/larp-more-better/larp-more-better", NvAmd),
            ("larp [Aura]", "nogueiraaaabb/aura", NvAmd), // a package for each card: see AuraFlavour
            // NVIDIA
            ("larp [dilih]", DilihRepo, Nv),
            ("larp [bandaid]", "dasidk/bandaid", Nv),
            ("larp [vespera]", "JonathanMXO/vespera", Nv),
            ("larp [Gimzzy]", GimzzyRepo, Nv),
            ("larp [larp-winner]", "AvixWinner/larp-winner", Nv),
            ("larp [yotikz]", "Kosko4578/yotikz", Nv),
            ("VCRR", "sh4rron/vcrr", Nv),
            ("J-BOX", GitLab + "/j-group9013850/J-BOX", Nv), // its source is on gtahub, its releases on GitLab
            ("larp [VODKA]", VodkaRepo, Nv), // AMD is experimental in it
            ("larp [Tequila]", "recompdev/tequila", Nv), // a fork of VODKA, with its switches and settings
            // AMD
            ("larp [Jaxe]", GtaHub + "/MrEikka/jaxe", Amd),
            ("larp [LARPSLOP]", "wizard369op/wizardslop", Amd),
            ("larp [victory-bogdy]", BogdyRepo, Amd), // NVIDIA is experimental in it; its own switches: see Bogdy.cs
            // NVIDIA, AMD and Intel Arc
            ("larp [LarpCity]", LarpCityRepo, NvAmdArc),
            ("Kelvaroq", "fablinoo/kelvaroq", NvAmdArc), // its own extras: Kelvaroq.cs
        };


        static bool OnGtaHub(string repo) => repo.StartsWith(GtaHub + "/", StringComparison.OrdinalIgnoreCase);
        static bool OnGitLab(string repo) => repo.StartsWith(GitLab + "/", StringComparison.OrdinalIgnoreCase);

        /// <summary>owner/name (on GitHub), git.gtahub.st/owner/name or gitlab.com/owner/name.</summary>
        public static bool ValidRepo(string s) =>
            Regex.IsMatch(s ?? "", @"^(?:(?:" + Regex.Escape(GtaHub) + "|" + Regex.Escape(GitLab) + @")/)?[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$", RegexOptions.IgnoreCase);

        /// <summary>launcher.ini written before LarpCity and VODKA moved to gtahub names their GitHub repositories; this names
        /// the new ones there instead, so their updates keep coming (and a version kept with larp_pin stays kept).</summary>
        public static void MoveRepos(string launcherIni)
        {
            try
            {
                var ini = Package.ReadIni(launcherIni);
                var moved = new Dictionary<string, string>();
                foreach (var (old, now) in OldLarpCityRepos.Select(o => (o, LarpCityRepo)).Concat(new[] { (OldVodkaRepo, VodkaRepo) }))
                {
                    foreach (string key in new[] { "larp_repo", "larp_repo_installed" })
                        if (ini.TryGetValue(key, out string v) && v.Trim().Equals(old, StringComparison.OrdinalIgnoreCase)) moved[key] = now;
                    if (ini.TryGetValue("larp_pin", out string pin) && pin.StartsWith(old + "@", StringComparison.OrdinalIgnoreCase))
                        moved["larp_pin"] = now + pin.Substring(old.Length);
                }
                if (ini.TryGetValue("larp_repo", out string from) && from.Trim().Equals("larpcity/larp", StringComparison.OrdinalIgnoreCase))
                    moved["larp_build_name"] = "larp [LarpCity]";
                if (moved.Count > 0) Package.WriteIni(launcherIni, moved);
            }
            catch { }
            // a VODKA put aside for another build is kept under its repository's name
            try { Shelf.Move(Path.GetDirectoryName(launcherIni), OldVodkaRepo, VodkaRepo); } catch { }
        }

        /// <summary>Which of <see cref="Builds"/> a repository is, or -1 (a Custom fork). CNF and LarpCity share one
        /// repository, so the name picked (launcher.ini's larp_build_name) tells them apart; without it, the first one.</summary>
        public static int BuildIndex(string repo, string name = null)
        {
            bool From((string Label, string Repo, string[] Cards) b) => string.Equals(b.Repo, repo, StringComparison.OrdinalIgnoreCase);
            int named = Array.FindIndex(Builds, b => From(b) && string.Equals(b.Label, name, StringComparison.OrdinalIgnoreCase));
            return named >= 0 ? named : Array.FindIndex(Builds, From);
        }

        /// <summary>Whether a repository is one of the builds of larp Ignition offers by name (not a Custom fork).</summary>
        public static bool KnownLarp(string repo) => BuildIndex(repo) >= 0;

        /// <summary>larp's Fluxer server, where the official build of larp is.</summary>
        public const string FluxerInvite = "https://fluxer.gg/MuJHg9H3";

        /// <summary>Before the community larp is downloaded (installed or updated): asks "Are you sure?", the Yes
        /// button pressable only after 3 seconds. A third button opens larp's Fluxer server for the official build.</summary>
        public static bool ConfirmCommunityLarp(System.Windows.Forms.IWin32Window owner, bool update, string repo = DefaultLarpRepo)
        {
            int a = Dialog.Show(owner, L.T("Are you sure?"),
                L.F("This is not an official build of larp. It is a community version ({0}), made by its own authors.", repo)
                + "\n\n" + L.F("I recommend getting the official build of larp from larp's Fluxer server: {0}", FluxerInvite),
                new[] { L.T("Cancel"), L.T("Open the Fluxer server"), update ? L.T("Yes, update") : L.T("Yes, install") },
                primary: 2, cancel: 0, waitSeconds: 3);
            if (a == 1) try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(FluxerInvite) { UseShellExecute = true }); } catch { }
            return a == 2;
        }

        /// <summary>Said wherever larp is installed from its default repository: that larp is a community version.</summary>
        public static string CommunityNote(string repo) =>
            KnownLarp(repo)
                ? L.F("Note: the larp Ignition installs ({0}) is a community version of larp made by its own authors. It isn't the original larp, and Ignition didn't make it.", KnownLarp(repo) ? repo : DefaultLarpRepo)
                : null;
        public const string IgnitionRepo = "femurfracture/Ignition";

        public sealed class Asset
        {
            public string Name, Url; public long Size;
            public List<Asset> Parts; // a zip published in pieces (name.zip.001, .002, ...), in order; null for a whole file
        }
        public sealed class Release
        {
            public string Tag, Name, Page, Body;
            public bool Prerelease;
            public DateTime Published;
            public List<Asset> Assets = new List<Asset>();
        }

        /// <summary>A larp download that suits this PC: the release, its version and the zip to get.</summary>
        public sealed class LarpOffer
        {
            public Release Release; public Version Version; public Asset Asset;
            public string Flavour; // "nvidia" or "amd"
            public string Repo;    // the GitHub repository it is from
            public bool IsPatch => Asset.Name.IndexOf("-UPDATE", StringComparison.OrdinalIgnoreCase) >= 0;
            // a fork whose tags name no version (perf-stack/21052c57) is shown by its tag
            public string Describe => (Version.Major == 0 && Version.Minor == 0 && Release != null ? Release.Tag : "v" + Version)
                                      + " (" + (Flavour == "amd" ? "AMD" : "NVIDIA") + ")";
        }

        static GitHub()
        {
            // .NET Framework 4.8 may still default to TLS 1.0, which GitHub refuses
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
        }

        static HttpWebRequest Request(string url)
        {
            var r = (HttpWebRequest)WebRequest.Create(url);
            r.UserAgent = "Ignition-launcher";
            r.Accept = "application/vnd.github+json";
            r.Timeout = 15000;
            r.ReadWriteTimeout = 30000;
            r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            return r;
        }

        /// <summary>Where the last answer for a repository is kept. GitHub allows 60 requests an hour for each internet
        /// address (a VPN shares one with many others): the check at start uses an answer less than an hour old, and the
        /// last answer when GitHub refuses; only Check now always asks.</summary>
        static string CacheFile(string repo, string ext) =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ignition", "github",
                         repo.Replace('/', '_') + ext);

        internal static string Fetch(string url, string repo, bool fresh)
        {
            string body = CacheFile(repo, ".json"), tag = CacheFile(repo, ".etag");
            try { if (!fresh && File.Exists(body) && DateTime.UtcNow - File.GetLastWriteTimeUtc(body) < TimeSpan.FromHours(1)) return File.ReadAllText(body); } catch { }
            var req = Request(url);
            try { if (File.Exists(body) && File.Exists(tag)) req.Headers[HttpRequestHeader.IfNoneMatch] = File.ReadAllText(tag).Trim(); } catch { }
            try
            {
                using (var resp = (HttpWebResponse)req.GetResponse())
                using (var rd = new StreamReader(resp.GetResponseStream()))
                {
                    string json = rd.ReadToEnd();
                    try
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(body));
                        File.WriteAllText(body, json);
                        string etag = resp.Headers["ETag"];
                        if (!string.IsNullOrEmpty(etag)) File.WriteAllText(tag, etag); else File.Delete(tag);
                    }
                    catch { }
                    return json;
                }
            }
            catch (WebException ex) when (ex.Response is HttpWebResponse r)
            {
                using (r)
                {
                    if (r.StatusCode == HttpStatusCode.NotModified && File.Exists(body)) { File.SetLastWriteTimeUtc(body, DateTime.UtcNow); return File.ReadAllText(body); }
                    if (!fresh && File.Exists(body)) return File.ReadAllText(body); // refused: the last answer will do at start
                    if ((int)r.StatusCode == 403 || (int)r.StatusCode == 429)
                    {
                        string when = "";
                        if (r.Headers["X-RateLimit-Remaining"] == "0" && long.TryParse(r.Headers["X-RateLimit-Reset"], out long reset))
                            when = " " + L.F("Try again after {0}.", DateTimeOffset.FromUnixTimeSeconds(reset).ToLocalTime().ToString("t", L.Culture));
                        throw new IOException(L.T("GitHub's check limit for your internet address is used up for now. Everyone on the same VPN or network shares it.") + when, ex);
                    }
                    throw;
                }
            }
        }

        /// <summary>The repository's releases, newest first (drafts aren't listed by GitHub).</summary>
        public static List<Release> Releases(string repo, bool fresh = true)
        {
            if (OnGitLab(repo)) return GitLabReleases(repo, fresh);
            // gtahub is a Gitea server: the same releases JSON as GitHub's, at its own address
            string url = OnGtaHub(repo)
                ? "https://" + GtaHub + "/api/v1/repos/" + repo.Substring(GtaHub.Length + 1) + "/releases?limit=30"
                : "https://api.github.com/repos/" + repo + "/releases?per_page=30";
            string json = Fetch(url, repo, fresh);
            var ser = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            var list = new List<Release>();
            foreach (var o in ser.Deserialize<object[]>(json).OfType<Dictionary<string, object>>())
            {
                var r = new Release
                {
                    Tag = o.TryGetValue("tag_name", out var t) ? t as string ?? "" : "",
                    Name = o.TryGetValue("name", out var n) ? n as string ?? "" : "",
                    Page = o.TryGetValue("html_url", out var h) ? h as string ?? "" : "",
                    Body = o.TryGetValue("body", out var bd) ? bd as string ?? "" : "",
                    Prerelease = o.TryGetValue("prerelease", out var p) && p is bool b && b,
                };
                if (o.TryGetValue("published_at", out var pa) && pa is string ps && DateTime.TryParse(ps, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var pt))
                    r.Published = pt;
                if (o.TryGetValue("assets", out var al) && al is object[] arr)
                    foreach (var a in arr.OfType<Dictionary<string, object>>())
                        r.Assets.Add(new Asset
                        {
                            Name = a.TryGetValue("name", out var an) ? an as string ?? "" : "",
                            Url = a.TryGetValue("browser_download_url", out var au) ? au as string ?? "" : "",
                            Size = a.TryGetValue("size", out var sz) ? Convert.ToInt64(sz) : 0,
                        });
                JoinParts(r.Assets);
                list.Add(r);
            }
            return list.OrderByDescending(r => r.Published).ToList();
        }

        /// <summary>A GitLab project's releases, newest first. GitLab's JSON names things its own way: the files are the
        /// release's links (a release coming later is left out).</summary>
        static List<Release> GitLabReleases(string repo, bool fresh)
        {
            string url = "https://" + GitLab + "/api/v4/projects/" + Uri.EscapeDataString(repo.Substring(GitLab.Length + 1)) + "/releases?per_page=30";
            string json = Fetch(url, repo, fresh);
            var ser = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue };
            string Text(Dictionary<string, object> o, string key) => o.TryGetValue(key, out var v) ? v as string ?? "" : "";
            var list = new List<Release>();
            foreach (var o in ser.Deserialize<object[]>(json).OfType<Dictionary<string, object>>())
            {
                if (o.TryGetValue("upcoming_release", out var up) && up is bool later && later) continue;
                var r = new Release { Tag = Text(o, "tag_name"), Name = Text(o, "name"), Body = Text(o, "description") };
                if (o.TryGetValue("_links", out var lk) && lk is Dictionary<string, object> links) r.Page = Text(links, "self");
                if (DateTime.TryParse(Text(o, "released_at"), null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var pt))
                    r.Published = pt;
                if (o.TryGetValue("assets", out var al) && al is Dictionary<string, object> assets && assets.TryGetValue("links", out var ls) && ls is object[] arr)
                    foreach (var a in arr.OfType<Dictionary<string, object>>())
                        r.Assets.Add(new Asset { Name = Text(a, "name"), Url = Text(a, "url") });
                JoinParts(r.Assets);
                list.Add(r);
            }
            return list.OrderByDescending(r => r.Published).ToList();
        }

        /// <summary>Puts one zip in place of the pieces it is published in (victory-bogdy's name.zip.001 to .004: gtahub
        /// limits a file's size). A zip with a piece missing is left out.</summary>
        static void JoinParts(List<Asset> assets)
        {
            var pieces = assets.Select(a => (Asset: a, Match: Regex.Match(a.Name, @"^(.+\.zip)\.(\d{3})$", RegexOptions.IgnoreCase))).Where(x => x.Match.Success).ToList();
            foreach (var zip in pieces.GroupBy(x => x.Match.Groups[1].Value, StringComparer.OrdinalIgnoreCase))
            {
                var parts = zip.OrderBy(x => x.Match.Groups[2].Value, StringComparer.Ordinal).ToList();
                if (parts.Where((x, i) => int.Parse(x.Match.Groups[2].Value) != i + 1).Any()) continue;
                if (assets.Any(a => a.Name.Equals(zip.Key, StringComparison.OrdinalIgnoreCase))) continue; // the whole zip is there too
                assets.Add(new Asset { Name = zip.Key, Size = parts.Sum(x => x.Asset.Size), Parts = parts.Select(x => x.Asset).ToList() });
            }
        }

        /// <summary>Which larp build suits this PC's graphics card: "amd" when it has an AMD Radeon and no NVIDIA card,
        /// otherwise "nvidia" (larp's main build).</summary>
        public static string GpuFlavour()
        {
            bool nvidia = false, amd = false;
            try
            {
                // the display adapters' driver entries
                using (var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                    if (cls != null)
                        foreach (string sub in cls.GetSubKeyNames())
                        {
                            if (!Regex.IsMatch(sub, @"^\d{4}$")) continue;
                            try
                            {
                                using (var k = cls.OpenSubKey(sub))
                                {
                                    string s = ((k?.GetValue("DriverDesc") as string) ?? "") + " " + ((k?.GetValue("ProviderName") as string) ?? "");
                                    if (s.IndexOf("NVIDIA", StringComparison.OrdinalIgnoreCase) >= 0) nvidia = true;
                                    if (Regex.IsMatch(s, @"\b(AMD|Radeon|Advanced Micro Devices|ATI)\b", RegexOptions.IgnoreCase)) amd = true;
                                }
                            }
                            catch { }
                        }
            }
            catch { }
            return amd && !nvidia ? "amd" : "nvidia";
        }

        /// <summary>The build chosen in Settings ("nvidia" or "amd"), or the one that suits the graphics card ("auto").</summary>
        public static string Flavour(string choice) =>
            choice != null && (choice.Equals("nvidia", StringComparison.OrdinalIgnoreCase) || choice.Equals("amd", StringComparison.OrdinalIgnoreCase))
                ? choice.ToLowerInvariant() : GpuFlavour();

        // larp's zips: larp-v1.1.12.2-windows-amd-FULL.zip, and larpcity's larp-v1.2.4-windows-FULL.zip (NVIDIA, no flavour
        // named), larp-v1.2.4-amd-windows-amd-UPDATE.zip, larp-v1.2.5-rc.1-windows-FULL.zip, larp-v1.3.1-amd-rc.3-windows-amd-FULL.zip,
        // larp-v1.3.1-rc.3-test1-windows-nvidia-UPDATE.zip, larp-v1.2.4-amd-full-4-windows-FULL.zip
        // (tags is named, so it is numbered after the others: Groups[2] stays the flavour, Groups[3] FULL or UPDATE)
        static readonly Regex LarpAsset = new Regex(@"^larp-v(\d+(?:\.\d+){1,3})(?<tags>(?:-[a-z0-9]+(?:\.\d+)?)*)-windows(?:-(\w+?))?-(FULL|UPDATE)\.zip$", RegexOptions.IgnoreCase);

        /// <summary>True for the name of one of larp's own release zips (larp-v1.2.4-windows-FULL.zip).</summary>
        public static bool IsLarpZip(string name) => LarpAsset.IsMatch(name ?? "");

        /// <summary>The flavour a larp zip's name gives ("nvidia" when it names none, as larpcity's NVIDIA builds). It can
        /// also sit among the tags before -windows (larp-v1.2.4-amd-full-windows-FULL.zip).</summary>
        static string AssetFlavour(Match m)
        {
            if (m.Groups[2].Success && m.Groups[2].Value.Length > 0) return m.Groups[2].Value;
            var tag = Regex.Match(m.Groups["tags"].Value, @"-(amd|arc)(?=-|$)", RegexOptions.IgnoreCase);
            return tag.Success ? tag.Groups[1].Value.ToLowerInvariant() : "nvidia";
        }

        /// <summary>The newest larp release for <paramref name="flavour"/>, as the zip to download: the small UPDATE zip
        /// when <paramref name="installed"/> is the same minor version (its DLLs and upscalers are then current), the
        /// FULL zip otherwise. NVIDIA builds come from stable releases (test releases only if there is no stable one);
        /// AMD builds are all published as tests. Null if there is none.</summary>
        public static LarpOffer FindLarp(List<Release> releases, string flavour, Version installed, string installedFlavour = null)
        {
            // switching between the NVIDIA and AMD builds needs the whole package, not just the update
            if (installedFlavour != null && !installedFlavour.Equals(flavour, StringComparison.OrdinalIgnoreCase)) installed = null;
            LarpOffer best = null;
            foreach (bool allowPre in flavour == "amd" ? new[] { true } : new[] { false, true })
            {
                foreach (var r in releases)
                {
                    if (r.Prerelease && !allowPre) continue;
                    foreach (var a in r.Assets)
                    {
                        var m = LarpAsset.Match(a.Name);
                        if (!m.Success || !AssetFlavour(m).Equals(flavour, StringComparison.OrdinalIgnoreCase)) continue;
                        if (!Version.TryParse(m.Groups[1].Value, out var v)) continue;
                        if (best != null && v < best.Version) continue;
                        if (best == null || v > best.Version) best = new LarpOffer { Release = r, Version = v, Flavour = flavour.ToLowerInvariant() };
                    }
                }
                if (best != null) break;
            }
            if (best == null) return AnyZip(releases, flavour);
            bool patchOk = installed != null && installed.Major == best.Version.Major && installed.Minor == best.Version.Minor;
            var zips = best.Release.Assets.Where(a =>
            {
                var m = LarpAsset.Match(a.Name);
                return m.Success && AssetFlavour(m).Equals(flavour, StringComparison.OrdinalIgnoreCase) && Version.TryParse(m.Groups[1].Value, out var v) && v == best.Version;
            }).ToList();
            best.Asset = zips.FirstOrDefault(a => a.Name.EndsWith((patchOk ? "-UPDATE" : "-FULL") + ".zip", StringComparison.OrdinalIgnoreCase)) ?? zips.FirstOrDefault(a => a.Name.EndsWith("-FULL.zip", StringComparison.OrdinalIgnoreCase));
            return best.Asset == null ? null : best;
        }

        static readonly Regex AuraZip = new Regex(@"^AURA-(RX580-)?v\d+(?:\.\d+)+(-amd)?(?:-|\.zip$)", RegexOptions.IgnoreCase);

        /// <summary>Which cards a zip of Aura's is for, null for any other zip. Aura publishes each version as three
        /// releases: AURA-v1.1.0-NVIDIA-windows.zip (AURA-v1.0.3-windows-FULL.zip before), AURA-v1.1.0-AMD-windows.zip and
        /// AURA-RX580-v1.1.0-windows.zip. The last is another program (victory-rx580), which its own script patches and
        /// starts with its own switches, so it is never taken.</summary>
        static string AuraFlavour(string zip)
        {
            if ((zip ?? "").StartsWith("AURA-my-setup", StringComparison.OrdinalIgnoreCase)) return "none"; // its author's own copy, "not a release"
            var m = AuraZip.Match(zip ?? "");
            return !m.Success ? null : m.Groups[1].Success ? "rx580" : m.Groups[2].Success ? "amd" : "nvidia";
        }

        /// <summary>For a repository whose zips aren't named as larp's (a fork): the newest release with a zip, its
        /// version from the tag; a zip naming the flavour or FULL is preferred. The zip is checked for bin\larp.exe
        /// before anything is installed.</summary>
        static LarpOffer AnyZip(List<Release> releases, string flavour)
        {
            foreach (bool allowPre in new[] { false, true })
                foreach (var r in releases)
                {
                    if (r.Prerelease && !allowPre) continue;
                    if (r.Tag.StartsWith("launcher-", StringComparison.OrdinalIgnoreCase)) continue; // victory-bogdy's own launcher, with its DLSS and PowerShell zips
                    var zips = r.Assets.Where(a => a.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
                                                   && a.Name.IndexOf("UPDATE", StringComparison.OrdinalIgnoreCase) < 0
                                                   && a.Name.IndexOf("dropin", StringComparison.OrdinalIgnoreCase) < 0 // Larp More Better's update from one version
                                                   && a.Name.IndexOf("source", StringComparison.OrdinalIgnoreCase) < 0
                                                   && a.Name.IndexOf("linux", StringComparison.OrdinalIgnoreCase) < 0
                                                   && !a.Name.StartsWith("virage-", StringComparison.OrdinalIgnoreCase) // a tool beside VODKA 0.9.0's own zip
                                                   && (AuraFlavour(a.Name) ?? flavour).Equals(flavour, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (zips.Count == 0) continue;
                    Version v = PackageUpdate.ParseVersion(r.Tag) ?? new Version(0, 0);
                    // the zip naming the release's version (LARP-no-rtx-v1.3.4-stable.zip, not a test zip beside it)
                    string ver = v.ToString();
                    var a0 = zips.FirstOrDefault(a => a.Name.IndexOf(flavour, StringComparison.OrdinalIgnoreCase) >= 0)
                          ?? zips.FirstOrDefault(a => a.Name.IndexOf("FULL", StringComparison.OrdinalIgnoreCase) >= 0)
                          ?? zips.FirstOrDefault(a => a.Name.IndexOf(ver, StringComparison.OrdinalIgnoreCase) >= 0) ?? zips[0];
                    return new LarpOffer { Release = r, Version = v, Asset = a0, Flavour = flavour.ToLowerInvariant() };
                }
            return null;
        }

        /// <summary>Every release of a larp build that has a whole package for <paramref name="flavour"/>, newest first:
        /// the versions Settings > Version offers. A repository with larp's own zip names takes only those zips (of this
        /// flavour); a fork takes a zip as <see cref="AnyZip"/> picks it.</summary>
        public static List<LarpOffer> LarpVersions(List<Release> releases, string flavour)
        {
            bool larpNamed = releases.Any(r => r.Assets.Any(a => IsLarpZip(a.Name)));
            var list = new List<LarpOffer>();
            foreach (var r in releases)
            {
                LarpOffer o;
                if (larpNamed)
                {
                    var full = r.Assets.FirstOrDefault(a =>
                    {
                        var m = LarpAsset.Match(a.Name);
                        return m.Success && AssetFlavour(m).Equals(flavour, StringComparison.OrdinalIgnoreCase)
                               && m.Groups[3].Value.Equals("FULL", StringComparison.OrdinalIgnoreCase);
                    });
                    o = full != null && Version.TryParse(LarpAsset.Match(full.Name).Groups[1].Value, out var v)
                        ? new LarpOffer { Release = r, Version = v, Asset = full, Flavour = flavour.ToLowerInvariant() } : null;
                }
                else o = AnyZip(new List<Release> { r }, flavour);
                if (o != null) list.Add(o);
            }
            return list;
        }

        /// <summary>A Ignition release newer than this one with a zip (or exe) to download, or null.</summary>
        public static Release FindIgnition(List<Release> releases, Version current, out Version version, out Asset asset)
        {
            version = null; asset = null;
            foreach (var r in releases.Where(r => !r.Prerelease))
            {
                var m = Regex.Match(r.Tag, @"(\d+(?:\.\d+){1,3})(?:-(\d+))?");
                if (!m.Success || !Version.TryParse(m.Groups[1].Value, out var v)) continue;
                if (m.Groups[2].Success && v.Revision < 0) v = new Version(v.Major, v.Minor, Math.Max(0, v.Build), int.Parse(m.Groups[2].Value));
                // from 1.8.0 the zip is Ignition-x.y.z-win64.zip with Ignition.exe; the bare Launcher.exe beside it is for 1.7 and older
                var a = r.Assets.FirstOrDefault(x => Regex.IsMatch(x.Name, @"^Ignition-[\d.]+(?:-\d+)?(?:-win64)?\.zip$", RegexOptions.IgnoreCase))
                     ?? r.Assets.FirstOrDefault(x => IsIgnitionExe(x.Name));
                if (a == null) continue;
                if (version == null || v > version) { version = v; asset = a; }
            }
            if (version == null || Norm(version) <= Norm(current)) { version = null; asset = null; return null; }
            var found = asset;
            return releases.First(r => r.Assets.Contains(found));
        }

        static Version Norm(Version v) => new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));

        /// <summary>This launcher's own version (from the build).</summary>
        public static Version IgnitionVersion => typeof(GitHub).Assembly.GetName().Version;

        /// <summary>The version as people read it: 1.9.2, or 1.9.2-1 for a fix release of 1.9.2 (version 1.9.2.1, tag v1.9.2.1).</summary>
        public static string IgnitionVersionText => VersionText(IgnitionVersion);
        public static string VersionText(Version v) => v.ToString(3) + (v.Revision > 0 ? "-" + v.Revision : "");

        /// <summary>Where downloads go until they are installed: %LOCALAPPDATA%\Ignition\downloads.</summary>
        public static string DownloadDir
        {
            get
            {
                string d = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Ignition", "downloads");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        /// <summary>Downloads an asset into the downloads folder and returns the file. <paramref name="progress"/> gets
        /// 0 to 1. The file is written as .part and renamed when it is complete, and its size is checked. A connection
        /// that drops on the way (gtahub's file server does) goes on from where it stopped; five drops in a row with
        /// nothing new give up.</summary>
        public static string Download(Asset a, Action<double> progress, CancellationToken cancel)
        {
            string dest = Path.Combine(DownloadDir, Path.GetFileName(a.Name));
            if (File.Exists(dest) && a.Size > 0 && new FileInfo(dest).Length == a.Size) { progress?.Invoke(1); return dest; } // got it before
            if (a.Parts != null) return DownloadParts(a, dest, progress, cancel);
            string part = dest + ".part";
            long total = a.Size, got = 0;
            using (var f = File.Create(part))
            {
                var buf = new byte[1 << 16];
                int lastPct = -1;
                for (int failed = 0; ;)
                {
                    cancel.ThrowIfCancellationRequested();
                    long before = got;
                    try
                    {
                        var req = Request(a.Url);
                        req.Accept = "application/octet-stream";
                        req.Timeout = 30000; // a slow connection gets longer to answer than the quick checks do
                        req.AutomaticDecompression = DecompressionMethods.None; // the file's own bytes, so a range fits them
                        if (got > 0) req.AddRange(got);
                        using (var resp = (HttpWebResponse)req.GetResponse())
                        using (var src = resp.GetResponseStream())
                        {
                            // a server that can't go on from the middle sends the whole file again
                            if (got > 0 && resp.StatusCode != HttpStatusCode.PartialContent) { got = before = 0; f.SetLength(0); f.Position = 0; }
                            if (total <= 0 && resp.ContentLength > 0) total = got + resp.ContentLength;
                            int n;
                            while ((n = src.Read(buf, 0, buf.Length)) > 0)
                            {
                                cancel.ThrowIfCancellationRequested();
                                f.Write(buf, 0, n);
                                got += n;
                                if (total > 0)
                                {
                                    int pct = (int)(got * 100 / total);
                                    if (pct != lastPct) { lastPct = pct; progress?.Invoke(Math.Min(1, got / (double)total)); }
                                }
                            }
                        }
                        if (total <= 0 || got >= total) break;
                        throw new IOException("The download was cut short (" + got + " of " + total + " bytes).");
                    }
                    catch (Exception ex) when ((ex is IOException || ex is WebException) && !Refused(ex))
                    {
                        if (total > 0 && got == total) break; // dropped after the last byte
                        failed = got > before ? 0 : failed + 1;
                        if (failed >= 5) throw;
                        if (cancel.WaitHandle.WaitOne(TimeSpan.FromSeconds(1 + failed))) cancel.ThrowIfCancellationRequested();
                    }
                }
            }
            if (a.Size > 0 && got != a.Size) throw new IOException("The download has the wrong size (" + got + " of " + a.Size + " bytes).");
            if (File.Exists(dest)) File.Delete(dest);
            File.Move(part, dest);
            return dest;
        }

        /// <summary>Downloads the pieces of a zip one after another and joins them in order.</summary>
        static string DownloadParts(Asset a, string dest, Action<double> progress, CancellationToken cancel)
        {
            string joined = dest + ".part";
            long done = 0;
            using (var to = File.Create(joined))
                foreach (var piece in a.Parts)
                {
                    long before = done;
                    string file = Download(piece, p => progress?.Invoke(a.Size > 0 ? Math.Min(1, (before + p * piece.Size) / a.Size) : 0), cancel);
                    using (var from = File.OpenRead(file)) from.CopyTo(to);
                    File.Delete(file);
                    done += piece.Size;
                }
            long got = new FileInfo(joined).Length;
            if (a.Size > 0 && got != a.Size) throw new IOException("The download has the wrong size (" + got + " of " + a.Size + " bytes).");
            if (File.Exists(dest)) File.Delete(dest);
            File.Move(joined, dest);
            return dest;
        }

        /// <summary>The server said no (404, 403), so asking again doesn't help.</summary>
        static bool Refused(Exception ex) =>
            ex is WebException w && w.Response is HttpWebResponse r && (int)r.StatusCode >= 400 && (int)r.StatusCode < 500 && (int)r.StatusCode != 408 && (int)r.StatusCode != 429;

        /// <summary>Removes downloads that are done with (anything in the downloads folder).</summary>
        public static void ClearDownloads()
        {
            try { foreach (string f in Directory.GetFiles(DownloadDir)) try { File.Delete(f); } catch { } } catch { }
        }

        /// <summary>Replaces the running launcher with the one in <paramref name="download"/> (a zip with Ignition.exe,
        /// or the exe itself). The running exe is renamed to .old (Windows allows that) and removed at the next start.
        /// Returns the path of the new exe, to start.</summary>
        public static string ReplaceLauncher(string download)
        {
            string self = Path.GetFullPath(typeof(GitHub).Assembly.Location);
            string fresh = self + ".new", old = self + ".old";
            if (File.Exists(fresh)) File.Delete(fresh);
            if (download.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                using (var z = ZipFile.OpenRead(download))
                {
                    var e = z.Entries.Where(x => IsIgnitionExe(x.Name))
                                 .OrderBy(x => x.Name.Equals("Ignition.exe", StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(x => x.FullName.Length).FirstOrDefault()
                         ?? throw new InvalidDataException("The download has no Ignition.exe in it.");
                    e.ExtractToFile(fresh);
                }
            }
            else File.Copy(download, fresh);
            if (File.Exists(old)) File.Delete(old);
            File.Move(self, old);
            try { File.Move(fresh, self); }
            catch { File.Move(old, self); throw; }
            try { new FileInfo(old).Attributes |= FileAttributes.Hidden; } catch { }
            return self;
        }

        /// <summary>Ignition's own exe: Ignition.exe, or Launcher.exe as it was called up to 1.7.</summary>
        public static bool IsIgnitionExe(string name) =>
            name.Equals("Ignition.exe", StringComparison.OrdinalIgnoreCase) || name.Equals("Launcher.exe", StringComparison.OrdinalIgnoreCase);

        /// <summary>Removes the launcher an earlier self-update left (Ignition.exe.old), once it has quit.</summary>
        public static void CleanupOldLauncher()
        {
            string old = Path.GetFullPath(typeof(GitHub).Assembly.Location) + ".old";
            if (!File.Exists(old)) return;
            for (int i = 0; i < 20; i++)
            {
                try { File.Delete(old); return; }
                catch { Thread.Sleep(250); } // the old one may still be closing
            }
        }
    }
}
