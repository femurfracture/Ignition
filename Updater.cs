// Updating from a package zip dropped into the package's folder (larp.zip as it is published: bin\, the .cmd
// files, options.ini, README.txt, BUILD.txt at its top, or all of that inside one folder), or from a zip or folder
// chosen in Settings or at the first start. Nothing about a particular build is known in advance: larp.exe is looked
// for wherever it is (in a bin\ folder at any depth, or at the top with its files around it, or under another name,
// found by what it holds), and the build is named from its BUILD.txt, or else, for a fork that has none, from the
// zip's or folder's name and its notes (CHANGES, README, VERSION).
//
// Each file of the zip is put where this tidied folder keeps it: bin\ as it is (anything in bin\ the new build
// no longer has is removed, so no stale DLL or shader replacement is left behind), the .cmd files into scripts\
// (pointed at ..\bin\), pictures and fonts into assets\. options.ini comes new, with your values put back in;
// data\, cache\, logs\, game-dir.txt and launcher.ini are yours and never touched.
//
// It is done in three steps, so a failure leaves the folder as it was: everything is unpacked into .update\
// first; then each file it replaces is moved aside into .update-old\ and the new one moved in (a move on the
// same drive is instant); if a move fails, the old files are moved back. The zip goes to the Recycle Bin.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Ignition
{
    sealed class PackageUpdate
    {
        /// <summary>The zip, or the folder (<see cref="IsFolder"/>), the package comes from.</summary>
        public string ZipPath { get; private set; }
        /// <summary>A folder rather than a zip: it is copied from and always left as it is.</summary>
        public bool IsFolder { get; private set; }
        /// <summary>larp.exe's place in the zip or folder, as found ("GimzzyLarpV4\bin\larp.exe").</summary>
        public string ExeFound { get; private set; }
        /// <summary>larp.exe sits at the package's top (no bin\ folder): the files around it go into bin\.</summary>
        public bool Flat { get; private set; }
        /// <summary>What named a fork's build: the zip's or folder's name, or a notes file's first line.</summary>
        public string NamedFrom { get; private set; }
        /// <summary>The package's bin\launch.ps1, "" when it has none; and whether it has bin\extra-env.txt.</summary>
        public string LaunchScript { get; private set; } = "";
        public bool HasExtraEnv { get; private set; }
        /// <summary>Leave the zip where it is afterwards (one chosen from elsewhere), instead of the Recycle Bin.</summary>
        public bool KeepZip { get; set; }
        /// <summary>Keep the running launcher even if the zip brings its own launcher exe (a first install).</summary>
        public bool KeepLauncher { get; set; }
        /// <summary>A full update replaces bin\ as a whole: with this set (as it is unless the player says otherwise),
        /// VISE, mod files, ReShade and optional NVIDIA runtimes missing from the new build come along.</summary>
        public bool KeepMods { get; set; } = true;
        /// <summary>A switch to another build: the repository and release tag of the larp it replaces, whose bin\ then goes
        /// onto the shelf (<see cref="Shelf"/>) for a quick switch back. Null for an update of the same build.</summary>
        public string ShelveAs { get; set; }
        public string ShelveTag { get; set; }
        /// <summary>The first line of the zip's BUILD.txt ("larp.exe built 2026-12-05 05:57:42; ...").</summary>
        public string BuildLine { get; private set; } = "";
        /// <summary>An update-only zip (larp's -UPDATE release, with INSTALL-UPDATE.txt): it brings larp.exe, its scripts
        /// and shader replacements but not the DLLs, DLSS, FSR or D3D12 files, so it is merged into bin\ instead of
        /// replacing it. It can't install larp where there is none.</summary>
        public bool IsPatch { get; private set; }
        /// <summary>The folder inside the zip that holds bin\ ("" when bin\ is at its top); for a flat package, the folder
        /// larp.exe is in.</summary>
        string prefix;
        /// <summary>larp.exe's path under <see cref="prefix"/> ("bin/larp.exe", or "larp.exe" and other names).</summary>
        string exeRel = "bin/larp.exe";
        /// <summary>The program and its DLLs are in engine\, with only the launch scripts in bin\ (Aura from 1.1.0): engine\
        /// is put into bin\ with them.</summary>
        bool engine;

        /// <summary>One file of the package: its path in it (with /) and how to read it.</summary>
        sealed class Entry { public string Rel; public long Size; public Func<Stream> Open; }

        /// <summary>The package's files, from the zip (open while <paramref name="use"/> runs) or the folder.</summary>
        static T WithEntries<T>(string source, bool folder, Func<List<Entry>, T> use)
        {
            if (folder)
            {
                string top = Path.GetFullPath(source).TrimEnd('\\') + "\\";
                var list = new List<Entry>();
                foreach (string f in PackageFiles(top))
                {
                    string rel = f.Substring(top.Length).Replace('\\', '/');
                    string file = f;
                    long size = 0;
                    try { size = new FileInfo(f).Length; } catch { }
                    if (list.Count >= 200000) throw new InvalidDataException(L.T("That folder holds too many files to be a larp. Choose the folder the fork is in."));
                    list.Add(new Entry { Rel = rel, Size = size, Open = () => new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete) });
                }
                return use(list);
            }
            using (var a = ZipFile.OpenRead(source))
                return use(a.Entries.Where(e => !e.FullName.EndsWith("/") && !e.FullName.EndsWith("\\"))
                                    .Select(e => new Entry { Rel = Norm(e.FullName), Size = e.Length, Open = e.Open }).ToList());
        }

        /// <summary>The files of a larp folder, without the player's own folders (cache, data, logs, backups, .update)
        /// at its top or beside a bin folder further down. Ignition never copies those, and a warmed-up shader cache
        /// alone can hold hundreds of thousands of files, which hit the file limit before (issue #1).</summary>
        static IEnumerable<string> PackageFiles(string top)
        {
            var dirs = new Stack<string>();
            dirs.Push(top.TrimEnd('\\'));
            while (dirs.Count > 0)
            {
                string dir = dirs.Pop();
                bool root = dir.Length + 1 == top.Length;
                string[] subs;
                try { subs = Directory.GetDirectories(dir); } catch { subs = new string[0]; }
                // a package's top: the folder itself, or one that holds bin\ (a fork inside a folder of its own)
                bool packageTop = root || subs.Any(s => Path.GetFileName(s).Equals("bin", StringComparison.OrdinalIgnoreCase));
                foreach (string s in subs)
                {
                    string name = Path.GetFileName(s);
                    if (packageTop && (UserTop.Contains(name, StringComparer.OrdinalIgnoreCase) || name.StartsWith(".update", StringComparison.OrdinalIgnoreCase))) continue;
                    try { if ((File.GetAttributes(s) & FileAttributes.ReparsePoint) != 0) continue; } catch { continue; }
                    dirs.Push(s);
                }
                IEnumerable<string> files;
                try { files = Directory.GetFiles(dir); } catch { continue; }
                foreach (string f in files) yield return f;
            }
        }

        /// <summary>Whether a program holds larp's own words (its data and cache folder switches, LARP_DATA_DIR and
        /// LARP_CACHE_DIR, or the same under a fork's own name, as JAXE_DATA_DIR): larp under another name.</summary>
        static bool LooksLikeLarp(Entry e)
        {
            if (e.Size < 1 << 20 || e.Size > 200L << 20) return false;
            try
            {
                using (var st = e.Open())
                using (var ms = new MemoryStream((int)e.Size))
                {
                    st.CopyTo(ms);
                    return EnvPrefixes(ms.ToArray()).Count > 0;
                }
            }
            catch { return false; }
        }

        static readonly Regex DataDirSwitch = new Regex(@"([A-Z][A-Z0-9]{1,15})_DATA_DIR", RegexOptions.CultureInvariant);

        /// <summary>The names a larp program reads its switches under: "LARP", or a fork's own (Jaxe's JAXE, Thanos's
        /// THANOS and FOOLERY, yotikz's YOTIKZ). A name counts when the program holds both NAME_DATA_DIR and
        /// NAME_CACHE_DIR. The program's strings run together ("...LARP_CACHE_DIRLARP_DATA_DIR"), so a name that
        /// only ends with another one ("DIRLARP") is that one.</summary>
        public static List<string> EnvPrefixes(byte[] program)
        {
            string text = Encoding.ASCII.GetString(program); // one char per byte, so the indexes match
            var found = DataDirSwitch.Matches(text).Cast<Match>().Select(m => m.Groups[1].Value).Distinct()
                                     .Where(p => text.Contains(p + "_CACHE_DIR")).ToList();
            return found.Where(p => !found.Any(q => q.Length < p.Length && p.EndsWith(q, StringComparison.Ordinal)))
                        .OrderBy(p => p == "LARP" ? 0 : 1).ThenBy(p => p, StringComparer.Ordinal).ToList();
        }

        static readonly Dictionary<string, (long Size, DateTime Time, List<string> Names)> prefixCache = new Dictionary<string, (long, DateTime, List<string>)>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The switch names of the installed larp.exe (see <see cref="EnvPrefixes(byte[])"/>), read once per
        /// version of the file. Empty when it can't be read.</summary>
        public static List<string> EnvPrefixes(string exe)
        {
            try
            {
                var fi = new FileInfo(exe);
                if (!fi.Exists) return new List<string>();
                lock (prefixCache)
                    if (prefixCache.TryGetValue(exe, out var c) && c.Size == fi.Length && c.Time == fi.LastWriteTimeUtc) return c.Names;
                var names = EnvPrefixes(File.ReadAllBytes(exe));
                lock (prefixCache) prefixCache[exe] = (fi.Length, fi.LastWriteTimeUtc, names);
                return names;
            }
            catch { return new List<string>(); }
        }

        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);
        static readonly string[] UserTop = { "data", "cache", "logs", "backups", ".update", ".update-old" };
        static readonly string[] UserFiles = { "game-dir.txt", "launcher.ini", "controls.ini", "installed-mods.json" };
        static readonly string[] Pictures = { ".png", ".jpg", ".jpeg", ".bmp", ".svg", ".ico" };

        /// <summary>The zips in the package's folder that hold a larp package (bin\larp.exe), newest first.</summary>
        public static List<PackageUpdate> Find(string root)
        {
            var found = new List<PackageUpdate>();
            string[] zips;
            try { zips = Directory.GetFiles(root, "*.zip"); } catch { return found; }
            foreach (string z in zips.OrderByDescending(File.GetLastWriteTimeUtc))
            {
                var u = Read(z);
                if (u != null) found.Add(u);
            }
            return found;
        }

        /// <summary>A zip or folder chosen to install from (Custom), read; null with <paramref name="error"/> saying why
        /// it can't be. <paramref name="root"/> is Ignition's folder.</summary>
        public static PackageUpdate ReadChosen(string path, string root, out string error)
        {
            error = null;
            bool folder = Directory.Exists(path);
            string name = Path.GetFileName(path.TrimEnd('\\'));
            if (folder && FolderProblem(path, root) is string problem) { error = problem; return null; }
            PackageUpdate u;
            try { u = Read(path); }
            catch (Exception ex) { error = (folder ? L.T("Couldn't read that folder:") : L.T("Couldn't read that zip:")) + " " + ex.Message; return null; }
            if (u == null) { error = L.F("There's no larp.exe in {0}, so it holds no larp.", name); return null; }
            if (u.IsPatch) { error = L.F("{0} only updates an installed larp. Choose the FULL zip.", name); return null; }
            return u;
        }

        /// <summary>larp next to Ignition before it is installed: the zips beside it, and the folders beside it with a
        /// larp.exe in them (two folders deep at most, as an unzipped "Larp-dilih-1.2.3\larp-dilih-7c3d00a2f\bin\"),
        /// newest first. Patches (update-only zips) aren't listed.</summary>
        public static List<PackageUpdate> FindNear(string folder)
        {
            var found = new List<(PackageUpdate u, DateTime at)>();
            try
            {
                foreach (string z in Directory.GetFiles(folder, "*.zip"))
                    try { var u = Read(z); if (u != null && !u.IsPatch) found.Add((u, File.GetLastWriteTimeUtc(z))); } catch { }
                foreach (string d in Directory.GetDirectories(folder))
                {
                    string name = Path.GetFileName(d);
                    if (UserTop.Contains(name, StringComparer.OrdinalIgnoreCase) || name.Equals("bin", StringComparison.OrdinalIgnoreCase)
                        || (File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) continue;
                    string exe = LarpExeWithin(d, 3);
                    if (exe == null || FolderProblem(d, folder) != null) continue;
                    try { var u = Read(d); if (u != null && !u.IsPatch) found.Add((u, File.GetLastWriteTimeUtc(exe))); } catch { }
                }
            }
            catch { }
            return found.OrderByDescending(f => f.at).Select(f => f.u).ToList();
        }

        /// <summary>A larp.exe in <paramref name="dir"/> or its folders, <paramref name="depth"/> levels down at most.</summary>
        static string LarpExeWithin(string dir, int depth)
        {
            try
            {
                string exe = Path.Combine(dir, "larp.exe");
                if (File.Exists(exe)) return exe;
                if (depth == 0) return null;
                foreach (string d in Directory.GetDirectories(dir))
                {
                    if (UserTop.Contains(Path.GetFileName(d), StringComparer.OrdinalIgnoreCase)) continue;
                    if (LarpExeWithin(d, depth - 1) is string found) return found;
                }
            }
            catch { }
            return null;
        }

        /// <summary>Reads a zip's or a folder's layout; null if it holds no larp. Throws IOException while a zip is
        /// still being copied in (it can't be opened yet).</summary>
        public static PackageUpdate Read(string path)
        {
            bool folder = Directory.Exists(path);
            return WithEntries(path, folder, entries => Detect(path, folder, entries));
        }

        static PackageUpdate Detect(string source, bool folder, List<Entry> entries)
        {
            string FileName(string rel) => rel.Substring(rel.LastIndexOf('/') + 1);
            bool Mine(string rel) => UserTop.Contains(rel.Split('/')[0], StringComparer.OrdinalIgnoreCase); // an installed package's data\, cache\...
            // larp.exe wherever it is, the one nearest the top; else a program that is larp under another name, the
            // biggest: a fork's own launcher can name larp's folders too (LARP-no-rtx-launcher.exe beside bin\bandaid.exe)
            var exe = entries.Where(e => !Mine(e.Rel) && FileName(e.Rel).Equals("larp.exe", StringComparison.OrdinalIgnoreCase))
                             .OrderBy(e => e.Rel.Count(c => c == '/')).ThenBy(e => e.Rel.Length).FirstOrDefault()
                   ?? entries.Where(e => !Mine(e.Rel) && e.Rel.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
                                         && !GitHub.IsIgnitionExe(FileName(e.Rel)))
                             .OrderByDescending(e => e.Size).ThenBy(e => e.Rel.Count(c => c == '/')).FirstOrDefault(LooksLikeLarp);
            if (exe == null) return null;
            string dir = exe.Rel.Contains("/") ? exe.Rel.Substring(0, exe.Rel.LastIndexOf('/')) : "";
            string dirName = dir.Substring(dir.LastIndexOf('/') + 1);
            var u = new PackageUpdate { ZipPath = source, IsFolder = folder, ExeFound = exe.Rel.Replace('/', '\\') };
            if (dirName.Equals("bin", StringComparison.OrdinalIgnoreCase))
            {
                u.prefix = dir.Substring(0, dir.Length - 3); // "GimzzyLarpV4/" or ""
                u.exeRel = "bin/" + FileName(exe.Rel);
            }
            else if (dirName.Equals("engine", StringComparison.OrdinalIgnoreCase)
                     && entries.Any(e => e.Rel.StartsWith(dir.Substring(0, dir.Length - 6) + "bin/launch", StringComparison.OrdinalIgnoreCase)))
            {
                u.engine = true;
                u.prefix = dir.Substring(0, dir.Length - 6); // "AURA/"
                u.exeRel = dirName + "/" + FileName(exe.Rel);
            }
            else
            {
                // larp.exe with its files around it and no bin\: that folder is the package's top, its files go into bin\
                u.Flat = true;
                u.prefix = dir.Length > 0 ? dir + "/" : "";
                u.exeRel = FileName(exe.Rel);
            }
            Entry At(string rel) => entries.FirstOrDefault(e => e.Rel.Equals(u.prefix + rel, StringComparison.OrdinalIgnoreCase));
            string FirstLine(Entry e)
            {
                try { using (var r = new StreamReader(e.Open())) return (r.ReadLine() ?? "").Trim(); } catch { return ""; }
            }
            string bin = u.Flat ? "" : "bin/";
            u.IsPatch = !folder && Path.GetFileNameWithoutExtension(source).EndsWith("-UPDATE", StringComparison.OrdinalIgnoreCase)
                        || entries.Any(e => FileName(e.Rel).Equals("INSTALL-UPDATE.txt", StringComparison.OrdinalIgnoreCase));
            var script = ForkLaunch.ScriptNames.Select(n => At(bin + n)).FirstOrDefault(e => e != null);
            if (script != null && script.Size < 4 << 20)
                try { using (var r = new StreamReader(script.Open())) u.LaunchScript = r.ReadToEnd(); } catch { }
            u.HasExtraEnv = At(bin + "extra-env.txt") != null;
            var build = At("BUILD.txt");
            if (build != null) u.BuildLine = FirstLine(build);
            // larp's own builds say so in BUILD.txt's first line ("LARP v1.2.4 - Windows NVIDIA", "... built 2026-12-05
            // 05:57:42"). A full package whose BUILD.txt doesn't (DelusionFix's "DelusionFix v1.6.0", larp-dilih's
            // "larp-dilih tester package ..."), or that has none (GimzzyLarpV4), is a fork of larp
            if (!u.IsPatch && ForkName(u.BuildLine) != null)
            {
                u.IsFork = true; // a fork Ignition installed before (the folder of another Ignition): its line stays
                u.ForkBuild = null;
                u.NamedFrom = "BUILD.txt";
            }
            else if (!u.IsPatch && LarpVersion(u.BuildLine) == null && BuiltAt(u.BuildLine) == null)
            {
                // a line is written for it into BUILD.txt, above its own, naming it, so a BUILD.txt that isn't larp's
                // isn't read as larp's and none left behind goes on naming the larp it replaced. Its name and version
                // from the zip's or folder's name ("GimzzyLarpV4.0.4", "Larp-dilih-1.2.3"), else from the folder holding
                // it; a version the name lacks from its BUILD.txt ("DelusionFix v1.6.0") or its notes
                u.IsFork = true;
                u.ForkBuild = build == null ? "" : ReadAll(build);
                string sourceName = folder ? Path.GetFileName(Path.GetFullPath(source).TrimEnd('\\')) : Path.GetFileNameWithoutExtension(source);
                var (name, version) = NameAndVersion(sourceName);
                u.NamedFrom = folder ? "folder" : "zip";
                if (name == null && u.prefix.Length > 0)
                {
                    (name, version) = NameAndVersion(u.prefix.TrimEnd('/').Split('/').Last());
                    u.NamedFrom = "folder";
                }
                if (version == null && VersionIn(u.BuildLine) is string fromBuild)
                {
                    version = fromBuild;
                    u.NamedFrom += "+BUILD.txt";
                }
                if (version == null)
                    foreach (var note in entries.Where(e => e.Rel.StartsWith(u.prefix, StringComparison.OrdinalIgnoreCase) && e.Rel.IndexOf('/', u.prefix.Length) < 0
                                                         && Regex.IsMatch(FileName(e.Rel), @"^(CHANGES|CHANGELOG|README|VERSION)[^/]*\.(txt|md)$", RegexOptions.IgnoreCase)))
                    {
                        // a "v1.2" in its first line, or a changelog's first "## 1.2.3" heading
                        string text = ReadAll(note, 8000);
                        var m = Regex.Match(text.Split('\n')[0], @"(?<![\w.])[vV](\d+(?:\.\d+){0,3})\b");
                        if (!m.Success) m = Regex.Match(text, @"^#+\s*\[?[vV]?(\d+\.\d+(?:\.\d+){0,2})\b", RegexOptions.Multiline);
                        if (!m.Success) continue;
                        version = m.Groups[1].Value;
                        u.NamedFrom += "+" + FileName(note.Rel);
                        break;
                    }
                u.BuildLine = (name ?? "larp fork") + (version != null ? " v" + version : "") + ForkMark + Path.GetFileName(Path.GetFullPath(source).TrimEnd('\\'));
            }
            // larp's runtime libraries the package doesn't bring (DelusionFix leaves them to its configure.cmd)
            // (Aura, victory-bogdy and Larp More Better leave out d3d12SDKLayers.dll: Direct3D's debug layer, which playing never loads)
            // (J-BOX and VIBox load none of them: jbox.exe brings its own D3D12Core.dll, vibox.exe uses Windows' Direct3D)
            bool ownRuntime = new[] { "jbox.exe", "vibox.exe" }.Contains(FileName(exe.Rel), StringComparer.OrdinalIgnoreCase);
            u.Missing = ownRuntime ? new List<string>() : Runtime.Where(r => !r.EndsWith("SDKLayers.dll", StringComparison.OrdinalIgnoreCase)
                                           && !entries.Any(e => e.Rel.Equals(u.prefix + (u.engine ? "engine/" : bin) + r, StringComparison.OrdinalIgnoreCase))).ToList();
            u.runtimesFrom = new[] { "vodka-launcher.exe", "tequila-launcher.exe" }.FirstOrDefault(n => At(bin + n) != null);
            return u;
        }

        static string ReadAll(Entry e, int max = 64 * 1024)
        {
            try
            {
                using (var r = new StreamReader(e.Open()))
                {
                    var buf = new char[max];
                    int n = r.ReadBlock(buf, 0, max);
                    return new string(buf, 0, n);
                }
            }
            catch { return ""; }
        }

        /// <summary>The first version a line names ("DelusionFix v1.6.0" gives 1.6.0), or null.</summary>
        static string VersionIn(string line)
        {
            var m = Regex.Match(line ?? "", @"(?<![\w.])[vV]?(\d+\.\d+(?:\.\d+){0,2})(?![\w.])");
            return m.Success ? m.Groups[1].Value : null;
        }

        /// <summary>The libraries larp.exe needs beside it in bin\ (larp's packages bring them all). A package without
        /// some of them gets those of the larp it replaces.</summary>
        static readonly string[] Runtime = { "SDL3.dll", "D3D12/D3D12Core.dll", "D3D12/d3d12SDKLayers.dll" };

        /// <summary>Some builds (VODKA) leave DLSS and frame generation to a separate download.
        /// Keep the installed set only if the new build omits its folder entirely. Never mix
        /// releases within a folder or bring along arbitrary DLLs, plugins or links.</summary>
        static void CarryOverGraphics(string oldBin, string newBin)
        {
            bool linked(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
            if (linked(oldBin)) return;
            void keep(string folder, string[] required, params string[] optional)
            {
                string from = Path.Combine(oldBin, folder), to = Path.Combine(newBin, folder);
                if (Directory.Exists(to) || File.Exists(to) || !Directory.Exists(from) || linked(from)) return;
                bool regular(string name)
                {
                    var f = new FileInfo(Path.Combine(from, name));
                    return f.Exists && (f.Attributes & FileAttributes.ReparsePoint) == 0 && f.Length > 0;
                }
                if (!required.All(regular)) return;
                Directory.CreateDirectory(to);
                foreach (string name in required.Concat(optional.Where(regular)))
                    File.Copy(Path.Combine(from, name), Path.Combine(to, name));
            }
            keep("dlss", new[] { "nvngx_dlss.dll" }, "nvngx_dlssd.dll", "nvngx_dlssg.dll", "nvngx_dlssnr.dll", "LICENSE.txt");
            keep("dlss-nr-compat", new[] { "nvngx_dlssnr.dll" }); // DLSS 5 Neural Rendering on RTX 20 to 40 (VODKA 0.7.3)
            keep("streamline", Hardware.StreamlineDlls,
                "license.txt", "3rd-party-licenses.md", "nvngx_dlss.license.txt", "reflex.license.txt");
        }

        /// <summary>The fork's own BUILD.txt, kept below the line Ignition writes ("" when it has none).</summary>
        string ForkBuild = "";
        /// <summary>The folder's data\ (saves and settings) was copied in too.</summary>
        public bool BroughtSaves { get; private set; }
        /// <summary>Which of <see cref="Runtime"/> the package doesn't bring.</summary>
        public List<string> Missing { get; private set; } = new List<string>();
        /// <summary>VODKA's or Tequila's own launcher, which downloads what <see cref="Missing"/> names; null for the others.</summary>
        string runtimesFrom;

        /// <summary>A name with its version at the end, as zips and folders of forks are named: "GimzzyLarpV4.0.4" is
        /// (GimzzyLarp, 4.0.4), "my-larp-2.1" is (my-larp, 2.1), "larp fork" is (larp fork, null). A name without
        /// letters is (null, ...).</summary>
        public static (string name, string version) NameAndVersion(string text)
        {
            string t = Regex.Replace(text ?? "", @"\s*\(\d+\)$", "").Trim();          // a second download's " (1)"
            t = Regex.Replace(t, @"[\s._-]+(?=[0-9a-f]*[a-f])(?=[0-9a-f]*\d)[0-9a-f]{7,40}$", "");          // a commit's ("-7c3d00a2f")
            t = Regex.Replace(t, @"[\s._-]+x86-64(?:-v\d)?$", "", RegexOptions.IgnoreCase); // the processor it is built for (victory-bogdy)
            t = Regex.Replace(t, @"(?:[\s._-]*(?:FULL|windows|win64|x64|nvidia|amd))+$", "", RegexOptions.IgnoreCase).Trim();
            t = Regex.Replace(t, @"(\d+\.\d+\.\d+)-[a-z]+\.(\d+)$", "$1.$2", RegexOptions.IgnoreCase); // "0.3.1-test.46" (Kelvaroq), as ParseVersion reads its tag
            var m = Regex.Match(t, @"^(.*?)[\s._-]*[vV]?(\d+(?:\.\d+){0,3})$");
            string name = m.Success ? m.Groups[1].Value : t, version = m.Success ? m.Groups[2].Value : null;
            name = name.Trim(' ', '-', '_', '.');
            if (!Regex.IsMatch(name, "[A-Za-z]")) return (null, version);
            return (name, version);
        }

        /// <summary>A full package whose BUILD.txt isn't larp's, or that has none: a fork of larp. Ignition writes a line
        /// naming it at the top of its BUILD.txt.</summary>
        public bool IsFork { get; private set; }

        /// <summary>Between a fork's name and the zip or folder it came from, in the line Ignition writes. Ignition 1.6.7
        /// wrote the second; both are read.</summary>
        const string ForkMark = " - a larp fork, installed by Ignition from ";
        static readonly string[] ForkMarks = { ForkMark, " - a larp fork without a BUILD.txt, installed by Ignition from " };

        static int MarkAt(string line, out int length)
        {
            foreach (string m in ForkMarks)
            {
                int i = (line ?? "").IndexOf(m, StringComparison.Ordinal);
                if (i > 0) { length = m.Length; return i; }
            }
            length = 0;
            return -1;
        }

        /// <summary>The fork's version in a line Ignition wrote for it ("GimzzyLarp v4.0.4 - ..." gives 4.0.4), or null.</summary>
        public static Version ForkVersion(string buildLine)
        {
            string n = ForkName(buildLine);
            var m = Regex.Match(n ?? "", @"[vV]?(\d+(?:\.\d+){0,3})$");
            if (!m.Success) return null;
            string v = m.Groups[1].Value.Contains(".") ? m.Groups[1].Value : m.Groups[1].Value + ".0";
            return Version.TryParse(v, out var x) ? x : null;
        }

        /// <summary>Compares versions with missing parts as 0 (4.0 is 4.0.0, which Version itself doesn't see).</summary>
        public static int Compare(Version a, Version b)
        {
            Version Full(Version v) => new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
            return Full(a).CompareTo(Full(b));
        }

        /// <summary>The fork's name without its version, to tell whether two lines name the same fork ("gimzzylarp").</summary>
        public static string ForkBase(string buildLine)
        {
            string n = ForkName(buildLine);
            return n == null ? null : NameAndVersion(n).name?.ToLowerInvariant() ?? n.ToLowerInvariant();
        }

        /// <summary>What was found in the zip or folder, line by line, for the question before it is installed.</summary>
        public string Findings(Package pkg = null)
        {
            var lines = new List<string> { L.F("larp.exe: {0}", ExeFound) };
            if (Flat) lines.Add(L.T("It has no bin\\ folder, so Ignition puts the files around larp.exe into bin\\."));
            if (IsFork)
            {
                string from = string.Join(" " + L.T("and") + " ", (NamedFrom ?? "").Split('+').Select(n =>
                    n == "zip" ? L.T("the zip's name") : n == "folder" ? L.T("the folder's name") : n));
                lines.Add(ForkBuild == null ? L.F("Build: {0}, a larp fork, from its BUILD.txt.", ForkName(BuildLine))
                        : ForkBuild.Length == 0 ? L.F("Build: {0}. It has no BUILD.txt, so Ignition names it after {1}.", ForkName(BuildLine), from)
                        : L.F("Build: {0}. Its BUILD.txt isn't larp's, so it's a fork. Ignition names it after {1}.", ForkName(BuildLine), from));
            }
            else lines.Add(L.F("Build: {0}, from its BUILD.txt.", Describe(BuildLine) ?? BuildLine));
            if (Missing.Count > 0 && !IsPatch)
            {
                string names = string.Join(", ", Missing.Select(m => m.Replace('/', '\\')));
                lines.Add(pkg != null && Missing.All(m => File.Exists(Path.Combine(pkg.Bin, m.Replace('/', '\\'))))
                    ? L.F("It doesn't bring {0}, so Ignition keeps your larp's.", names)
                    : runtimesFrom != null
                    ? L.F("It doesn't bring {0}, which it needs to start. Open {1} once after installing and pick Runtimes.", names, "bin\\" + runtimesFrom)
                    : L.F("It doesn't bring {0}, which larp needs to start. Run its configure.cmd (in scripts\\) once after installing.", names));
            }
            if (LaunchScript.Length > 0)
            {
                var names = ForkLaunch.Switches(LaunchScript);
                lines.Add(names.Count > 0
                    ? L.F("Launch script (bin\\launch.ps1): its switches are passed too, as options.ini sets them: {0}.", string.Join(", ", names))
                    : L.T("Launch script (bin\\launch.ps1): it sets nothing Ignition doesn't set itself."));
            }
            if (HasExtraEnv) lines.Add(L.T("bin\\extra-env.txt: Ignition also passes its LARP_ lines."));
            return string.Join("\n", lines);
        }

        /// <summary>The fork's name a BUILD.txt line Ignition wrote for a fork gives ("GimzzyLarp v4.0.4"), or null for any other line.</summary>
        public static string ForkName(string buildLine)
        {
            int i = MarkAt(buildLine, out _);
            return i > 0 ? buildLine.Substring(0, i) : null;
        }

        /// <summary>The zip (or folder) a fork was installed from, as that line names it ("GimzzyLarpV4.0.4.zip"), or
        /// null. A fork from GitHub whose versions can't be compared has a new release when its zip has another name.</summary>
        public static string ForkZip(string buildLine)
        {
            int i = MarkAt(buildLine, out int len);
            return i > 0 ? buildLine.Substring(i + len).Trim() : null;
        }

        static string Norm(string p) => p.Replace('\\', '/').TrimStart('/');

        /// <summary>When a BUILD.txt line says the build was made ("2026-12-05 05:57:42"), or null.</summary>
        public static DateTime? BuiltAt(string buildLine)
        {
            var m = Regex.Match(buildLine ?? "", @"built (\d{4}-\d\d-\d\d \d\d:\d\d:\d\d)");
            return m.Success && DateTime.TryParse(m.Groups[1].Value, out var t) ? t : (DateTime?)null;
        }

        /// <summary>The larp version a BUILD.txt line names, or null (older builds only gave the date). The line has been
        /// "larp v1.1.6 [Windows NVIDIA / Stable] - ...", "LARP v1.1.11-amd - Windows (AMD Radeon) ..." and
        /// "Larp Community Enhanced Fork v1.1.12 (Windows NVIDIA)" and, since the move to larpcity/larp, "LarpCity v1.2.4 -
        /// Windows NVIDIA": the first vX.Y.Z after "larp" or "LarpCity".</summary>
        public static Version LarpVersion(string buildLine)
        {
            if (ForkName(buildLine) != null) return null; // a fork's numbers aren't larp's
            var m = Regex.Match(buildLine ?? "", @"\blarp(?:city)?\b.*?\b(v\d+(?:\.\d+){1,3}(?:-[a-z]+\.\d+)?)", RegexOptions.IgnoreCase);
            return m.Success ? ParseVersion(m.Groups[1].Value) : null;
        }

        /// <summary>A version as larp writes it: "v1.1.12" is 1.1.12, and a rebuild of a flavour, "v1.1.12-amd.2", is
        /// 1.1.12.2 (its zips are named larp-v1.1.12.2-windows-amd-…, so both must read the same). Null if none.</summary>
        public static Version ParseVersion(string text)
        {
            var m = Regex.Match(text ?? "", @"(\d+(?:\.\d+){1,3})(?:-[a-z]+\.(\d+))?", RegexOptions.IgnoreCase);
            if (!m.Success || !Version.TryParse(m.Groups[1].Value, out var v)) return null;
            if (m.Groups[2].Success && v.Revision < 0 && int.TryParse(m.Groups[2].Value, out int r))
                v = new Version(v.Major, v.Minor, Math.Max(0, v.Build), r);
            return v;
        }

        /// <summary>"amd" or "nvidia" from a BUILD.txt line ("[Windows AMD ...]", "v1.1.11-amd", "(Windows NVIDIA)"), or null.</summary>
        public static string LarpFlavour(string buildLine)
        {
            if (ForkName(buildLine) != null) return null;
            var m = Regex.Match(buildLine ?? "", @"\b(amd|nvidia)\b", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value.ToLowerInvariant() : null;
        }

        /// <summary>A BUILD.txt line in a few words: "v1.1.6 (NVIDIA)", "the build of 5 Dec 2026, 05:57", or null.</summary>
        public static string Describe(string buildLine)
        {
            if (ForkName(buildLine) is string fork)
            {
                // Kelvaroq and VCRR are programs of their own: their name as the list of builds writes it ("vcrr v0.4.3" is VCRR v0.4.3)
                string own = GitHub.Builds.Select(b => b.Label).FirstOrDefault(n => !n.StartsWith("larp ")
                    && (fork.Equals(n, StringComparison.OrdinalIgnoreCase) || fork.StartsWith(n + " ", StringComparison.OrdinalIgnoreCase)));
                return own != null ? own + fork.Substring(own.Length) : L.F("{0} (a larp fork)", fork);
            }
            var v = LarpVersion(buildLine);
            if (v != null)
            {
                string f = LarpFlavour(buildLine);
                return "v" + v + (f == null ? "" : " (" + (f == "amd" ? "AMD" : f == "nvidia" ? "NVIDIA" : f) + ")");
            }
            var at = BuiltAt(buildLine);
            return at.HasValue ? L.F("the build of {0}", at.Value.ToString("d MMM yyyy, HH:mm", L.Culture)) : null;
        }

        /// <summary>Where a file of the package goes in the tidied folder (relative to it, with \), or null to leave
        /// it out. <paramref name="rel"/> is its path in the package, with /.</summary>
        static string Target(string rel)
        {
            string[] parts = rel.Split('/');
            string top = parts[0], name = parts[parts.Length - 1], ext = Path.GetExtension(name).ToLowerInvariant();
            if (UserTop.Contains(top, StringComparer.OrdinalIgnoreCase)) return null;
            if (parts.Length == 1)
            {
                if (UserFiles.Contains(name, StringComparer.OrdinalIgnoreCase)) return null;
                if (ext == ".cmd" || ext == ".bat") return Path.Combine("scripts", name);
                if (Pictures.Contains(ext))
                    return name.StartsWith("background", StringComparison.OrdinalIgnoreCase) ? Path.Combine("assets", "backgrounds", name)
                         : Path.Combine("assets", "logos", name);
                if (ext == ".ttf" || ext == ".otf") return Path.Combine("assets", "fonts", name);
                return name; // Ignition.exe, README.txt, BUILD.txt, options.ini, anything new
            }
            if (top.Equals("backgrounds", StringComparison.OrdinalIgnoreCase) || top.Equals("fonts", StringComparison.OrdinalIgnoreCase)
                || top.Equals("logos", StringComparison.OrdinalIgnoreCase))
                return Path.Combine(new[] { "assets" }.Concat(parts).ToArray());
            return Path.Combine(parts); // bin\..., assets\..., scripts\..., launcher\...
        }

        /// <summary>Where a file of a package without a bin\ folder goes: its notes, options.ini and .cmd files where
        /// larp's own go, and larp.exe's other files (DLLs, folders) into bin\ beside it.</summary>
        static string FlatTarget(string rel)
        {
            string[] parts = rel.Split('/');
            string name = parts[0], ext = Path.GetExtension(name).ToLowerInvariant();
            if (UserTop.Contains(name, StringComparer.OrdinalIgnoreCase)) return null;
            if (parts.Length == 1)
            {
                if (UserFiles.Contains(name, StringComparer.OrdinalIgnoreCase)) return null;
                if (GitHub.IsIgnitionExe(name)) return null; // another copy of Ignition
                if (ext == ".cmd" || ext == ".bat" || ext == ".md" || name.Equals("options.ini", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("BUILD.txt", StringComparison.OrdinalIgnoreCase)
                    || Regex.IsMatch(name, @"^(README|CHANGES|CHANGELOG|LICENSE|VERSION)", RegexOptions.IgnoreCase))
                    return Target(rel);
            }
            return Path.Combine(new[] { "bin" }.Concat(parts).ToArray());
        }

        /// <summary>Where a file of a package with its program in engine\ goes: engine\ into bin\, the rest as larp's own. Left
        /// out are the .cmd files that only work with an engine\ folder, and the ready-made save.</summary>
        static string EngineTarget(string rel)
        {
            if (rel.StartsWith("engine/", StringComparison.OrdinalIgnoreCase)) return Target("bin/" + rel.Substring(7));
            if (Regex.IsMatch(rel, @"^(aura\.cmd$|baixar-xess\.cmd$|save-pronto/)", RegexOptions.IgnoreCase)) return null;
            return Target(rel);
        }

        /// <summary>Why a folder can't be installed from, or null: Ignition's own folder, one holding it, or one
        /// inside the folders an update replaces would be moved away while it is read.</summary>
        public static string FolderProblem(string folder, string root)
        {
            string f = Path.GetFullPath(folder).TrimEnd('\\') + "\\", r = Path.GetFullPath(root).TrimEnd('\\') + "\\";
            if (r.StartsWith(f, StringComparison.OrdinalIgnoreCase))
                return L.T("That folder is Ignition's own, or holds it. Choose the folder the fork is in.");
            foreach (string inside in new[] { "bin", ".update", ".update-old" })
                if (f.StartsWith(r + inside + "\\", StringComparison.OrdinalIgnoreCase))
                    return L.T("That folder is inside the larp Ignition runs, and the install replaces it. Copy it somewhere else first.");
            return null;
        }

        /// <summary>The outcome: whether the launcher itself was replaced (it takes effect at the next start).</summary>
        public sealed class Result { public bool LauncherReplaced; public int Files; public string DlssError; }

        /// <summary>Updates the package's folder from the zip. Runs off the UI thread; <paramref name="say"/> gets
        /// short progress lines.</summary>
        public Result Apply(Package pkg, Action<string> say)
        {
            try { return ApplyCore(pkg, say); }
            finally { Cleanup(pkg.Root); } // the staging folders go, whether it worked or was rolled back
        }

        Result ApplyCore(Package pkg, Action<string> say)
        {
            string root = pkg.Root, stage = Path.Combine(root, ".update"), old = Path.Combine(root, ".update-old");
            Cleanup(root);
            Directory.CreateDirectory(stage);
            Hide(stage);
            var targets = new List<string>(); // relative paths staged
            bool newOptions = false, newReadme = false;

            // 1. unpack everything into .update\, laid out the tidy way
            say(L.T("Unpacking the update…"));
            if (IsFolder && FolderProblem(ZipPath, root) is string problem) throw new InvalidDataException(problem);
            WithEntries(ZipPath, IsFolder, entries =>
            {
                foreach (var e in entries)
                {
                    string rel = e.Rel;
                    if (!rel.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                    rel = rel.Substring(prefix.Length);
                    if (rel.Length == 0) continue;
                    string t = rel.Equals(exeRel, StringComparison.OrdinalIgnoreCase) ? Path.Combine("bin", "larp.exe") // larp under another name too
                             : engine ? EngineTarget(rel) : Flat ? FlatTarget(rel) : Target(rel);
                    if (t == null) continue;
                    string dest = Path.Combine(stage, t);
                    if (!Path.GetFullPath(dest).StartsWith(stage + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) continue; // no ..\ tricks
                    if (targets.Contains(t, StringComparer.OrdinalIgnoreCase)) continue; // a second larp.exe beside a renamed one
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    using (var from = e.Open())
                    using (var to = new FileStream(dest, FileMode.Create, FileAccess.Write))
                        from.CopyTo(to);
                    if (t.StartsWith("scripts" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) && parts1(rel))
                        PointScriptAtBin(dest, Flat);
                    if (t.Equals("options.ini", StringComparison.OrdinalIgnoreCase)) newOptions = true;
                    if (t.Equals("README.txt", StringComparison.OrdinalIgnoreCase)) newReadme = true;
                    targets.Add(t);
                }
                return 0;
            });
            if (!File.Exists(Path.Combine(stage, "bin", "larp.exe"))) throw new InvalidDataException("The zip has no bin\\larp.exe.");
            if (IsPatch && !File.Exists(pkg.LarpExe))
                throw new InvalidDataException(Path.GetFileName(ZipPath) + " only updates an installed larp. Use the FULL zip to install it.");

            // your options.ini values, into the new file (its comments and any new keys come from the new one)
            if (newOptions)
            {
                var mine = Package.ReadIni(pkg.OptionsIni);
                if (mine.Count > 0) Package.WriteIni(Path.Combine(stage, "options.ini"), mine);
            }
            if (newReadme) TidyReadme(Path.Combine(stage, "README.txt"));
            if (IsFork && ForkBuild != null)
            {
                File.WriteAllText(Path.Combine(stage, "BUILD.txt"), BuildLine + "\r\n" + (ForkBuild.Length > 0 ? "\r\n" + ForkBuild.TrimEnd() + "\r\n" : ""), Utf8);
                if (!targets.Contains("BUILD.txt", StringComparer.OrdinalIgnoreCase)) targets.Add("BUILD.txt");
            }
            // the runtime libraries a package leaves out (to be downloaded by its own configure.cmd): those of the larp
            // it replaces, which larp.exe can't start without
            if (!IsPatch)
                foreach (string r in Missing)
                {
                    string from = Path.Combine(pkg.Bin, r.Replace('/', '\\')), to = Path.Combine(stage, "bin", r.Replace('/', '\\'));
                    if (!File.Exists(from) || File.Exists(to)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(to));
                    File.Copy(from, to);
                }
            // Keep mods and optional graphics runtimes before replacing bin\ as a whole.
            if (!IsPatch && KeepMods && Directory.Exists(pkg.Bin))
            {
                string newBin = Path.Combine(stage, "bin");
                Vise.CarryOver(pkg.Bin, newBin);
                new ModInstaller(pkg.Larp, () => null).CarryOver(newBin); // larp's mods, with Darner chosen too
                ReShade.CarryOver(pkg.Bin, newBin);
                CarryOverGraphics(pkg.Bin, newBin);
            }
            string dlssError = null;
            if (!IsPatch && Bogdy.IsIn(Path.Combine(stage, "bin")) && Hardware.Cards().Any(c => c.Rtx))
                try { Bogdy.AddDlss(Path.Combine(stage, "bin"), say); }
                catch (Exception ex) { dlssError = ex.Message; } // it plays without them

            // 2. move the old files aside and the new ones in; on any failure, put everything back
            say(L.T("Replacing files…"));
            Directory.CreateDirectory(old);
            Hide(old);
            var movedAside = new List<string>(); // relative paths now in .update-old
            var movedIn = new List<string>();
            string self = Path.GetFullPath(typeof(PackageUpdate).Assembly.Location);
            bool launcherReplaced = false;
            try
            {
                if (IsPatch)
                {
                    // an update-only zip: each folder it brings (shader-replace\) goes as a whole, each file is replaced;
                    // what it doesn't bring (the DLLs, dlss\, fsr\, D3D12\) stays
                    string sbin = Path.Combine(stage, "bin");
                    foreach (string d in Directory.GetDirectories(sbin).Concat(Directory.GetFiles(sbin)))
                    {
                        string rel = Path.Combine("bin", Path.GetFileName(d));
                        MoveAside(root, old, rel, movedAside);
                        if (Directory.Exists(d)) Directory.Move(d, Path.Combine(root, rel)); else File.Move(d, Path.Combine(root, rel));
                        movedIn.Add(rel);
                    }
                }
                else
                {
                    // bin\ goes as a whole, so files the new build dropped don't linger
                    MoveAside(root, old, "bin", movedAside);
                    Directory.Move(Path.Combine(stage, "bin"), Path.Combine(root, "bin"));
                    movedIn.Add("bin");
                }
                foreach (string t in targets.Where(t => !t.StartsWith("bin" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
                {
                    string dest = Path.Combine(root, t);
                    if (string.Equals(Path.GetFullPath(dest), self, StringComparison.OrdinalIgnoreCase))
                    {
                        if (KeepLauncher) continue;
                        launcherReplaced = true;
                    }
                    if (File.Exists(dest)) MoveAside(root, old, t, movedAside); // a running exe can be moved, not overwritten
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    File.Move(Path.Combine(stage, t), dest);
                    movedIn.Add(t);
                }
            }
            catch
            {
                say(L.T("Putting the old files back…"));
                foreach (string t in movedIn.AsEnumerable().Reverse())
                    try
                    {
                        string p = Path.Combine(root, t);
                        if (Directory.Exists(p)) Directory.Delete(p, true); else if (File.Exists(p)) File.Delete(p);
                    }
                    catch { }
                foreach (string t in movedAside)
                    try
                    {
                        string from = Path.Combine(old, t), to = Path.Combine(root, t);
                        if (Directory.Exists(from)) Directory.Move(from, to); else File.Move(from, to);
                    }
                    catch { }
                throw;
            }

            // 3. a switch to another build: its old bin\ goes onto the shelf; if that fails, it goes with the leftovers as before
            if (ShelveAs != null && !IsPatch && Directory.Exists(Path.Combine(old, "bin")))
                try { Shelf.Put(root, ShelveAs, ShelveTag, Path.Combine(old, "bin")); }
                catch (Exception ex) { say(L.T("Ignition couldn't keep the old build:") + " " + ex.Message); }
            // the leftovers (the old launcher exe stays in .update-old\ while it runs; the next start clears it)
            Cleanup(root);
            // a larp folder that was played from has its saves and settings in data\: brought along when there are
            // none here yet (the first start); otherwise Saves > Transfer saves is the way, which asks first
            if (IsFolder)
                try
                {
                    string from = Path.Combine(Path.GetFullPath(ZipPath), prefix.Replace('/', '\\'), "data"), to = Path.Combine(root, "data");
                    bool empty = !Directory.Exists(to) || !Directory.EnumerateFiles(to, "*", SearchOption.AllDirectories).Any();
                    if (Directory.Exists(from) && empty && Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories).Any())
                    {
                        say(L.T("Copying its saves and settings…"));
                        foreach (string f in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
                        {
                            string dest = Path.Combine(to, f.Substring(from.Length).TrimStart('\\'));
                            Directory.CreateDirectory(Path.GetDirectoryName(dest));
                            File.Copy(f, dest, false);
                        }
                        BroughtSaves = true;
                    }
                }
                catch (Exception ex) { say(L.T("Its saves couldn't be copied:") + " " + ex.Message); }
            if (!KeepZip && !IsFolder) // a folder is only ever copied from
            try { Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(ZipPath, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,
                                                                   Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin); }
            catch { }
            return new Result { LauncherReplaced = launcherReplaced, Files = targets.Count, DlssError = dlssError };
        }

        static bool parts1(string rel) => rel.IndexOf('/') < 0; // a .cmd from the package's top (it points at bin\)

        static void MoveAside(string root, string old, string rel, List<string> movedAside)
        {
            string from = Path.Combine(root, rel), to = Path.Combine(old, rel);
            if (!File.Exists(from) && !Directory.Exists(from)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(to));
            if (Directory.Exists(from)) Directory.Move(from, to); else File.Move(from, to);
            movedAside.Add(rel);
        }

        /// <summary>Removes what an update left: .update\ and .update-old\ (whatever of it can go: an old launcher exe
        /// still running stays until the next start).</summary>
        public static void Cleanup(string root)
        {
            foreach (string d in new[] { ".update", ".update-old" })
            {
                string p = Path.Combine(root, d);
                if (!Directory.Exists(p)) continue;
                try { Directory.Delete(p, true); }
                catch
                {
                    foreach (string f in Directory.GetFiles(p, "*", SearchOption.AllDirectories)) try { File.Delete(f); } catch { }
                    try { Directory.Delete(p, true); } catch { }
                }
            }
        }

        static void Hide(string dir)
        {
            try { var i = new DirectoryInfo(dir); i.Attributes |= FileAttributes.Hidden; } catch { }
        }

        /// <summary>A .cmd from the package's top runs %~dp0bin\...; in scripts\ that is %~dp0..\bin\....</summary>
        static void PointScriptAtBin(string path, bool flat = false)
        {
            string s = File.ReadAllText(path);
            // a package without bin\: its .cmd files point at the files beside them, now in bin\
            if (flat) s = Regex.Replace(s, @"%~dp0(?!\.\.\\)(?!bin\\)", @"%~dp0..\bin\", RegexOptions.IgnoreCase);
            File.WriteAllText(path, Regex.Replace(s, @"%~dp0bin\\", @"%~dp0..\bin\", RegexOptions.IgnoreCase), Encoding.Default);
        }

        /// <summary>The disclaimer at the end of the README (kept there when an update brings its own README).</summary>
        const string Disclaimer =
            "Disclaimer: Ignition is an unofficial, fan-made launcher. It is not affiliated with,\n" +
            "endorsed, sponsored or approved by Rockstar Games, Take-Two Interactive or Microsoft. Grand Theft\n" +
            "Auto, its names, logos and artwork, Xbox and all other trademarks and copyrighted material belong\n" +
            "to their respective owners and are used here only to identify the game. This package does not\n" +
            "include the game: it needs your own copy.";

        const string FrontEndNote =
            "Ignition is only a front end, made separately: its author made the launcher and nothing\n" +
            "else, and is not affiliated with the makers of larp, its translation layers or any other tools\n" +
            "and components it starts. Those belong to their respective authors.";

        /// <summary>The README's pointers at the .cmd files, made to say scripts\ (the rest as it comes).</summary>
        static void TidyReadme(string path)
        {
            string s = File.ReadAllText(path);
            if (!s.Contains("Disclaimer:")) s = s.TrimEnd() + "\n\n" + Disclaimer + "\n";
            if (!s.Contains("only a front end")) s = s.TrimEnd() + "\n\n" + FrontEndNote + "\n";
            if (s.Contains("scripts\\")) { File.WriteAllText(path, s, Utf8); return; }
            s = Regex.Replace(s, @"(?m)^(\d\. |   )(\S+\.cmd)( *)", m => m.Groups[1].Value + "scripts\\" + m.Groups[2].Value
                                                                   + new string(' ', Math.Max(1, m.Groups[3].Value.Length - 8)));
            int nl = s.IndexOf('\n');
            if (nl >= 0)
                s = s.Substring(0, nl + 1) + "\nIgnition.exe does all of the below in one window; the scripts in scripts\\ do the same without it.\n"
                    + "The launcher's pictures and fonts are in assets\\ (backgrounds\\, fonts\\, logos\\).\n" + s.Substring(nl + 1);
            File.WriteAllText(path, s, Utf8);
        }
    }

    /// <summary>The builds of larp put aside when another one is picked: builds\&lt;owner_name&gt;\bin, with shelf.ini
    /// saying its repository and release tag. Picking one again brings it back at once, with everything that was in its
    /// bin\. Saves and settings stay in data\, which every build shares.</summary>
    static class Shelf
    {
        public static string Dir(string root, string repo) => Path.Combine(root, "builds", Regex.Replace(repo, @"[^A-Za-z0-9._-]", "_"));
        public static bool Has(string root, string repo) => File.Exists(Path.Combine(Dir(root, repo), "bin", "larp.exe"));
        public static string Tag(string root, string repo) =>
            Package.ReadIni(Path.Combine(Dir(root, repo), "shelf.ini")).TryGetValue("tag", out string t) ? t : "";

        /// <summary>Puts a build kept as <paramref name="old"/>'s under its new repository, unless that one has one already.</summary>
        public static void Move(string root, string old, string repo)
        {
            string from = Dir(root, old), to = Dir(root, repo);
            if (!Directory.Exists(from) || Directory.Exists(to)) return;
            Directory.Move(from, to);
            Package.WriteIni(Path.Combine(to, "shelf.ini"), new Dictionary<string, string> { ["repo"] = repo });
        }

        /// <summary>Moves <paramref name="bin"/> onto the shelf as <paramref name="repo"/>'s, in place of any put there before.</summary>
        public static void Put(string root, string repo, string tag, string bin)
        {
            string dir = Dir(root, repo), to = Path.Combine(dir, "bin");
            if (Directory.Exists(to)) Directory.Delete(to, true);
            Directory.CreateDirectory(dir);
            Directory.Move(bin, to);
            Package.WriteIni(Path.Combine(dir, "shelf.ini"), new Dictionary<string, string> { ["repo"] = repo, ["tag"] = tag ?? "" });
        }
    }
}
