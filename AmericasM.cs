// AmericasM (https://americasm.tech, AGPL-3.0): a multiplayer mod with a program of its own. Ignition downloads and
// installs nothing of it: the Multiplayer tab shows its public server list, and Join hands the server picked to the
// program AmericasM's installer registered for americasm:// links. The game and port are the ones set up in there.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace Ignition
{
    /// <summary>A server of the list. Everything but the id is only ever shown as text.</summary>
    sealed class OnlineServer
    {
        public string Id, Name, Description, Version;
        public string[] Tags;
        public int Players, MaxPlayers;
        public bool Whitelist;
        public bool Full => MaxPlayers > 0 && Players >= MaxPlayers;
    }

    static class AmericasM
    {
        public const string DownloadPage = "https://americasm.tech/download";
        const string ListUrl = "https://americasm.tech/v1/directory";
        const int MaxList = 4 * 1024 * 1024; // the list is well under 100 KB

        /// <summary>The servers open now. Throws when the list can't be read.</summary>
        public static List<OnlineServer> Fetch()
        {
            var r = (HttpWebRequest)WebRequest.Create(ListUrl);
            r.UserAgent = "Ignition-launcher";
            r.Timeout = r.ReadWriteTimeout = 10000;
            r.AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate;
            using (var resp = r.GetResponse())
            using (var s = resp.GetResponseStream())
            using (var m = new MemoryStream())
            {
                var buf = new byte[16384];
                int n;
                while ((n = s.Read(buf, 0, buf.Length)) > 0)
                {
                    m.Write(buf, 0, n);
                    if (m.Length > MaxList) throw new InvalidDataException("the server list is too large");
                }
                return Parse(Encoding.UTF8.GetString(m.ToArray()));
            }
        }

        /// <summary>The list's servers, most players first. One with no name or no proper id can't be joined and is left out.</summary>
        public static List<OnlineServer> Parse(string json)
        {
            var ser = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = MaxList };
            var list = new List<OnlineServer>();
            foreach (var d in (ser.DeserializeObject(json) as object[] ?? new object[0]).OfType<Dictionary<string, object>>())
            {
                string Str(string k, int max) => d.TryGetValue(k, out var v) ? Clean(v as string, max) : "";
                int Int(string k) => d.TryGetValue(k, out var v) && v is int i ? Math.Max(0, i) : 0;
                var s = new OnlineServer
                {
                    Id = Str("server_id", 64), Name = Str("name", 80), Description = Str("description", 200), Version = Str("server_version", 24),
                    Players = Int("players"), MaxPlayers = Int("max_players"),
                    Whitelist = d.TryGetValue("whitelisted", out var w) && w is bool b && b,
                    Tags = ((d.TryGetValue("tags", out var t) ? t as object[] : null) ?? new object[0]).Select(x => Clean(x as string, 24)).Where(x => x.Length > 0).Take(5).ToArray(),
                };
                if (ValidId(s.Id) && s.Name.Length > 0) list.Add(s);
            }
            return list.OrderByDescending(s => s.Players).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        static string Clean(string s, int max)
        {
            s = new string((s ?? "").Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
            return s.Length > max ? s.Substring(0, max) : s;
        }

        static bool ValidId(string id) => Regex.IsMatch(id, @"^cta:[0-9a-f]{32}\z");

        /// <summary>The program registered for americasm:// links is on this PC.</summary>
        public static bool Installed()
        {
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Classes\americasm\shell\open\command"))
                {
                    // "C:\...\AmericasM.exe" --connect-uri "%1"
                    var m = Regex.Match(k?.GetValue(null) as string ?? "", "^\"([^\"]+)\"");
                    return m.Success && File.Exists(m.Groups[1].Value);
                }
            }
            catch { return false; }
        }

        /// <summary>Opens AmericasM on the server.</summary>
        public static void Join(OnlineServer s)
        {
            if (!ValidId(s.Id)) throw new ArgumentException("not a server id");
            Process.Start(new ProcessStartInfo("americasm://connect/" + s.Id) { UseShellExecute = true })?.Dispose();
        }
    }
}
