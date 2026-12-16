// The mod browser's catalog and installer. The catalog is mods.json in Ignition's repository (read from
// raw.githubusercontent.com, which GitHub's 60-an-hour limit doesn't count): each mod with what it is and the steps
// that install it. Installing follows the steps and notes every file written (and keeps any file it replaced) in
// installed-mods.json, so uninstalling puts the folder back as it was. The format is in MODS.md.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace Ignition
{
    sealed class ModInfo
    {
        public string Id, Name, Author, Version, Summary, Category, Description, Picture, Page, Download;
        public string Repo, AssetPattern; // a mod that follows its GitHub releases: the newest one's version and file
        public List<string> Gallery = new List<string>(); // the list's own "gallery": pictures and videos from the mod's repository
        public List<Dictionary<string, object>> Steps = new List<Dictionary<string, object>>();
        // the list's "branches": other versions to install from a branch of the repository (Modmee's testing); the
        // releases are the normal version
        public List<ModBranch> Branches = new List<ModBranch>();
        public string Branch; // the branch this copy of the mod installs from, or null for its releases
        // the list's "commit": a branch whose newest commit is the mod's own version, for a mod with no releases
        // (cnf-ultrawide); its version is the commit ("209592c")
        public string CommitBranch;

        /// <summary>A download of a whole commit from GitHub (a branch's, or "commit"'s): its files sit in one folder
        /// (repo-commit/), which the steps start inside.</summary>
        public bool RepoZip => Download != null && Download.StartsWith("https://codeload.github.com/", StringComparison.OrdinalIgnoreCase);

        /// <summary>The mod as it installs from <paramref name="branch"/> (null: its releases), or null when the list
        /// has no such branch.</summary>
        public ModInfo On(string branch)
        {
            if (string.IsNullOrEmpty(branch)) return Branch == null ? this : null;
            var b = Branches.FirstOrDefault(x => x.Name == branch);
            if (b == null || b.Download == null) return null;
            var c = (ModInfo)MemberwiseClone();
            c.Branch = b.Name; c.Version = b.Version; c.Download = b.Download;
            return c;
        }

        /// <summary>A branch's version is "branch@commit" (testing@c244827): which branch it is, or null for a release.</summary>
        public static string BranchOf(string version)
        {
            int at = version?.IndexOf('@') ?? -1;
            return at > 0 ? version.Substring(0, at) : null;
        }

        /// <summary>A version as the page shows it: "v0.22.8", or "Testing c244827" for a branch.</summary>
        public string VersionText(string version)
        {
            if (string.IsNullOrEmpty(version)) return null;
            string branch = BranchOf(version);
            if (branch == null) return "v" + version.TrimStart('v');
            return BranchLabel(branch) + " " + version.Substring(branch.Length + 1);
        }

        /// <summary>The name of a version to choose: "Normal" for the releases, or the branch's label.</summary>
        public string BranchLabel(string branch) => branch == null ? L.T("Normal") : Branches.FirstOrDefault(x => x.Name == branch)?.Label ?? branch;
    }

    /// <summary>A branch of a mod's repository to install from: its newest commit is its version.</summary>
    sealed class ModBranch
    {
        public string Name, Label, Version, Download;
    }

    /// <summary>A picture or a video in a mod's gallery: Picture is what is shown (a video's thumbnail, or null when it
    /// has none), Video the link that plays it (null for a picture).</summary>
    sealed class ModMedia
    {
        public string Picture, Video;
        public bool IsVideo => Video != null;
    }

    static class ModCatalog
    {
        public static readonly string CatalogUrl = "https://raw.githubusercontent.com/" + GitHub.IgnitionRepo + "/main/mods.json";

        static ModCatalog()
        {
            try { ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12; } catch { }
        }

        static HttpWebRequest Request(string url)
        {
            var r = (HttpWebRequest)WebRequest.Create(url);
            r.UserAgent = "Ignition-launcher";
            r.Timeout = 15000;
            r.ReadWriteTimeout = 30000;
            r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            return r;
        }

        public static byte[] GetBytes(string url)
        {
            using (var resp = Request(url).GetResponse())
            using (var src = resp.GetResponseStream())
            using (var ms = new MemoryStream()) { src.CopyTo(ms); return ms.ToArray(); }
        }

        static string Str(Dictionary<string, object> d, string k) => d.TryGetValue(k, out object v) && v != null ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : null;

        /// <summary>The mods in the catalog (a fresh copy each time: the list is small). IGNITION_MODS_URL names another
        /// list, a URL or a file on this PC, to try a list before it is published. For Darner (<paramref name="darner"/>)
        /// a mod's "darner" object gives what differs there (its own asset, steps, summary or description); a mod without
        /// one is listed only when it is all VISE's (plugins, scripts, vfs), which runs beside darner.exe the same way,
        /// and "darner": false leaves it out.</summary>
        public static List<ModInfo> Load(bool fresh = false, bool darner = false)
        {
            string other = Environment.GetEnvironmentVariable("IGNITION_MODS_URL")?.Trim();
            bool local = !string.IsNullOrEmpty(other) && File.Exists(other);
            string json = local ? File.ReadAllText(other)
                : Encoding.UTF8.GetString(GetBytes(!string.IsNullOrEmpty(other) ? other : CatalogUrl + "?t=" + DateTime.UtcNow.Ticks));
            var root = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(json);
            var list = new List<ModInfo>();
            if (root == null || !root.TryGetValue("mods", out object mods) || !(mods is System.Collections.ArrayList arr)) return list;
            foreach (var o in arr.OfType<Dictionary<string, object>>())
            {
                var m = new ModInfo
                {
                    Id = Str(o, "id"), Name = Str(o, "name"), Author = Str(o, "author"), Version = Str(o, "version"),
                    Summary = Str(o, "summary"), Category = Str(o, "category"),
                    Description = Str(o, "description"), Picture = Str(o, "picture"), Page = Str(o, "page"), Download = Str(o, "download"),
                    Repo = Str(o, "github"), AssetPattern = Str(o, "asset"),
                };
                // "ignition": the oldest Ignition that installs it right (a step option older ones don't know)
                if (Str(o, "ignition") is string need && Version.TryParse(need, out Version needed)
                    && typeof(ModCatalog).Assembly.GetName().Version < needed) continue;
                if (o.TryGetValue("steps", out object st) && st is System.Collections.ArrayList sa)
                    m.Steps = sa.OfType<Dictionary<string, object>>().ToList();
                if (darner)
                {
                    o.TryGetValue("darner", out object dv);
                    if (dv is Dictionary<string, object> dd)
                    {
                        if (Str(dd, "asset") is string da) m.AssetPattern = da;
                        if (Str(dd, "summary") is string ds) m.Summary = ds;
                        if (Str(dd, "description") is string dt) m.Description = dt;
                        if (Str(dd, "download") is string dl) m.Download = dl;
                        if (dd.TryGetValue("steps", out object dst) && dst is System.Collections.ArrayList dsa)
                            m.Steps = dsa.OfType<Dictionary<string, object>>().ToList();
                    }
                    else if (dv is bool db ? !db : !AllVise(m.Steps)) continue;
                }
                if (Str(o, "commit") is string cb && Regex.IsMatch(cb, @"^[A-Za-z0-9._-]+(/[A-Za-z0-9._-]+)*$")) m.CommitBranch = cb;
                if (o.TryGetValue("branches", out object br) && br is System.Collections.ArrayList bl)
                    foreach (var b in bl.OfType<Dictionary<string, object>>())
                        if (Str(b, "name") is string bn && Regex.IsMatch(bn, @"^[A-Za-z0-9._-]+(/[A-Za-z0-9._-]+)*$"))
                            m.Branches.Add(new ModBranch { Name = bn, Label = Str(b, "label") ?? bn });
                if (o.TryGetValue("gallery", out object ga) && ga is System.Collections.ArrayList gl)
                    m.Gallery = gl.OfType<string>().Where(u => u.StartsWith("https://", StringComparison.OrdinalIgnoreCase)).ToList();
                if (m.Repo != null && !Regex.IsMatch(m.Repo, @"^[A-Za-z0-9._-]+/[A-Za-z0-9._-]+$")) m.Repo = null;
                if (string.IsNullOrWhiteSpace(m.Page) && m.Repo != null) m.Page = "https://github.com/" + m.Repo; // the original repository
                // every mod has a cover (the mod's own, from its page): one without isn't listed
                if (string.IsNullOrWhiteSpace(m.Picture) || !m.Picture.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) continue;
                if (!string.IsNullOrWhiteSpace(m.Id) && Regex.IsMatch(m.Id, @"^[A-Za-z0-9._-]+$") && (!string.IsNullOrWhiteSpace(m.Download) || m.Repo != null))
                    { if (m.Name == null) m.Name = m.Id; list.Add(m); }
            }
            foreach (var m in list.Where(x => x.Repo != null))
            {
                if (m.CommitBranch != null)
                    Ask(fresh, f => FromCommit(m, f)); // not offered while its commit can't be read
                else Ask(fresh, f => FromReleases(m, f)); // keeps the list's own version and download, if it has them
                foreach (var b in m.Branches)
                    Ask(fresh, f => FromBranch(m, b, f)); // not offered while its commit can't be read
            }
            return list;
        }

        /// <summary>Asks GitHub; when a fresh answer is refused (its hourly limit for this address is used up, or no
        /// connection), the last answer it gave will do, so the mods keep their versions and downloads.</summary>
        static void Ask(bool fresh, Action<bool> read)
        {
            try { read(fresh); }
            catch
            {
                if (fresh)
                    try { read(false); } catch { }
            }
        }

        /// <summary>Whether a mod's steps put files only in VISE's folders (no steps: plugins and scripts), so it runs
        /// wherever VISE does.</summary>
        static bool AllVise(List<Dictionary<string, object>> steps) => steps.All(st =>
            !st.ContainsKey("ini") && (st.ContainsKey("copy") || st.ContainsKey("bundled"))
            && Str(st, "to") is string to && new[] { "plugins", "scripts", "vfs" }.Contains(to.Replace('\\', '/').Trim('/').Split('/')[0].ToLowerInvariant()));

        /// <summary>A mod with "github": its newest release with a file matching "asset" gives the version (the tag,
        /// without a leading v) and the download. Pre-releases count only when there is nothing else.</summary>
        static void FromReleases(ModInfo m, bool fresh)
        {
            var rx = new Regex(string.IsNullOrEmpty(m.AssetPattern) ? @"\.zip$" : m.AssetPattern, RegexOptions.IgnoreCase);
            var releases = GitHub.Releases(m.Repo, fresh);
            foreach (bool pre in new[] { false, true })
                foreach (var r in releases.Where(x => x.Prerelease == pre))
                {
                    var a = r.Assets.FirstOrDefault(x => rx.IsMatch(x.Name));
                    if (a == null) continue;
                    m.Version = Regex.Replace(r.Tag ?? "", "^[vV]", "");
                    // a tag with its stage first ("alpha-2.0") reads like the others: 2.0-alpha, not "valpha-2.0"
                    var staged = Regex.Match(m.Version, @"^([A-Za-z]+)[-_. ]?v?(\d[\w.]*)$");
                    if (staged.Success) m.Version = staged.Groups[2].Value + "-" + staged.Groups[1].Value.ToLowerInvariant();
                    m.Download = a.Url;
                    return;
                }
        }

        /// <summary>A branch's newest commit gives its version (branch@commit) and the download: GitHub's zip of that commit.</summary>
        /// <summary>A mod with "commit" and no releases: the newest commit of that branch is its version and download.</summary>
        static void FromCommit(ModInfo m, bool fresh)
        {
            string json = GitHub.Fetch("https://api.github.com/repos/" + m.Repo + "/commits/" + m.CommitBranch, m.Repo + "@" + m.CommitBranch.Replace('/', '_'), fresh);
            var o = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(json);
            string sha = o != null ? Str(o, "sha") : null;
            if (sha == null || sha.Length < 7) return;
            m.Version = sha.Substring(0, 7);
            m.Download = "https://codeload.github.com/" + m.Repo + "/zip/" + sha;
        }

        static void FromBranch(ModInfo m, ModBranch b, bool fresh)
        {
            string json = GitHub.Fetch("https://api.github.com/repos/" + m.Repo + "/commits/" + b.Name, m.Repo + "@" + b.Name.Replace('/', '_'), fresh);
            var o = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(json);
            string sha = o != null ? Str(o, "sha") : null;
            if (sha == null || sha.Length < 7) return;
            b.Version = b.Name + "@" + sha.Substring(0, 7);
            b.Download = "https://codeload.github.com/" + m.Repo + "/zip/" + sha;
        }

        static readonly Regex YouTube = new Regex(@"(?:youtube\.com/(?:watch\?(?:[^#\s]*&)?v=|embed/|shorts/)|youtu\.be/)([A-Za-z0-9_-]{11})", RegexOptions.IgnoreCase);
        static readonly Regex VideoFile = new Regex(@"\.(mp4|webm|mov|m4v)(\?|#|$)", RegexOptions.IgnoreCase);
        static readonly Regex Attachment = new Regex(@"^https://github\.com/user-attachments/assets/[0-9a-f-]+$", RegexOptions.IgnoreCase);
        static readonly Regex Badge = new Regex(@"shields\.io|badgen\.net|/badge|badge\.|\.svg(\?|#|$)|/workflows/|codecov|star-history", RegexOptions.IgnoreCase);

        // what a README shows, in the order it shows it: a linked picture (a video's thumbnail, most often), a picture,
        // an HTML picture (linked or not), an HTML video, or a link alone on its line (GitHub plays a video there)
        static readonly Regex Media = new Regex(
            @"\[!\[[^\]]*\]\((?<thumb>[^)\s]+)[^)]*\)\]\((?<link>[^)\s]+)[^)]*\)" +
            @"|!\[[^\]]*\]\((?<pic>[^)\s]+)[^)]*\)" +
            @"|<a\s[^>]*?href\s*=\s*[""'](?<link>[^""']+)[""'][^>]*>\s*<img\s[^>]*?src\s*=\s*[""'](?<thumb>[^""']+)[""'][^>]*>\s*</a>" +
            @"|<img\s[^>]*?src\s*=\s*[""'](?<pic>[^""']+)[""'][^>]*>" +
            @"|<(?:video|source)\s[^>]*?src\s*=\s*[""'](?<video>[^""']+)[""'][^>]*>" +
            @"|^[ \t]*<?(?<bare>https://[^\s<>]+?)>?[ \t]*$",
            RegexOptions.IgnoreCase | RegexOptions.Multiline);

        /// <summary>A mod's gallery: its cover first, then the list's own "gallery", then the pictures and videos its
        /// repository's README shows (badges left out). The README is read from raw.githubusercontent.com.</summary>
        public static List<ModMedia> Gallery(ModInfo m)
        {
            var found = new List<ModMedia>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Add(ModMedia x)
            {
                if (x == null || found.Count >= 16) return;
                if (x.Picture != null && !x.Picture.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) x.Picture = null;
                if (x.Video != null && !x.Video.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return;
                if (x.Picture == null && x.Video == null) return;
                if (seen.Add(x.Video ?? x.Picture)) found.Add(x);
            }
            Add(new ModMedia { Picture = m.Picture });
            foreach (string u in m.Gallery) Add(Classify(u, null, m.Repo, true));
            if (m.Repo == null) return found;
            string readme = null;
            foreach (string f in new[] { "README.md", "readme.md", "Readme.md" })
                try { readme = Encoding.UTF8.GetString(GetBytes("https://raw.githubusercontent.com/" + m.Repo + "/HEAD/" + f)); break; } catch { }
            if (readme == null) return found;
            readme = Regex.Replace(readme, @"```.*?```", "", RegexOptions.Singleline); // code blocks show no pictures
            readme = Regex.Replace(readme, @"<!--.*?-->", "", RegexOptions.Singleline);
            foreach (Match x in Media.Matches(readme))
            {
                if (x.Groups["link"].Success) Add(Classify(x.Groups["link"].Value, x.Groups["thumb"].Value, m.Repo, false));
                else if (x.Groups["pic"].Success) Add(Classify(x.Groups["pic"].Value, null, m.Repo, true));
                else if (x.Groups["video"].Success) { string v = Resolve(x.Groups["video"].Value, m.Repo); if (v != null) Add(new ModMedia { Video = v }); }
                else if (x.Groups["bare"].Success)
                {
                    string u = x.Groups["bare"].Value;
                    if (YouTube.IsMatch(u) || VideoFile.IsMatch(u) || Attachment.IsMatch(u)) Add(Classify(u, null, m.Repo, false));
                }
            }
            return found;
        }

        /// <summary>One gallery entry from a link (and the picture shown for it, when it has one). A YouTube link shows
        /// the video's own thumbnail; a video file plays in the browser.</summary>
        static ModMedia Classify(string url, string thumb, string repo, bool picture)
        {
            url = Resolve(url, repo);
            thumb = thumb == null ? null : Resolve(thumb, repo);
            if (thumb != null && Badge.IsMatch(thumb)) return null;
            if (url == null) return null;
            var yt = YouTube.Match(url);
            if (yt.Success) return new ModMedia { Video = "https://www.youtube.com/watch?v=" + yt.Groups[1].Value, Picture = "https://img.youtube.com/vi/" + yt.Groups[1].Value + "/maxresdefault.jpg" }; // the full-size thumbnail (the page falls back to the small one)
            if (VideoFile.IsMatch(url) || (!picture && Attachment.IsMatch(url))) return new ModMedia { Video = url, Picture = thumb };
            if (thumb != null) return new ModMedia { Picture = thumb }; // a picture linking elsewhere: the picture
            if (!picture || Badge.IsMatch(url)) return null;
            return new ModMedia { Picture = url };
        }

        /// <summary>A README's link made whole: a path in the repository becomes its raw file; a GitHub page of a file
        /// becomes the file. Only https links are kept.</summary>
        static string Resolve(string url, string repo)
        {
            url = System.Net.WebUtility.HtmlDecode(url.Trim());
            if (url.StartsWith("//")) url = "https:" + url;
            if (!Regex.IsMatch(url, "^[a-z]+:", RegexOptions.IgnoreCase))
            {
                if (repo == null || url.StartsWith("#")) return null;
                url = "https://raw.githubusercontent.com/" + repo + "/HEAD/" + Regex.Replace(url, @"^(\./|/)+", "");
            }
            var blob = Regex.Match(url, @"^https://github\.com/([^/]+/[^/]+)/(?:blob|raw)/(.+?)(\?raw=true)?$", RegexOptions.IgnoreCase);
            if (blob.Success) url = "https://raw.githubusercontent.com/" + blob.Groups[1].Value + "/" + blob.Groups[2].Value;
            return url.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ? url : null;
        }
    }

    /// <summary>Installs and uninstalls catalog mods, and remembers what each one changed.</summary>
    sealed class ModInstaller
    {
        readonly Package pkg;
        readonly Func<string> gameDir;

        public ModInstaller(Package pkg, Func<string> gameDir) { this.pkg = pkg; this.gameDir = gameDir; }

        /// <summary>The DLLs that mods which are on put straight beside the layer's exe (a winmm.dll proxy): the game loads
        /// them itself, so "Start the game without any mods" holds them back too.</summary>
        public IEnumerable<string> BinDlls()
        {
            string bin = Path.GetFullPath(pkg.ModBin).TrimEnd('\\');
            return ReadRecords().Values.Where(r => !r.Off).SelectMany(r => r.Files).Select(f => f[0])
                .Where(f => f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)
                            && string.Equals(Path.GetDirectoryName(Path.GetFullPath(f)).TrimEnd('\\'), bin, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }

        string RecordFile => Path.Combine(pkg.Root, pkg.IsDarner ? "installed-mods-darner.json" : "installed-mods.json"); // each layer has its own mods
        string BackupRoot => Path.Combine(pkg.Root, "backups", pkg.IsDarner ? "mods-darner" : "mods");

        sealed class Record
        {
            public string Version, Name;
            public bool Off;   // turned off: its files wait in its backup folder, what they replaced is back
            public bool Paused; // off because VISE was turned off: back on when VISE is
            public int Order;  // its place in the load order, from 1
            public bool Save;  // a save pack ("save" step): in the saves, not loaded by VISE, so never paused with it
            // [the file written, the copy of the file it replaced or null, where it waits while the mod is off or null,
            //  its own name when it is a plugin that takes its place in the load order (bin\plugins\NNN-<name>) or null]
            public List<string[]> Files = new List<string[]>();
            public List<string[]> Ini = new List<string[]>();     // [ini file, section, key, the old value or null when it had none, the mod's value]
        }

        static string[] Wide(string[] a, int n) => a.Length >= n ? a : a.Concat(new string[n - a.Length]).ToArray();

        /// <summary>An installed mod, as the load order lists it.</summary>
        public sealed class Entry { public string Id, Name, Version; public bool Off, Save; public int Order; }

        /// <summary>The installed mods in load order (first loaded first).</summary>
        public List<Entry> List() => ReadRecords().Select(kv => new Entry { Id = kv.Key, Name = kv.Value.Name ?? kv.Key, Version = kv.Value.Version, Off = kv.Value.Off, Save = kv.Value.Save, Order = kv.Value.Order })
                                                  .OrderBy(e => e.Order).ThenBy(e => e.Id, StringComparer.OrdinalIgnoreCase).ToList();

        /// <summary>Every file the installed mods wrote (where it is when the mod is on).</summary>
        public HashSet<string> Files() => new HashSet<string>(ReadRecords().Values.SelectMany(r => r.Files).Select(f => Path.GetFullPath(f[0])), StringComparer.OrdinalIgnoreCase);

        public bool IsOff(string id) => ReadRecords().TryGetValue(id, out var r) && r.Off;

        /// <summary>A file that comes with Ignition (bridge\vicehook-bridge.asi), or null. The build gzips them: plain DLLs
        /// inside the exe made an antivirus model take Ignition for a dropper (Launcher.csproj).</summary>
        static byte[] Bundled(string name)
        {
            using (var s = typeof(ModInstaller).Assembly.GetManifestResourceStream("mods/" + name + ".gz"))
            {
                if (s == null) return null;
                using (var z = new GZipStream(s, CompressionMode.Decompress))
                using (var m = new MemoryStream()) { z.CopyTo(m); return m.ToArray(); }
            }
        }

        /// <summary>A bridge this Ignition doesn't have yet (a mod added to the list after it came out), from the bridge
        /// folder of Ignition's repository, where the mod list comes from too.</summary>
        static byte[] FromRepo(string name)
        {
            try { return ModCatalog.GetBytes("https://raw.githubusercontent.com/" + GitHub.IgnitionRepo + "/main/bridge/" + Uri.EscapeDataString(name)); }
            catch (Exception ex) { throw new InvalidOperationException(L.F("Ignition couldn't download {0}. {1}", name, ex.Message)); }
        }

        /// <summary>Brings the files that come with Ignition (the ViceHook bridge), which installed mods were given a copy
        /// of, up to this Ignition's: a fixed one reaches mods installed by an older Ignition. Wherever the copy is,
        /// in place or waiting while its mod is off.</summary>
        public void RefreshBundled()
        {
            var asm = typeof(ModInstaller).Assembly;
            foreach (string res in asm.GetManifestResourceNames().Where(n => n.StartsWith("mods/", StringComparison.Ordinal) && n.EndsWith(".gz", StringComparison.Ordinal)))
            {
                string bn = res.Substring("mods/".Length, res.Length - "mods/".Length - ".gz".Length);
                byte[] ours = Bundled(bn);
                foreach (var f in ReadRecords().Values.SelectMany(r => r.Files))
                {
                    string name = Path.GetFileName(f[0]);
                    // in the load order a plugin is named NNN-<name>
                    if (!name.Equals(bn, StringComparison.OrdinalIgnoreCase) && !Regex.IsMatch(name, @"^\d+-" + Regex.Escape(bn) + "$", RegexOptions.IgnoreCase)) continue;
                    foreach (string at in new[] { f[0], f.Length > 2 ? f[2] : null })
                        if (at != null && File.Exists(at) && !File.ReadAllBytes(at).SequenceEqual(ours))
                            File.WriteAllBytes(at, ours);
                }
            }
        }

        Dictionary<string, Record> ReadRecords()
        {
            try
            {
                if (File.Exists(RecordFile))
                    return new JavaScriptSerializer().Deserialize<Dictionary<string, Record>>(File.ReadAllText(RecordFile)) ?? new Dictionary<string, Record>();
            }
            catch { }
            return new Dictionary<string, Record>();
        }

        void WriteRecords(Dictionary<string, Record> r) => File.WriteAllText(RecordFile, new JavaScriptSerializer().Serialize(r), new UTF8Encoding(false));

        /// <summary>The installed version of a mod ("" when the catalog gave none), or null when it isn't installed.</summary>
        public string Installed(string id) => ReadRecords().TryGetValue(id, out var r) ? r.Version ?? "" : null;

        /// <summary>A step's folder: "mods", "bin", "root" (the package folder), "saves" (the game's saves) or "game" (the game folder), then a path
        /// under it ("mods/textures"). Never a path that leaves it.</summary>
        bool savesBackedUp; // once per install

        string Target(string to)
        {
            to = (to ?? "mods").Replace('\\', '/').Trim('/');
            string head = to.Split('/')[0].ToLowerInvariant(), rest = to.Length > head.Length ? to.Substring(head.Length + 1) : "";
            string baseDir;
            switch (head)
            {
                case "plugins": baseDir = Path.Combine(pkg.ModBin, "plugins"); break;   // VISE's .asi mods
                case "scripts": baseDir = Path.Combine(pkg.ModBin, "scripts"); break;   // VISE's .luau scripts
                case "vfs": baseDir = Path.Combine(pkg.ModBin, "mods"); break;          // VISE's loose file overrides (mods/<mount>/..., mods/stream/)
                case "mods": baseDir = pkg.ModsFolder; break;                        // the layer's own mods folder (larp's mods\, Darner's %LOCALAPPDATA%\darner\mods)
                case "bin": baseDir = pkg.ModBin; break;
                case "root": baseDir = pkg.Root; break;
                case "saves":                                                         // the game's saves (a save mod); every save is backed up first
                    baseDir = Saves.Home(pkg);
                    if (baseDir == null) throw new InvalidOperationException(L.T("Start the game and save once first, because this mod goes next to your saves."));
                    if (!savesBackedUp) { Tools.BackupSaves(pkg); savesBackedUp = true; }
                    break;
                case "game":
                    baseDir = gameDir();
                    if (string.IsNullOrEmpty(baseDir) || !Directory.Exists(baseDir)) throw new InvalidOperationException(L.T("Choose the game folder first, because this mod installs into it."));
                    break;
                default: throw new InvalidOperationException("Unknown place in the mod's steps: " + to);
            }
            return Inside(baseDir, rest);
        }

        /// <summary>Where a save of a pack goes when the game hasn't saved here yet: the same place under data\ as in
        /// the zip (from the title's folder on: &lt;title&gt;\saves\&lt;user&gt;\&lt;configuration&gt;), or null.</summary>
        string SaveHomeOf(string zipPath)
        {
            var parts = zipPath.Split('/');
            int at = Array.FindLastIndex(parts, x => x.Equals("saves", StringComparison.OrdinalIgnoreCase));
            if (at < 1 || parts.Length - at < 4) return null; // <title>/saves/<user>/<configuration>/<save>
            return Inside(pkg.DataDir, string.Join("/", parts.Skip(at - 1).Take(parts.Length - at)));
        }

        /// <summary>Whether the installed mod <paramref name="id"/> is a save pack.</summary>
        public bool IsSavePack(string id) => ReadRecords().TryGetValue(id, out var r) && r.Save;

        Dictionary<string, byte[]> keptNow; // during an install: the files of "keep" steps as they were before it

        /// <summary>Where a mod's "keep" steps put their file (a copy of one file, not a pattern).</summary>
        IEnumerable<string> KeptFiles(ModInfo mod)
        {
            foreach (var step in mod.Steps)
            {
                if (!(step.TryGetValue("keep", out object kp) && kp is bool kb && kb) || !step.TryGetValue("copy", out object c)) continue;
                string copy = Convert.ToString(c);
                if (copy.IndexOf('*') >= 0) continue;
                string at;
                try { at = Inside(Target(step.TryGetValue("to", out object to) ? Convert.ToString(to) : "mods"), Path.GetFileName(copy)); }
                catch { continue; }
                yield return at;
            }
        }

        /// <summary>Whether a mod's steps put a file named <paramref name="name"/> into bin\ itself.</summary>
        public static bool PutsInBin(ModInfo mod, string name) => mod.Steps.Any(st =>
            st.TryGetValue("copy", out object c) && Path.GetFileName(Convert.ToString(c)).Equals(name, StringComparison.OrdinalIgnoreCase)
            && st.TryGetValue("to", out object t) && Convert.ToString(t) is string to && to.Replace('\\', '/').Trim('/').Equals("bin", StringComparison.OrdinalIgnoreCase));

        /// <summary>The name of the installed mod (on or off) that has bin\<paramref name="name"/>, or null.</summary>
        public string OwnerOf(string name)
        {
            string at = Path.GetFullPath(Path.Combine(pkg.ModBin, name));
            foreach (var r in ReadRecords())
                if (r.Value.Files.Any(f => string.Equals(Path.GetFullPath(f[0]), at, StringComparison.OrdinalIgnoreCase))) return r.Value.Name ?? r.Key;
            return null;
        }

        /// <summary>Why a mod with bin\dxgi.dll can't go in beside ReShade.</summary>
        public static string DxgiClash(string mod) =>
            L.F("{0} and ReShade both need bin\\dxgi.dll, so only one of them can be installed. Uninstall ReShade on the ReShade page first.", mod);

        static string Inside(string baseDir, string rel)
        {
            string full = Path.GetFullPath(Path.Combine(baseDir, rel.Replace('/', Path.DirectorySeparatorChar)));
            string b = Path.GetFullPath(baseDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
            if (!(full + Path.DirectorySeparatorChar).StartsWith(b, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("A mod step points outside its folder: " + rel);
            return full;
        }

        /// <summary>A pattern of the copy step ("Mod/plugins/**", "Mod/*.asi", "Mod/x.dll") as a regex, and the folder in
        /// front of its first wildcard (taken off the paths it matches).</summary>
        static (Regex Match, string Base) Pattern(string glob)
        {
            glob = glob.Replace('\\', '/').TrimStart('/');
            var parts = glob.Split('/');
            int wild = Array.FindIndex(parts, p => p.IndexOfAny(new[] { '*', '?' }) >= 0);
            string baseDir = wild < 0 ? string.Join("/", parts.Take(parts.Length - 1)) : string.Join("/", parts.Take(wild));
            string rx = "^" + Regex.Escape(glob).Replace(@"\*\*/", "(?:.*/)?").Replace(@"\*\*", ".*").Replace(@"\*", "[^/]*").Replace(@"\?", "[^/]") + "$";
            return (new Regex(rx, RegexOptions.IgnoreCase), baseDir.Length == 0 ? "" : baseDir + "/");
        }

        /// <summary>Downloads the mod and follows its steps. A mod already installed is taken out first, and comes back as
        /// it was when the new one can't be installed.</summary>
        public void Install(ModInfo mod, Action<string> status, CancellationToken cancel)
        {
            if (string.IsNullOrWhiteSpace(mod.Download)) throw new InvalidOperationException(L.T("This mod has no download right now. Try again later."));
            if (PutsInBin(mod, "dxgi.dll") && ReShade.Installed(pkg)) throw new InvalidOperationException(DxgiClash(mod.Name));
            // the download comes first: when it fails or is cancelled, nothing has changed
            status(L.T("Downloading…"));
            string url = mod.Download;
            string name = Path.GetFileName(new Uri(url).AbsolutePath);
            if (string.IsNullOrEmpty(name)) name = "download";
            string file = GitHub.Download(new GitHub.Asset { Name = mod.Id + "-" + name, Url = url }, p => status(L.F("Downloading… {0}%", (int)(p * 100))), cancel);
            status(L.T("Installing…"));
            // an update keeps the mod's place in the load order, and stays off when it was off
            var before = ReadRecords();
            bool wasOff = before.TryGetValue(mod.Id, out var old) && old.Off, wasPaused = old != null && old.Paused;
            int order = old != null ? old.Order : before.Values.Select(r => r.Order).DefaultIfEmpty(0).Max() + 1;
            Aside aside = null;
            try
            {
                if (wasOff) { SetEnabled(mod.Id, true); old = ReadRecords()[mod.Id]; } // its files back in place, to be read below
                // what the player set in a file the mod keeps (its settings.ini) goes into the new copy
                keptNow = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase);
                foreach (string k in KeptFiles(mod)) try { if (File.Exists(k)) keptNow[k] = File.ReadAllBytes(k); } catch { }
                if (old != null)
                {
                    aside = SetAside(mod.Id, old);
                    Uninstall(mod.Id, false);
                }
                InstallFrom(mod, file, name, order, cancel);
            }
            catch
            {
                if (aside != null) PutBack(mod.Id, old, aside);
                throw;
            }
            finally
            {
                keptNow = null;
                try { File.Delete(file); } catch { }
                try { if (Directory.Exists(AsideFolder(mod.Id))) Directory.Delete(AsideFolder(mod.Id), true); } catch { }
                ApplyOrder();
                if (wasOff)
                {
                    SetEnabled(mod.Id, false);
                    if (wasPaused) { var after = ReadRecords(); after[mod.Id].Paused = true; WriteRecords(after); }
                }
            }
        }

        /// <summary>An installed mod during its update: copies of its files and of the files it replaced (by their place in
        /// its record, null when there is none), and the ini values it changed as they are now.</summary>
        class Aside { public string[] Files, Backups, Ini; }

        string AsideFolder(string id) => Path.Combine(BackupRoot, id + ".old");

        Aside SetAside(string id, Record rec)
        {
            string folder = AsideFolder(id);
            if (Directory.Exists(folder)) Directory.Delete(folder, true); // left by an update that was cut off
            Directory.CreateDirectory(folder);
            string Copy(string from, string to)
            {
                if (from == null || !File.Exists(from)) return null;
                File.Copy(from, to);
                return to;
            }
            return new Aside
            {
                Files = rec.Files.Select((f, i) => Copy(f[0], Path.Combine(folder, i + ".file"))).ToArray(),
                Backups = rec.Files.Select((f, i) => Copy(f.Length > 1 ? f[1] : null, Path.Combine(folder, i + ".backup"))).ToArray(),
                Ini = rec.Ini.Select(x => IniGet(x[0], x[1], x[2])).ToArray(),
            };
        }

        void PutBack(string id, Record rec, Aside aside)
        {
            void Copy(string from, string to)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(from, to, true);
            }
            for (int i = 0; i < rec.Files.Count; i++)
            {
                string at = rec.Files[i][0];
                try { if (aside.Backups[i] != null) Copy(aside.Backups[i], rec.Files[i][1]); } catch { }
                try { if (aside.Files[i] != null) Copy(aside.Files[i], at); else if (File.Exists(at)) File.Delete(at); } catch { } // in use: it never left
            }
            for (int i = 0; i < rec.Ini.Count; i++)
            {
                var x = rec.Ini[i];
                try { if (aside.Ini[i] == null) IniRemove(x[0], x[1], x[2]); else IniSet(x[0], x[1], x[2], aside.Ini[i]); } catch { }
            }
            var records = ReadRecords();
            records[id] = rec;
            WriteRecords(records);
        }

        /// <summary>Follows the mod's steps with its downloaded file (a zip, or the one file named <paramref name="name"/>).</summary>
        void InstallFrom(ModInfo mod, string file, string name, int order, CancellationToken cancel)
        {
            savesBackedUp = false;
            var rec = new Record { Version = mod.Version, Name = mod.Name, Order = order };
            string plugins = Path.GetFullPath(Path.Combine(pkg.ModBin, "plugins")).TrimEnd('\\');
            // a step with "name": "own" keeps its plugins' own names: a plugin that finds its other files by its
            // own name (Modmee's modmee.asi loads modmee_core\modmee_core.dll) breaks as NNN-modmee.asi
            bool ownName = false;
            // writes one file of the mod, keeping a copy of the file it replaces
            void Put(string target, Action<string> write)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                string backup = null;
                bool again = rec.Files.Any(x => x[0].Equals(target, StringComparison.OrdinalIgnoreCase));
                if (File.Exists(target) && !again)
                {
                    backup = Path.Combine(BackupRoot, mod.Id, Guid.NewGuid().ToString("N") + "-" + Path.GetFileName(target));
                    Directory.CreateDirectory(Path.GetDirectoryName(backup));
                    File.Copy(target, backup, true);
                }
                write(target);
                if (again) return;
                // a plugin of its own (not one replacing a file) takes its place in the load order
                bool ordered = backup == null && !ownName && target.EndsWith(".asi", StringComparison.OrdinalIgnoreCase)
                               && string.Equals(Path.GetDirectoryName(target).TrimEnd('\\'), plugins, StringComparison.OrdinalIgnoreCase);
                rec.Files.Add(new[] { target, backup, null, ordered ? Path.GetFileName(target) : null });
            }
            var records = ReadRecords();
            try
            {
                bool zip;
                using (var f = File.OpenRead(file)) zip = f.ReadByte() == 'P' && f.ReadByte() == 'K';
                using (var archive = zip ? ZipFile.OpenRead(file) : null)
                {
                    // the files of the download: a zip's entries, or the one file
                    // GitHub's zip of a branch has it all in one folder (repo-commit/): the steps start inside it
                    var entries = zip ? archive.Entries.Where(e => e.Name.Length > 0).Select(e => (Path: e.FullName.Replace('\\', '/'), Entry: e))
                                               .Select(e => mod.RepoZip && e.Path.IndexOf('/') > 0 ? (Path: e.Path.Substring(e.Path.IndexOf('/') + 1), e.Entry) : e).ToList()
                                      : new List<(string Path, ZipArchiveEntry Entry)> { (name, null) };
                    // with no steps: VISE's folders by kind, .luau scripts into scripts\, everything else into plugins\
                    var steps =mod.Steps.Count > 0 ? mod.Steps : new List<Dictionary<string, object>>
                    {
                        new Dictionary<string, object> { ["copy"] = "**", ["to"] = "plugins", ["skip"] = ".luau" },
                        new Dictionary<string, object> { ["copy"] = "**", ["to"] = "scripts", ["only"] = ".luau" },
                    };
                    foreach (var step in steps)
                    {
                        cancel.ThrowIfCancellationRequested();
                        ownName = step.TryGetValue("name", out object nm) && string.Equals(Convert.ToString(nm), "own", StringComparison.OrdinalIgnoreCase);
                        if (step.TryGetValue("copy", out object copy))
                        {
                            var (rx, baseDir) = Pattern(Convert.ToString(copy));
                            string dest = Target(step.TryGetValue("to", out object to) ? Convert.ToString(to) : "mods");
                            int n = 0;
                            string only = step.TryGetValue("only", out object on) ? Convert.ToString(on) : null, skip = step.TryGetValue("skip", out object sk) ? Convert.ToString(sk) : null;
                            bool keep = step.TryGetValue("keep", out object kp) && kp is bool kb && kb; // the player's copy stays
                            bool optional = only != null || skip != null; // the kind-by-kind default: a kind may be missing
                            // "strip": the zip's top folders left out (a release zip with its version in its folder's name)
                            int strip = step.TryGetValue("strip", out object st) ? Convert.ToInt32(st) : 0;
                            string Stripped(string path)
                            {
                                for (int i = 0; i < strip; i++) { int at = path.IndexOf('/'); if (at < 0) return null; path = path.Substring(at + 1); }
                                return path;
                            }
                            // "as": the file's name where it goes (Menyoo's dxgi.dll as mods\MenyooDX12.dll)
                            string asName = step.TryGetValue("as", out object an) ? Path.GetFileName(Convert.ToString(an)) : null;
                            foreach (var e in entries.Select(x => (Path: Stripped(x.Path), x.Entry)).Where(x => x.Path != null && rx.IsMatch(x.Path)
                                && (only == null || x.Path.EndsWith(only, StringComparison.OrdinalIgnoreCase))
                                && (skip == null || !x.Path.EndsWith(skip, StringComparison.OrdinalIgnoreCase))))
                            {
                                string rel = e.Path.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase) ? e.Path.Substring(baseDir.Length) : Path.GetFileName(e.Path);
                                if (asName != null) rel = Path.Combine(Path.GetDirectoryName(rel.Replace('/', '\\')) ?? "", asName);
                                string target = Inside(dest, rel);
                                if (keep && keptNow != null && keptNow.TryGetValue(target, out byte[] mine)) Put(target, t => File.WriteAllBytes(t, mine));
                                else Put(target, t => { if (e.Entry != null) e.Entry.ExtractToFile(t, true); else File.Copy(file, t, true); });
                                n++;
                            }
                            if (n == 0 && !optional) throw new InvalidOperationException(L.F("The download has nothing that matches {0}.", Convert.ToString(copy)));
                        }
                        else if (step.TryGetValue("bundled", out object bundled))
                        {
                            // a file that comes with Ignition (bridge\: the ViceHook bridge)
                            string bn = Path.GetFileName(Convert.ToString(bundled));
                            byte[] data = Bundled(bn) ?? FromRepo(bn);
                            Put(Inside(Target(step.TryGetValue("to", out object bto) ? Convert.ToString(bto) : "plugins"), bn),
                                t => File.WriteAllBytes(t, data));
                        }
                        else if (step.TryGetValue("local", out object local))
                        {
                            // a file the package has already (larp's bin\dlss\nvngx_dlss.dll), copied to another place
                            string src = Target(Convert.ToString(local));
                            if (!File.Exists(src)) throw new InvalidOperationException(L.F("This mod needs {0}, and it isn't there.", Convert.ToString(local)));
                            Put(Inside(Target(step.TryGetValue("to", out object lto) ? Convert.ToString(lto) : "bin"), Path.GetFileName(src)),
                                t => File.Copy(src, t, true));
                        }
                        else if (step.TryGetValue("save", out object _))
                        {
                            // a save pack: each save in the zip takes the place of the save of the same name (larp reads a
                            // save's highest version, so the one there now goes aside whole and comes back on uninstall)
                            if (archive == null) throw new InvalidOperationException(L.T("That zip holds no save."));
                            var packed = Saves.SavesIn(archive).Where(x => !x.FolderName.StartsWith("SettingsProfile", StringComparison.OrdinalIgnoreCase)).ToList();
                            if (packed.Count == 0) throw new InvalidOperationException(L.T("That zip holds no save."));
                            rec.Save = true;
                            if (!savesBackedUp) { Tools.BackupSaves(pkg); savesBackedUp = true; }
                            foreach (var p in packed)
                            {
                                string home = Saves.Home(pkg) ?? SaveHomeOf(p.Path)
                                              ?? throw new InvalidOperationException(L.T("Start the game and save once first, because this mod goes next to your saves."));
                                string folder = Inside(home, p.FolderName);
                                if (Directory.Exists(folder))
                                {
                                    foreach (string old in Directory.GetFiles(folder, "*", SearchOption.AllDirectories))
                                    {
                                        string bak = Path.Combine(BackupRoot, mod.Id, Guid.NewGuid().ToString("N") + "-" + Path.GetFileName(old));
                                        Directory.CreateDirectory(Path.GetDirectoryName(bak));
                                        File.Copy(old, bak, true);
                                        rec.Files.Add(new[] { old, bak, null, null });
                                        File.Delete(old);
                                    }
                                    foreach (string d in Directory.GetDirectories(folder)) try { Directory.Delete(d, true); } catch { }
                                }
                                foreach (var e in p.Entries.Where(x => x.Name.IndexOfAny(new[] { '/', '\\' }) < 0 && !x.Name.Contains("..")))
                                {
                                    var entry = e;
                                    Put(Path.Combine(folder, "v1", entry.Name), t => entry.ExtractToFile(t, true));
                                }
                            }
                        }
                        else if (step.TryGetValue("ini", out object ini))
                        {
                            string path = Target(Convert.ToString(ini));
                            string section = step.TryGetValue("section", out object sec) ? Convert.ToString(sec) : null;
                            string key = Convert.ToString(step["key"]), value = step.TryGetValue("value", out object v) ? Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture) : "";
                            string old = IniGet(path, section, key);
                            var had = rec.Ini.FirstOrDefault(x => x[0] == path && x[1] == section && x[2] == key);
                            if (had == null) rec.Ini.Add(new[] { path, section, key, old, value });
                            else had[4] = value;
                            IniSet(path, section, key, value);
                        }
                    }
                }
            }
            catch
            {
                // put back what was done so far
                records[mod.Id] = rec;
                WriteRecords(records);
                try { Uninstall(mod.Id, false); } catch { }
                throw;
            }
            records[mod.Id] = rec;
            WriteRecords(records);
        }

        /// <summary>Takes out what the mod's install wrote and puts back what it replaced.</summary>
        public void Uninstall(string id) => Uninstall(id, true);

        bool InBin(string path) => Path.GetFullPath(path).StartsWith(Path.GetFullPath(pkg.ModBin).TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase);

        /// <summary>A full larp update keeping the mods: the files the mods that are on put in bin\ go into the new bin        /// (<paramref name="newBin"/>), over the new build's own where a mod replaced one, as it did in the old.</summary>
        public void CarryOver(string newBin)
        {
            string oldBin = Path.GetFullPath(pkg.ModBin).TrimEnd('\\');
            foreach (var f in ReadRecords().Values.Where(r => !r.Off).SelectMany(r => r.Files))
            {
                string at = Path.GetFullPath(f[0]);
                if (!InBin(at) || !File.Exists(at)) continue;
                string to = Path.Combine(newBin, at.Substring(oldBin.Length + 1));
                Directory.CreateDirectory(Path.GetDirectoryName(to));
                File.Copy(at, to, true);
            }
        }

        /// <summary>A full larp update without the mods: bin\ was replaced, and what the mods had there went with the old
        /// one (the new build's files stay as they came). Everything else they wrote is taken out and what it replaced
        /// is put back, as an uninstall does; then no mod is installed.</summary>
        public void DropAll()
        {
            var records = ReadRecords();
            foreach (var kv in records)
            {
                var rec = kv.Value;
                foreach (var raw in Enumerable.Reverse(rec.Files))
                {
                    var f = Wide(raw, 4);
                    try { if (f[2] != null && File.Exists(f[2])) File.Delete(f[2]); } catch { } // waiting while the mod was off
                    if (InBin(f[0]) || rec.Off)
                    {
                        // in bin\: gone with the old one; off: what it replaced is in place already
                        try { if (f[1] != null && File.Exists(f[1])) File.Delete(f[1]); } catch { }
                        continue;
                    }
                    try { if (File.Exists(f[0])) File.Delete(f[0]); } catch { }
                    if (f[1] != null && File.Exists(f[1])) { File.Copy(f[1], f[0], true); try { File.Delete(f[1]); } catch { } }
                    DropEmptyFolders(f[0]);
                }
                if (!rec.Off)
                    foreach (var i in Enumerable.Reverse(rec.Ini))
                        if (!InBin(i[0])) try { if (i[3] == null) IniRemove(i[0], i[1], i[2]); else IniSet(i[0], i[1], i[2], i[3]); } catch { }
                try { string b = Path.Combine(BackupRoot, kv.Key); if (Directory.Exists(b)) Directory.Delete(b, true); } catch { }
            }
            records.Clear();
            WriteRecords(records);
        }

        void Uninstall(string id, bool reorder)
        {
            if (IsOff(id)) SetEnabled(id, true); // its files back in place first, so they are taken out like any other
            var records = ReadRecords();
            if (!records.TryGetValue(id, out var rec)) return;
            foreach (var f in Enumerable.Reverse(rec.Files))
            {
                try { if (File.Exists(f[0])) File.Delete(f[0]); } catch { }
                if (f.Length > 1 && f[1] != null && File.Exists(f[1]))
                {
                    try { Directory.CreateDirectory(Path.GetDirectoryName(f[0])); } catch { } // a save pack's slot folder may be gone
                    File.Copy(f[1], f[0], true); try { File.Delete(f[1]); } catch { }
                }
                DropEmptyFolders(f[0]);
            }
            foreach (var i in Enumerable.Reverse(rec.Ini))
                try { if (i[3] == null) IniRemove(i[0], i[1], i[2]); else IniSet(i[0], i[1], i[2], i[3]); } catch { }
            try { string b = Path.Combine(BackupRoot, id); if (Directory.Exists(b)) Directory.Delete(b, true); } catch { }
            records.Remove(id);
            WriteRecords(records);
            if (reorder) ApplyOrder();
        }

        /// <summary>The folders above a file the mod took out, when it left them empty.</summary>
        void DropEmptyFolders(string file)
        {
            // the places themselves stay, empty or not
            var keep = new HashSet<string>(new[] { pkg.Root, pkg.Bin, pkg.ModBin, Path.Combine(pkg.Root, "mods"), pkg.ModsFolder, Path.Combine(pkg.ModBin, "plugins"),
                                                   Path.Combine(pkg.ModBin, "scripts"), Path.Combine(pkg.ModBin, "mods"), gameDir() }
                                           .Where(x => !string.IsNullOrEmpty(x)).Select(x => Path.GetFullPath(x).TrimEnd('\\')), StringComparer.OrdinalIgnoreCase);
            try
            {
                for (var d = Path.GetDirectoryName(Path.GetFullPath(file)); d != null && !keep.Contains(d.TrimEnd('\\')) && Directory.Exists(d)
                     && !Directory.EnumerateFileSystemEntries(d).Any(); d = Path.GetDirectoryName(d))
                    Directory.Delete(d);
            }
            catch { }
        }

        /// <summary>Turns an installed mod off (its files go to its backup folder, the files they replaced and the ini
        /// values it changed come back) or on again.</summary>
        public void SetEnabled(string id, bool on)
        {
            var records = ReadRecords();
            if (!records.TryGetValue(id, out var rec) || rec.Off == !on) return;
            string dxgi = Path.GetFullPath(Path.Combine(pkg.ModBin, "dxgi.dll"));
            if (on && ReShade.Installed(pkg) && rec.Files.Any(f => string.Equals(Path.GetFullPath(f[0]), dxgi, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException(DxgiClash(rec.Name ?? id));
            if (!on)
            {
                for (int i = rec.Files.Count - 1; i >= 0; i--)
                {
                    var f = rec.Files[i] = Wide(rec.Files[i], 4);
                    if (File.Exists(f[0]))
                    {
                        string wait = Path.Combine(BackupRoot, id, "off", Guid.NewGuid().ToString("N") + "-" + Path.GetFileName(f[0]));
                        Directory.CreateDirectory(Path.GetDirectoryName(wait));
                        File.Move(f[0], wait);
                        f[2] = wait;
                    }
                    if (f[1] != null && File.Exists(f[1])) File.Copy(f[1], f[0], true);
                    else DropEmptyFolders(f[0]);
                }
                foreach (var x in Enumerable.Reverse(rec.Ini))
                    try { if (x[3] == null) IniRemove(x[0], x[1], x[2]); else IniSet(x[0], x[1], x[2], x[3]); } catch { }
            }
            else
            {
                foreach (var raw in rec.Files.ToList())
                {
                    int i = rec.Files.IndexOf(raw);
                    var f = rec.Files[i] = Wide(raw, 4);
                    if (f[2] == null || !File.Exists(f[2])) { f[2] = null; continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(f[0]));
                    if (File.Exists(f[0])) File.Delete(f[0]); // the file it replaced: its backup keeps it
                    File.Move(f[2], f[0]);
                    f[2] = null;
                }
                foreach (var x in rec.Ini.Select(x => Wide(x, 5)))
                    try { if (x[4] != null) IniSet(x[0], x[1], x[2], x[4]); } catch { }
            }
            rec.Off = !on;
            WriteRecords(records);
            if (on) ApplyOrder(); // the place it had may have moved while it was off
        }

        /// <summary>VISE turned off (<paramref name="pause"/>): every mod that is on goes off too, mods VISE doesn't load
        /// itself included (a ViceHook mod in larp's mods\ folder), and is remembered. VISE back on: those come back.</summary>
        public void PauseAll(bool pause)
        {
            foreach (var e in List().Where(x => !x.Save)) // a save pack isn't a mod VISE loads
            {
                if (pause && !e.Off)
                {
                    SetEnabled(e.Id, false);
                    var records = ReadRecords();
                    records[e.Id].Paused = true;
                    WriteRecords(records);
                }
                else if (!pause && e.Off && ReadRecords()[e.Id].Paused)
                {
                    var records = ReadRecords();
                    records[e.Id].Paused = false;
                    WriteRecords(records);
                    SetEnabled(e.Id, true);
                }
            }
        }

        /// <summary>Moves an installed mod up (-1) or down (+1) the load order.</summary>
        public void Move(string id, int by)
        {
            var records = ReadRecords();
            var order = records.OrderBy(kv => kv.Value.Order).ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).Select(kv => kv.Key).ToList();
            int at = order.IndexOf(id), to = at + by;
            if (at < 0 || to < 0 || to >= order.Count) return;
            order.RemoveAt(at);
            order.Insert(to, id);
            for (int i = 0; i < order.Count; i++) records[order[i]].Order = i + 1;
            WriteRecords(records);
            ApplyOrder();
        }

        /// <summary>Puts the load order into the plugins' names. VISE loads bin\plugins\*.asi by name, so each mod's
        /// own plugins are called NNN-&lt;name&gt; with NNN its place: 001- loads first (and before VISE's own vise-*.asi).</summary>
        public void ApplyOrder()
        {
            var records = ReadRecords();
            int n = 0;
            foreach (var kv in records.OrderBy(kv => kv.Value.Order).ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase).ToList())
            {
                var rec = kv.Value;
                rec.Order = ++n;
                for (int i = 0; i < rec.Files.Count; i++)
                {
                    var f = rec.Files[i] = Wide(rec.Files[i], 4);
                    if (f[3] == null) continue;
                    string want = Path.Combine(Path.GetDirectoryName(f[0]), n.ToString("000") + "-" + f[3]);
                    if (string.Equals(want, f[0], StringComparison.OrdinalIgnoreCase)) continue;
                    if (!rec.Off && File.Exists(f[0]))
                    {
                        if (File.Exists(want)) continue; // a file of that name that isn't the mod's: left alone
                        File.Move(f[0], want);
                    }
                    f[0] = want;
                }
            }
            WriteRecords(records);
        }

        // ---------------------------------------------------------------- ini files: "key = value" lines, [sections]

        static List<string> Lines(string path) => File.Exists(path) ? File.ReadAllLines(path).ToList() : new List<string>();

        /// <summary>Where the key's line is (-1 when it has none) and where its section ends.</summary>
        static (int Line, int SectionEnd) Find(List<string> lines, string section, string key)
        {
            bool inside = string.IsNullOrEmpty(section);
            int end = inside ? -1 : -2; // -2: the section isn't there
            for (int i = 0; i < lines.Count; i++)
            {
                string t = lines[i].Trim();
                if (t.StartsWith("[") && t.EndsWith("]"))
                {
                    if (inside && !string.IsNullOrEmpty(section)) return (-1, i);
                    if (string.IsNullOrEmpty(section)) return (-1, i); // keys without a section come before the first one
                    inside = t.Substring(1, t.Length - 2).Trim().Equals(section, StringComparison.OrdinalIgnoreCase);
                    if (inside) end = i + 1;
                    continue;
                }
                if (!inside) continue;
                end = i + 1;
                int eq = t.IndexOf('=');
                if (eq > 0 && !t.StartsWith(";") && !t.StartsWith("#") && t.Substring(0, eq).Trim().Equals(key, StringComparison.OrdinalIgnoreCase)) return (i, end);
            }
            return (-1, inside ? (end < 0 ? lines.Count : end) : end);
        }

        static string IniGet(string path, string section, string key)
        {
            var lines = Lines(path);
            int at = Find(lines, section, key).Line;
            return at < 0 ? null : lines[at].Substring(lines[at].IndexOf('=') + 1).Trim();
        }

        static void IniSet(string path, string section, string key, string value)
        {
            var lines = Lines(path);
            var (at, end) = Find(lines, section, key);
            string line = key + " = " + value;
            if (at >= 0) lines[at] = line;
            else if (end == -2) { if (lines.Count > 0 && lines[lines.Count - 1].Trim().Length > 0) lines.Add(""); lines.Add("[" + section + "]"); lines.Add(line); }
            else lines.Insert(Math.Max(0, end), line);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllLines(path, lines, new UTF8Encoding(false));
        }

        static void IniRemove(string path, string section, string key)
        {
            var lines = Lines(path);
            int at = Find(lines, section, key).Line;
            if (at < 0) return;
            lines.RemoveAt(at);
            // a section the mod added and that is now empty goes too (with the blank line before it)
            if (!string.IsNullOrEmpty(section))
            {
                int head = lines.FindIndex(l => l.Trim().Equals("[" + section + "]", StringComparison.OrdinalIgnoreCase));
                if (head >= 0 && lines.Skip(head + 1).TakeWhile(l => !l.Trim().StartsWith("[")).All(l => l.Trim().Length == 0))
                {
                    int next = lines.FindIndex(head + 1, l => l.Trim().StartsWith("["));
                    lines.RemoveRange(head, (next < 0 ? lines.Count : next) - head);
                    if (head > 0 && lines[head - 1].Trim().Length == 0) lines.RemoveAt(head - 1);
                }
            }
            File.WriteAllLines(path, lines, new UTF8Encoding(false));
        }
    }

    /// <summary>"Start the game without any mods": for that start VISE's xinput1_4.dll, ReShade's dxgi.dll and, with
    /// Darner, the DLLs in Darner's mods folder get ".nomods" after their name, so none of them loads (larp's own mods\
    /// folder is left to larp, told by LARP_NO_MODS). They get their names back when the game has ended, or when the
    /// launcher next opens if it was closed meanwhile.</summary>
    static class ModsHold
    {
        public const string Ext = ".nomods";

        static IEnumerable<string> Files(Package p)
        {
            if (Vise.Enabled(p)) yield return Path.Combine(p.ModBin, "xinput1_4.dll"); // never another tool's xinput1_4.dll
            if (ReShade.Enabled(p)) yield return Path.Combine(p.ModBin, "dxgi.dll"); // never another tool's dxgi.dll
            if (p.IsDarner && Directory.Exists(p.ModsFolder))
                foreach (string f in Directory.GetFiles(p.ModsFolder, "*.dll")) yield return f;
            List<string> bin;
            try { bin = new ModInstaller(p, () => null).BinDlls().ToList(); } catch { bin = new List<string>(); }
            foreach (string f in bin) yield return f;
        }

        /// <summary>Holds back what loads mods; returns the names held.</summary>
        public static List<string> Hold(Package p)
        {
            var held = new List<string>();
            foreach (string f in Files(p).ToList())
            {
                if (!f.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || !File.Exists(f) || File.Exists(f + Ext)) continue;
                File.Move(f, f + Ext);
                held.Add(Path.GetFileName(f));
            }
            return held;
        }

        /// <summary>Gives everything held back its name again (a newer copy put in meanwhile wins).</summary>
        public static int Release(Package p)
        {
            int n = 0;
            foreach (string dir in new[] { p.ModBin, p.IsDarner ? p.ModsFolder : null })
            {
                if (dir == null || !Directory.Exists(dir)) continue;
                foreach (string f in Directory.GetFiles(dir, "*.dll" + Ext))
                {
                    string to = f.Substring(0, f.Length - Ext.Length);
                    if (File.Exists(to) || File.Exists(to + ".off")) File.Delete(f);
                    else File.Move(f, to);
                    n++;
                }
            }
            return n;
        }
    }
}
