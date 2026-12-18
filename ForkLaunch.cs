// What a fork of larp's own launch script (bin\launch.ps1) passes to larp.exe, read from the script itself, so a fork
// works without Ignition knowing it by name. A small reader walks the script the way PowerShell would run it, as far
// as it can tell without running anything: the options table it fills from options.ini (`$opt = @{ ... }` and the
// file's `key = value` lines), the paths it builds (`Join-Path $bin 'dlss'`, `Split-Path -Parent`), its `if`
// conditions on those (`-eq`, `-ne`, `-in`, `-notin`, `Test-Path`, `-not`, `-and`, `-or`, the script's switches,
// which are off, and the processor's name), and every `$env:LARP_NAME = value` it reaches. What it can't work out
// (a value from the user's input, a command's output) is left out, never guessed. bin\extra-env.txt, the fork's
// list of extra switches, is applied last as its script does. Ignition's own values (the data and cache folders, the
// frame rate, ...) stay: the fork's script only adds switches Ignition doesn't set.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace Ignition
{
    static class ForkLaunch
    {
        /// <summary>Never taken from a fork: the folders Ignition's Settings, Saves and backups read.</summary>
        static readonly string[] Kept = { "LARP_DATA_DIR", "LARP_CACHE_DIR" };

        /// <summary>The switches Ignition sets itself at every start (a fork's script setting them changes nothing).</summary>
        static readonly string[] IgnitionsOwn = { "LARP_DATA_DIR", "LARP_CACHE_DIR", "LARP_FRAME_RATE", "LARP_DLSS_PATH", "LARP_FSR_PATH", "LARP_SKIP_INTRO", "LARP_SKIP_BINK" };

        /// <summary>What a fork's launch script is called in bin\: larp's name, or Aura's own.</summary>
        internal static readonly string[] ScriptNames = { "launch.ps1", "launch-aura.ps1" };

        static string Script(Package pkg)
        {
            try
            {
                string f = ScriptNames.Select(n => Path.Combine(pkg.Bin, n)).FirstOrDefault(File.Exists);
                return f != null ? File.ReadAllText(f) : "";
            }
            catch { return ""; }
        }

        /// <summary>A path the script builds in engine\, where a fork has its program and DLLs (Aura), as it is here: the
        /// install puts that folder into bin\.</summary>
        static string InBin(Package pkg, string value)
        {
            string engine = Path.Combine(pkg.Root, "engine") + "\\";
            return value.StartsWith(engine, StringComparison.OrdinalIgnoreCase) ? Path.Combine(pkg.Bin, value.Substring(engine.Length)) : value;
        }

        /// <summary>The exit codes on which the fork's script starts the game again (`$again = $p.ExitCode -eq 199` ...
        /// `while ($again)`).</summary>
        public static HashSet<int> RestartCodes(string script)
        {
            var codes = new HashSet<int>();
            string s = Reader.StripComments(script ?? "");
            foreach (Match m in Regex.Matches(s, @"\$(\w+)\s*=\s*\$\w+\.ExitCode\s*-eq\s*(\d+)", RegexOptions.IgnoreCase))
                if (Regex.IsMatch(s, @"while\s*\(\s*\$" + m.Groups[1].Value + @"\s*\)", RegexOptions.IgnoreCase) && int.TryParse(m.Groups[2].Value, out int c)) codes.Add(c);
            foreach (Match m in Regex.Matches(s, @"while\s*\(\s*\$\w+\.ExitCode\s*-eq\s*(\d+)\s*\)", RegexOptions.IgnoreCase))
                if (int.TryParse(m.Groups[1].Value, out int c)) codes.Add(c);
            return codes;
        }

        /// <summary>Whether the fork's launch script starts the game again when it ends with this code.</summary>
        public static bool Restarts(Package pkg, int code) =>
            code != 0 && (code == Kelvaroq.RestartCode && Kelvaroq.Is(pkg) || RestartCodes(Script(pkg)).Contains(code));

        /// <summary>The LARP_ switches a launch script can set that Ignition doesn't set itself, for the summary of
        /// what was found in a fork (whether each is set depends on options.ini at each start).</summary>
        public static List<string> Switches(string script)
        {
            string s = Reader.StripComments(script ?? "");
            return Regex.Matches(s, @"\$env:(LARP_\w+)\s*=(?!=)", RegexOptions.IgnoreCase).Cast<Match>()
                        .Select(m => m.Groups[1].Value.ToUpperInvariant()).Distinct()
                        .Where(n => !IgnitionsOwn.Contains(n)).OrderBy(n => n, StringComparer.Ordinal).ToList();
        }

        /// <summary>Adds the fork's switches to <paramref name="psi"/>; returns a line for the log saying which, or null.</summary>
        public static string Apply(Package pkg, ProcessStartInfo psi)
        {
            var set = new List<string>();
            var skipped = new List<string>();
            void put(string name, string value) { psi.EnvironmentVariables[name] = value; set.Add(name + "=" + value); }

            // a fork that renamed larp's switches (JAXE_...): its script's and extra-env.txt's are read as larp's
            var renamed = OwnNames(pkg);
            string AsLarp(string name)
            {
                name = name.ToUpperInvariant();
                foreach (string n in renamed)
                    if (name.StartsWith(n + "_", StringComparison.Ordinal)) return "LARP" + name.Substring(n.Length);
                return name;
            }

            string script = Script(pkg);
            if (script.Length > 0)
            {
                var r = new Reader(script, pkg.Bin, pkg.Root, Package.ReadIni(pkg.OptionsIni));
                r.Run();
                foreach (var kv in r.Env)
                {
                    string name = AsLarp(kv.Key);
                    if (!name.StartsWith("LARP_", StringComparison.Ordinal) || IgnitionsOwn.Contains(name)) continue; // Ignition's settings for these
                    if (psi.EnvironmentVariables.ContainsKey(name)) continue; // Ignition's own value stays
                    put(name, InBin(pkg, kv.Value));
                }
                // MFG Unlocker's own overlay menu sits on Backspace (the game's Back): a script that sets MFG Unlocker up
                // with RTX40MFG-UI.ini moves it to F24, which keyboards lack, and marks its first-start menu as shown
                if (r.Env.Keys.Any(k => AsLarp(k) == "LARP_MFG_UNLOCKER_DLL") &&script.IndexOf("RTX40MFG-UI.ini", StringComparison.OrdinalIgnoreCase) >= 0)
                    try { QuietMfgMenu(Path.Combine(pkg.Bin, "RTX40MFG-UI.ini")); } catch (Exception ex) { set.Add("(RTX40MFG-UI.ini: " + ex.Message + ")"); }
            }

            // bin\extra-env.txt: LARP_NAME=value lines, applied last, as fork scripts do; never the data and cache folders
            string extra = Path.Combine(pkg.Bin, "extra-env.txt");
            if (File.Exists(extra))
            {
                string[] lines;
                try { lines = File.ReadAllLines(extra); } catch { lines = new string[0]; }
                foreach (string ln in lines)
                {
                    var m = Regex.Match(ln, @"^\s*([A-Za-z][A-Za-z0-9]*_\w+)\s*=\s*(.*?)\s*$");
                    if (!m.Success) continue;
                    string name = AsLarp(m.Groups[1].Value);
                    if (!name.StartsWith("LARP_", StringComparison.Ordinal)) continue;
                    if (Kept.Contains(name)) { skipped.Add(name); continue; }
                    put(name, m.Groups[2].Value);
                }
            }

            if (set.Count == 0 && skipped.Count == 0) return null;
            return "the fork's switches: " + (set.Count > 0 ? string.Join(", ", set) : "none")
                 + (skipped.Count > 0 ? "; left out of bin\\extra-env.txt (Ignition keeps its own folders): " + string.Join(", ", skipped) : "");
        }

        /// <summary>The names a fork reads larp's switches under instead of LARP (JAXE for Jaxe, THANOS and FOOLERY for
        /// Thanos, YOTIKZ for yotikz), from its larp.exe; empty for larp and the forks that kept LARP_.</summary>
        static List<string> OwnNames(Package pkg) => PackageUpdate.EnvPrefixes(pkg.LarpExe).Where(n => n != "LARP").ToList();

        /// <summary>The bridge for a fork that renamed larp's switches: every LARP_ switch of <paramref name="psi"/>
        /// (the data and cache folders, the frame rate, the account, Settings' choices, the fork's own script's) is
        /// set under the fork's name too, so it keeps the saves and settings.ini where Ignition's Saves, Settings and
        /// backups read them. Any of the fork's switches from the environment Ignition runs in go first, as LARP_
        /// ones do. Returns a line for the log, or null for larp and the forks that kept LARP_.</summary>
        public static string Mirror(Package pkg, ProcessStartInfo psi)
        {
            var renamed = OwnNames(pkg);
            if (renamed.Count == 0) return null;
            var env = psi.EnvironmentVariables;
            var keys = env.Keys.Cast<string>().ToList();
            foreach (string k in keys)
                if (renamed.Any(n => k.StartsWith(n + "_", StringComparison.OrdinalIgnoreCase))) env.Remove(k);
            int count = 0;
            foreach (string k in keys.Where(k => k.StartsWith("LARP_", StringComparison.OrdinalIgnoreCase)))
            {
                foreach (string n in renamed) env[n + k.Substring(4).ToUpperInvariant()] = env[k];
                count++;
            }
            return "this build reads larp's switches as " + string.Join(", ", renamed.Select(n => n + "_")) + ": " + count + " of them set under that name too";
        }

        static void QuietMfgMenu(string ui)
        {
            var lines = File.Exists(ui)
                ? File.ReadAllLines(ui).Where(l => !Regex.IsMatch(l, @"^\s*(ToggleKey|FirstLaunchMenuShown)\s*=")).ToList()
                : new List<string>();
            if (!lines.Contains("[Overlay]")) lines.Add("[Overlay]");
            var outp = new List<string>();
            foreach (string l in lines)
            {
                outp.Add(l);
                if (l == "[Overlay]") { outp.Add("ToggleKey=135"); outp.Add("FirstLaunchMenuShown=1"); }
            }
            string text = string.Join("\r\n", outp) + "\r\n";
            if (!File.Exists(ui) || File.ReadAllText(ui) != text) File.WriteAllText(ui, text, Encoding.ASCII);
        }

        static string cpu;
        static string CpuName()
        {
            if (cpu != null) return cpu;
            try
            {
                using (var k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                    return cpu = (k?.GetValue("ProcessorNameString") as string ?? "").Trim();
            }
            catch { return cpu = ""; }
        }

        /// <summary>Walks a launch script as PowerShell would, as far as that can be known without running it.</summary>
        internal sealed class Reader
        {
            readonly string s;
            readonly Dictionary<string, string> vars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            readonly HashSet<string> switches = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            readonly Dictionary<string, string> iniValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            readonly Dictionary<string, Dictionary<string, string>> tables = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

            /// <summary>The LARP_ switches the script sets, as it would set them now.</summary>
            public readonly Dictionary<string, string> Env = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            readonly string optionsPath;

            public Reader(string script, string bin, string root, Dictionary<string, string> options)
            {
                s = StripComments(script);
                optionsPath = Path.GetFullPath(Path.Combine(root, "options.ini"));
                vars["PSScriptRoot"] = bin;
                foreach (var kv in options) iniValues[kv.Key.Trim().ToLowerInvariant()] = (kv.Value ?? "").Trim().ToLowerInvariant();
                var p = Regex.Match(s, @"\bparam\s*\(", RegexOptions.IgnoreCase);
                if (p.Success)
                {
                    int end = Skip(p.Index + p.Length - 1, '(', ')');
                    foreach (Match m in Regex.Matches(s.Substring(p.Index, end - p.Index), @"\$(\w+)")) switches.Add(m.Groups[1].Value);
                }
            }

            public void Run() => Block(0, s.Length);

            /// <summary>The script without its comments (# to the line's end, &lt;# ... #&gt;), strings kept whole.</summary>
            public static string StripComments(string t)
            {
                var b = new StringBuilder(t.Length);
                char q = '\0';
                for (int i = 0; i < t.Length; i++)
                {
                    char c = t[i];
                    if (q != '\0')
                    {
                        b.Append(c);
                        if (q == '"' && c == '`' && i + 1 < t.Length) { b.Append(t[++i]); continue; }
                        if (c == q) { if (i + 1 < t.Length && t[i + 1] == q) { b.Append(t[++i]); continue; } q = '\0'; }
                        continue;
                    }
                    if (c == '\'' || c == '"') { q = c; b.Append(c); continue; }
                    if (c == '<' && i + 1 < t.Length && t[i + 1] == '#')
                    {
                        int e = t.IndexOf("#>", i + 2, StringComparison.Ordinal);
                        i = e < 0 ? t.Length : e + 1;
                        continue;
                    }
                    if (c == '#') { while (i < t.Length && t[i] != '\n') i++; b.Append('\n'); continue; }
                    b.Append(c);
                }
                return b.ToString();
            }

            /// <summary>The index just past the bracket that closes the one at <paramref name="at"/>; strings skipped.</summary>
            int Skip(int at, char open, char close)
            {
                int depth = 0;
                char q = '\0';
                for (int i = at; i < s.Length; i++)
                {
                    char c = s[i];
                    if (q != '\0')
                    {
                        if (q == '"' && c == '`') { i++; continue; }
                        if (c == q) q = '\0';
                        continue;
                    }
                    if (c == '\'' || c == '"') { q = c; continue; }
                    if (c == open) depth++;
                    else if (c == close && --depth == 0) return i + 1;
                }
                return s.Length;
            }

            static readonly Regex IfAt = new Regex(@"\G\s*if\b\s*\(", RegexOptions.IgnoreCase);
            static readonly Regex ElseIfAt = new Regex(@"\G\s*elseif\b\s*\(", RegexOptions.IgnoreCase);
            static readonly Regex ElseAt = new Regex(@"\G\s*else\b\s*\{", RegexOptions.IgnoreCase);

            /// <summary>Runs the statements from <paramref name="from"/> to <paramref name="to"/>.</summary>
            void Block(int from, int to)
            {
                int i = from;
                while (i < to)
                {
                    while (i < to && (char.IsWhiteSpace(s[i]) || s[i] == ';')) i++;
                    if (i >= to) break;
                    var m = IfAt.Match(s, i);
                    if (m.Success && m.Index == i)
                    {
                        i = IfChain(i, to);
                        continue;
                    }
                    int end = StatementEnd(i, to);
                    Statement(s.Substring(i, end - i).Trim());
                    i = end;
                }
            }

            /// <summary>An if / elseif / else chain from <paramref name="i"/>: the first branch known to hold runs; none runs
            /// once a condition can't be told. Returns where the chain ends.</summary>
            int IfChain(int i, int to)
            {
                bool done = false, blocked = false;
                var m = IfAt.Match(s, i);
                while (true)
                {
                    int condStart = m.Index + m.Length - 1;
                    int condEnd = Skip(condStart, '(', ')');
                    string cond = s.Substring(condStart + 1, Math.Max(0, condEnd - condStart - 2));
                    int bodyStart = s.IndexOf('{', condEnd);
                    if (bodyStart < 0 || bodyStart >= to || s.Substring(condEnd, bodyStart - condEnd).Trim().Length > 0) return StatementEnd(condEnd, to);
                    int bodyEnd = Skip(bodyStart, '{', '}');
                    if (!done && !blocked)
                    {
                        bool? c = Cond(cond);
                        if (c == true) { Block(bodyStart + 1, bodyEnd - 1); done = true; }
                        else if (c == null) blocked = true;
                    }
                    i = bodyEnd;
                    var ei = ElseIfAt.Match(s, i);
                    if (ei.Success && ei.Index == i) { m = ei; continue; }
                    var el = ElseAt.Match(s, i);
                    if (el.Success && el.Index == i)
                    {
                        int es = el.Index + el.Length - 1, ee = Skip(es, '{', '}');
                        if (!done && !blocked) Block(es + 1, ee - 1);
                        return ee;
                    }
                    return i;
                }
            }

            /// <summary>Where the statement at <paramref name="i"/> ends: a line's end or ; outside brackets and strings (a
            /// block it opens, as foreach's or a pipeline's, belongs to it and is not run).</summary>
            int StatementEnd(int i, int to)
            {
                int depth = 0;
                char q = '\0';
                for (; i < to; i++)
                {
                    char c = s[i];
                    if (q != '\0')
                    {
                        if (q == '"' && c == '`') { i++; continue; }
                        if (c == q) q = '\0';
                        continue;
                    }
                    if (c == '\'' || c == '"') { q = c; continue; }
                    if (c == '(' || c == '{' || c == '[') depth++;
                    else if (c == ')' || c == '}' || c == ']') depth = Math.Max(0, depth - 1);
                    else if (depth == 0 && (c == '\n' || c == ';'))
                    {
                        // a line ending in a pipe or a backtick goes on
                        string before = s.Substring(0, i).TrimEnd(' ', '\t', '\r');
                        if (c == '\n' && (before.EndsWith("|") || before.EndsWith("`"))) continue;
                        // a block's closing brace on the next line ("} while (...)", "} catch {") belongs to it as well
                        return i;
                    }
                }
                return to;
            }

            void Statement(string st)
            {
                var env = Regex.Match(st, @"^\$env:(\w+)\s*=(?!=)\s*(.+)$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
                if (env.Success)
                {
                    string v = Value(env.Groups[2].Value);
                    if (v != null) Env[env.Groups[1].Value] = v; else Env.Remove(env.Groups[1].Value);
                    return;
                }
                var a = Regex.Match(st, @"^\$(\w+)\s*=(?!=)\s*(.+)$", RegexOptions.Singleline);
                if (!a.Success) return;
                string name = a.Groups[1].Value, expr = a.Groups[2].Value.Trim();
                if (expr.StartsWith("@{"))
                {
                    // an options table: its defaults, then options.ini's values for the keys it has
                    var t = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                    foreach (Match e in Regex.Matches(expr, @"(\w+)\s*=\s*(?:'([^']*)'|""([^""$]*)""|(\d+))"))
                        t[e.Groups[1].Value.ToLowerInvariant()] = (e.Groups[2].Success ? e.Groups[2].Value : e.Groups[3].Success ? e.Groups[3].Value : e.Groups[4].Value).ToLowerInvariant();
                    foreach (string k in t.Keys.ToList()) if (iniValues.TryGetValue(k, out string v)) t[k] = v;
                    tables[name] = t;
                    vars.Remove(name);
                    return;
                }
                var call = Regex.Match(expr, @"^[A-Za-z][\w-]*((?:\s+(?:'[^']*'|""[^""]*""|\$[\w:]+))+)\s*$");
                if (call.Success && Regex.Matches(call.Groups[1].Value, @"'[^']*'|""[^""]*""|\$[\w:]+").Cast<Match>().Any(arg =>
                        Value(arg.Value) is string p && SamePath(p, optionsPath)))
                {
                    // a function of the fork's own handed options.ini's path (DelusionFix's `$opt = Read-Options $ini`):
                    // what it gives back is taken as that file's values
                    tables[name] = new Dictionary<string, string>(iniValues, StringComparer.OrdinalIgnoreCase);
                    vars.Remove(name);
                    return;
                }
                string val = Value(expr);
                if (val != null) vars[name] = val; else vars.Remove(name);
            }

            /// <summary>An expression's value, or null when it can't be known.</summary>
            string Value(string e)
            {
                e = e.Trim();
                while (Wraps(e)) e = e.Substring(1, e.Length - 2).Trim();
                if (e.Length == 0) return null;
                var m = Regex.Match(e, @"^'((?:[^']|'')*)'$");
                if (m.Success) return m.Groups[1].Value.Replace("''", "'");
                m = Regex.Match(e, @"^""([^""$`]*)""$");
                if (m.Success) return m.Groups[1].Value;
                if (Regex.IsMatch(e, @"^-?\d+(\.\d+)?$")) return e;
                m = Regex.Match(e, @"^\$(\w+)\[\s*(?:'([^']*)'|""([^""]*)"")\s*\]$");
                if (m.Success) return Lookup(m.Groups[1].Value, m.Groups[2].Success ? m.Groups[2].Value : m.Groups[3].Value);
                m = Regex.Match(e, @"^\$(\w+)\.(\w+)$");
                if (m.Success && tables.ContainsKey(m.Groups[1].Value)) return Lookup(m.Groups[1].Value, m.Groups[2].Value);
                m = Regex.Match(e, @"^\$(\w+)$");
                if (m.Success) return vars.TryGetValue(m.Groups[1].Value, out string v) ? v : null;
                m = Regex.Match(e, @"^\$env:(\w+)$", RegexOptions.IgnoreCase);
                if (m.Success) return Env.TryGetValue(m.Groups[1].Value, out string ev) ? ev : null;
                m = Regex.Match(e, @"^Join-Path\s+(?:-Path\s+)?(\S+)\s+(?:-ChildPath\s+)?(.+)$", RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    string a = Value(m.Groups[1].Value), b = Value(m.Groups[2].Value);
                    return a == null || b == null ? null : Path.Combine(a, b.TrimStart('\\', '/'));
                }
                m = Regex.Match(e, @"^Split-Path\s+-Parent\s+(.+)$", RegexOptions.IgnoreCase);
                if (!m.Success) m = Regex.Match(e, @"^Split-Path\s+(\S+)\s+-Parent$", RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    string a = Value(m.Groups[1].Value);
                    try { return a == null ? null : Path.GetDirectoryName(a.TrimEnd('\\', '/')); } catch { return null; }
                }
                return null;
            }

            /// <summary>Whether the parentheses at the ends of <paramref name="e"/> are one pair around all of it.</summary>
            static bool Wraps(string e)
            {
                if (!e.StartsWith("(") || !e.EndsWith(")")) return false;
                int depth = 0;
                char q = '\0';
                for (int i = 0; i < e.Length; i++)
                {
                    char c = e[i];
                    if (q != '\0') { if (c == q) q = '\0'; continue; }
                    if (c == '\'' || c == '"') { q = c; continue; }
                    if (c == '(') depth++;
                    else if (c == ')' && --depth == 0 && i < e.Length - 1) return false;
                }
                return true;
            }

            static bool SamePath(string a, string b)
            {
                try { return string.Equals(Path.GetFullPath(a), b, StringComparison.OrdinalIgnoreCase); } catch { return false; }
            }

            string Lookup(string table, string key) =>
                tables.TryGetValue(table, out var t) && t.TryGetValue(key, out string v) ? v : null;

            static readonly Regex Joiner = new Regex(@"\s+-(or|and)\s+", RegexOptions.IgnoreCase);

            /// <summary>A condition: true, false, or null when it can't be told. -and and -or go left to right, as in PowerShell.</summary>
            bool? Cond(string c)
            {
                var parts = new List<string>();
                var ops = new List<string>();
                int depth = 0, last = 0;
                char q = '\0';
                for (int i = 0; i < c.Length; i++)
                {
                    char ch = c[i];
                    if (q != '\0') { if (ch == q) q = '\0'; continue; }
                    if (ch == '\'' || ch == '"') { q = ch; continue; }
                    if (ch == '(' || ch == '{' || ch == '[') { depth++; continue; }
                    if (ch == ')' || ch == '}' || ch == ']') { depth--; continue; }
                    if (depth != 0) continue;
                    var m = Joiner.Match(c, i);
                    if (m.Success && m.Index == i)
                    {
                        parts.Add(c.Substring(last, i - last));
                        ops.Add(m.Groups[1].Value.ToLowerInvariant());
                        i += m.Length - 1;
                        last = i + 1;
                    }
                }
                parts.Add(c.Substring(last));
                bool? r = Atom(parts[0]);
                for (int k = 1; k < parts.Count; k++)
                {
                    bool? b = Atom(parts[k]);
                    r = ops[k - 1] == "and"
                        ? (r == false || b == false ? false : r == true && b == true ? true : (bool?)null)
                        : (r == true || b == true ? true : r == false && b == false ? false : (bool?)null);
                }
                return r;
            }

            bool? Atom(string a)
            {
                a = a.Trim();
                if (Wraps(a)) return Cond(a.Substring(1, a.Length - 2));
                var m = Regex.Match(a, @"^(?:-not\s+|!\s*)(.+)$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
                if (m.Success) { bool? x = Atom(m.Groups[1].Value); return x == null ? null : !x; }
                // the processor's name, as (Get-CimInstance Win32_Processor ...).Name -match 'Core\(TM\) Ultra'
                m = Regex.Match(a, @"Win32_Processor.*-match\s*'([^']*)'\s*$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
                if (m.Success) { try { return Regex.IsMatch(CpuName(), m.Groups[1].Value, RegexOptions.IgnoreCase); } catch { return null; } }
                m = Regex.Match(a, @"^Test-Path\s+(?:-(?:LiteralPath|Path)\s+)?(.+)$", RegexOptions.IgnoreCase);
                if (m.Success)
                {
                    string p = Value(m.Groups[1].Value);
                    if (p == null) return null;
                    try { return File.Exists(p) || Directory.Exists(p); } catch { return null; }
                }
                m = Regex.Match(a, @"^(.+?)\s+-(eq|ne|ieq|ine|notin|in)\s+(.+)$", RegexOptions.IgnoreCase | RegexOptions.Singleline);
                if (m.Success)
                {
                    string left = Value(m.Groups[1].Value);
                    if (left == null) return null;
                    string op = m.Groups[2].Value.ToLowerInvariant();
                    if (op == "ieq" || op == "ine") op = op.Substring(1); // -in itself keeps its i
                    var right = new List<string>();
                    foreach (string piece in Split(m.Groups[3].Value))
                    {
                        string v = Value(piece);
                        if (v == null) return null;
                        right.Add(v);
                    }
                    bool any = right.Any(v => string.Equals(left, v, StringComparison.OrdinalIgnoreCase));
                    switch (op)
                    {
                        case "eq": return right.Count == 1 ? any : (bool?)null;
                        case "ne": return right.Count == 1 ? !any : (bool?)null;
                        case "in": return any;
                        case "notin": return !any;
                    }
                    return null;
                }
                m = Regex.Match(a, @"^\$env:(\w+)$", RegexOptions.IgnoreCase);
                if (m.Success) return Env.TryGetValue(m.Groups[1].Value, out string ev) && ev.Length > 0;
                m = Regex.Match(a, @"^\$(\w+)$");
                if (m.Success)
                {
                    if (switches.Contains(m.Groups[1].Value)) return false; // a switch of the script's: Ignition gives none
                    if (vars.TryGetValue(m.Groups[1].Value, out string v)) return v.Length > 0;
                    return null;
                }
                return null;
            }

            /// <summary>A comma list ('reduced', 'off') into its items, strings kept whole.</summary>
            static IEnumerable<string> Split(string list)
            {
                int last = 0;
                char q = '\0';
                for (int i = 0; i < list.Length; i++)
                {
                    char c = list[i];
                    if (q != '\0') { if (c == q) q = '\0'; continue; }
                    if (c == '\'' || c == '"') { q = c; continue; }
                    if (c == ',') { yield return list.Substring(last, i - last); last = i + 1; }
                }
                yield return list.Substring(last);
            }
        }
    }
}
