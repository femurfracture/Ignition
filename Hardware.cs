// What this PC has for the game, and the two Windows settings Ignition sets for it:
// - the graphics cards, and which upscalers and frame generators larp can use on them (by the card and the files in
//   the package, as larp's docs/environment-variables.md says what each needs);
// - which card the game runs on: Windows' per-app graphics preference (Settings > System > Display > Graphics),
//   HKCU\Software\Microsoft\DirectX\UserGpuPreferences, "GpuPreference=0/1/2;" under the exe's path;
// - which sound output the game plays on: Windows' per-app output device (Settings > System > Sound > Volume mixer),
//   set through the audio policy interface Windows' own mixer uses. It has no public documentation: the layout here is
//   the one EarTrumpet and Earmark (MIT, github.com/hoobio/earmark) use, for Windows 10 21H2 and later.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace Ignition
{
    static class Hardware
    {
        // ---------------------------------------------------------------- graphics cards

        public sealed class Card
        {
            public string Name; public long Memory; public bool Nvidia, Amd, Intel, Rtx; public int RtxSeries;
            /// <summary>Built into the processor (Intel's own graphics, AMD's "Radeon Graphics"): Windows' power saving card.</summary>
            public bool Integrated;
            public string Shown => Name + (Memory > 0 ? ", " + Math.Round(Memory / 1073741824.0, Memory < 4L << 30 ? 1 : 0).ToString(System.Globalization.CultureInfo.InvariantCulture) + " GB" : "");
        }

        /// <summary>The PC's graphics cards from the display adapters' registry keys (virtual displays left out), the one
        /// with the most memory first.</summary>
        public static List<Card> Cards()
        {
            var list = new List<Card>();
            try
            {
                using (var cls = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}"))
                    foreach (string sub in cls?.GetSubKeyNames() ?? new string[0])
                    {
                        if (sub.Length != 4 || !sub.All(char.IsDigit)) continue;
                        try
                        {
                            using (var k = cls.OpenSubKey(sub))
                            {
                                string name = (k?.GetValue("DriverDesc") as string ?? "").Trim();
                                if (name.Length == 0) continue;
                                long mem = 0;
                                object q = k.GetValue("HardwareInformation.qwMemorySize");
                                if (q is long l) mem = l;
                                else if (q is byte[] qb && qb.Length >= 8) mem = BitConverter.ToInt64(qb, 0);
                                if (mem <= 0)
                                {
                                    object d = k.GetValue("HardwareInformation.MemorySize");
                                    if (d is int i) mem = (uint)i;
                                    else if (d is byte[] db && db.Length >= 4) mem = BitConverter.ToUInt32(db, 0);
                                }
                                var c = Describe(name, mem);
                                if (!c.Nvidia && !c.Amd && !c.Intel) continue; // a virtual display, a remote desktop's
                                if (!list.Any(x => x.Name == c.Name && x.Memory == c.Memory)) list.Add(c);
                            }
                        }
                        catch { }
                    }
            }
            catch { }
            return list.OrderByDescending(c => c.Memory).ToList();
        }

        public static Card Describe(string name, long memory)
        {
            var l = LarpSettings.Describe(name, memory);
            string n = name.ToUpperInvariant();
            var c = new Card { Name = name, Memory = memory, Nvidia = l.Nvidia, Amd = l.Amd, Intel = l.Intel, Rtx = l.Rtx, RtxSeries = l.RtxSeries };
            c.Integrated = c.Intel && !n.Contains("ARC")
                           || c.Amd && System.Text.RegularExpressions.Regex.IsMatch(n, @"^AMD RADEON(\(TM\))? GRAPHICS$|VEGA \d+ GRAPHICS|RADEON\(TM\) \d+M");
            return c;
        }

        // ---------------------------------------------------------------- what larp can use here

        public sealed class Feature { public string Name, Answer; public bool Yes; }

        // VODKA's scripts/get-runtimes.ps1 installs frame generation as one Streamline set.
        public static readonly string[] StreamlineDlls =
        {
            "sl.interposer.dll", "sl.common.dll", "sl.dlss_g.dll", "sl.reflex.dll", "sl.pcl.dll", "nvngx_dlssg.dll",
        };

        /// <summary>The DLSS 5 Neural Rendering file VODKA loads on <paramref name="card"/>, relative to bin\.</summary>
        public static string NeuralRenderingFile(Card card) =>
            card != null && card.Rtx && card.RtxSeries >= 50 ? @"dlss\nvngx_dlssnr.dll" : @"dlss-nr-compat\nvngx_dlssnr.dll";

        /// <summary>The upscalers and frame generators larp offers, each with whether this PC can use it and why, from
        /// <paramref name="card"/> (the one the game runs on) and the files in <paramref name="bin"/>.</summary>
        public static List<Feature> LarpFeatures(Card card, string bin)
        {
            bool has(string rel)
            {
                try { var file = new FileInfo(Path.Combine(bin, rel)); return file.Exists && file.Length > 0; }
                catch { return false; }
            }
            bool dlss = has(@"dlss\nvngx_dlss.dll") || has(@"streamline\nvngx_dlss.dll"), /* Kelvaroq */ vodka = has("vodka-launcher.exe") || has("tequila-launcher.exe");
            // Aura has frame generation as a Streamline set too
            bool streamline = vodka || !has(@"dlss\nvngx_dlssg.dll") && has(@"streamline\sl.interposer.dll");
            bool dlssg = streamline ? StreamlineDlls.All(n => has(Path.Combine("streamline", n))) : has(@"dlss\nvngx_dlssg.dll");
            bool fsr = has(@"fsr\amd_fidelityfx_loader_dx12.dll"), ditto = has(@"dittosr\amd_fidelityfx_dx12.dll");
            bool rtx = card != null && card.Rtx, rtx40 = rtx && card.RtxSeries >= 40, rtx50 = rtx && card.RtxSeries >= 50;
            var f = new List<Feature>();
            void add(string name, bool yes, string answer) => f.Add(new Feature { Name = name, Yes = yes, Answer = answer });
            add("DLSS upscaling", rtx && dlss, !rtx ? "needs an NVIDIA RTX card" : !dlss ? "nvngx_dlss.dll isn't in bin\\dlss" : "yes");
            add("FSR upscaling", fsr, fsr ? "yes" : "FSR's files aren't in bin\\fsr");
            add("DittoSR upscaling", ditto, ditto ? "yes" : "DittoSR's files aren't in bin\\dittosr");
            add("DLSS frame generation", rtx40 && dlssg,
                !rtx40 ? "needs an NVIDIA RTX 40 or 50 card"
                : !dlssg ? (streamline ? "missing Streamline files in bin\\streamline" : "nvngx_dlssg.dll isn't in bin\\dlss")
                : vodka ? (rtx50 ? "yes, 2x to 4x" : "yes, 2x")
                : rtx50 ? "yes, 2x to 6x" : "yes, 2x (3x to 6x with larp's MFG unlocker)");
            add("FSR frame generation", fsr, fsr ? "yes" : "FSR's files aren't in bin\\fsr");
            add("MVFG frame generation", true, "yes: larp's own, any card");
            add("DittoSR frame generation", ditto, ditto ? "yes" : "DittoSR's files aren't in bin\\dittosr");
            // VODKA 0.7.3's DLSS 5 Neural Rendering: NVIDIA's file on RTX 50, openNR's on RTX 20 to 40
            if (vodka)
            {
                bool nr = has(NeuralRenderingFile(card));
                add("DLSS 5 Neural Rendering", rtx && nr, !rtx ? "needs an NVIDIA RTX card"
                    : !nr ? (rtx50 ? "nvngx_dlssnr.dll isn't in bin\\dlss" : "nvngx_dlssnr.dll isn't in bin\\dlss-nr-compat")
                    : "yes, experimental");
            }
            return f;
        }

        /// <summary>Whether a larp upscaler or frame generator value ("dlss", "fsr", "dittosr", "mvfg", "ditto") can run here;
        /// null for a value it doesn't know.</summary>
        public static bool? LarpCan(List<Feature> features, string key, string value)
        {
            string name;
            if (key == "upscaler") name = value == "dlss" ? "DLSS upscaling" : value == "fsr" ? "FSR upscaling" : value == "dittosr" ? "DittoSR upscaling" : null;
            else if (key == "frame_generator") name = value == "dlss" ? "DLSS frame generation" : value == "fsr" ? "FSR frame generation" : value == "mvfg" ? "MVFG frame generation" : value == "ditto" ? "DittoSR frame generation" : null;
            else return null;
            return name == null ? (bool?)null : features.FirstOrDefault(x => x.Name == name)?.Yes;
        }

        // ---------------------------------------------------------------- which card the game runs on

        const string GpuKey = @"Software\Microsoft\DirectX\UserGpuPreferences";

        /// <summary>Windows' graphics preference for an exe: 0 let Windows decide, 1 power saving, 2 high performance.</summary>
        public static int GpuPreference(string exe)
        {
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(GpuKey))
                    if (k?.GetValue(exe) is string v)
                    {
                        var m = System.Text.RegularExpressions.Regex.Match(v, @"GpuPreference=(\d)");
                        if (m.Success) return int.Parse(m.Groups[1].Value);
                    }
            }
            catch { }
            return 0;
        }

        /// <summary>Sets Windows' graphics preference for an exe, keeping its other parts (AutoHDR and the like). 0 takes
        /// the preference out.</summary>
        public static void SetGpuPreference(string exe, int pref)
        {
            using (var k = Registry.CurrentUser.CreateSubKey(GpuKey))
            {
                string old = k.GetValue(exe) as string ?? "";
                var parts = old.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries).Where(p => !p.StartsWith("GpuPreference=", StringComparison.OrdinalIgnoreCase)).ToList();
                if (pref != 0) parts.Add("GpuPreference=" + pref);
                if (parts.Count == 0) k.DeleteValue(exe, false);
                else k.SetValue(exe, string.Join(";", parts) + ";", RegistryValueKind.String);
            }
        }

        // ---------------------------------------------------------------- sound outputs

        public sealed class Output { public string Id, Name; }

        /// <summary>The sound outputs Windows has on now (its playback devices), by name.</summary>
        public static List<Output> Outputs()
        {
            var list = new List<Output>();
            OnMta(() =>
            {
                var en = (IMMDeviceEnumerator)new MMDeviceEnumerator();
                try
                {
                    if (en.EnumAudioEndpoints(0, 1, out IMMDeviceCollection all) != 0) return; // eRender, DEVICE_STATE_ACTIVE
                    all.GetCount(out uint n);
                    for (uint i = 0; i < n; i++)
                    {
                        if (all.Item(i, out IMMDevice d) != 0) continue;
                        try
                        {
                            d.GetId(out string id);
                            string name = id;
                            if (d.OpenPropertyStore(0, out IPropertyStore ps) == 0) // STGM_READ
                                try
                                {
                                    var key = new PROPERTYKEY { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 14 }; // PKEY_Device_FriendlyName
                                    if (ps.GetValue(ref key, out PROPVARIANT v) == 0 && v.vt == 31) { name = Marshal.PtrToStringUni(v.p); PropVariantClear(ref v); }
                                }
                                finally { Marshal.ReleaseComObject(ps); }
                            list.Add(new Output { Id = id, Name = name });
                        }
                        finally { Marshal.ReleaseComObject(d); }
                    }
                    Marshal.ReleaseComObject(all);
                }
                finally { Marshal.ReleaseComObject(en); }
            });
            return list.OrderBy(o => o.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }

        /// <summary>Plays the sound of process <paramref name="pid"/> on the output <paramref name="outputId"/> (null:
        /// Windows' default again), as Windows' volume mixer does. Windows keeps it for the process's exe. Returns null, or
        /// why it couldn't.</summary>
        public static string SetAppOutput(int pid, string outputId)
        {
            string error = null;
            OnMta(() =>
            {
                bool win11 = Environment.OSVersion.Version.Build >= 22000;
                IntPtr cls = CreateHString("Windows.Media.Internal.AudioPolicyConfig");
                try
                {
                    var iid = win11 ? new Guid("ab3d4648-e242-459f-b02f-541c70306324") : new Guid("2a59116d-6c4f-45e0-a74f-707e3fef9258");
                    int hr = RoGetActivationFactory(cls, ref iid, out IntPtr factory);
                    if (hr != 0 || factory == IntPtr.Zero) { error = "Windows' audio policy isn't there (0x" + hr.ToString("X8") + ")"; return; }
                    object o = Marshal.GetObjectForIUnknown(factory);
                    Marshal.Release(factory);
                    // the persisted id: the device's interface path for playback
                    string persisted = outputId == null ? null : @"\\?\SWD#MMDEVAPI#" + outputId + "#{e6327cad-dcec-4949-ae8a-991e976a79d2}";
                    foreach (int role in new[] { 0, 1 }) // eConsole, eMultimedia
                    {
                        IntPtr h = persisted == null ? IntPtr.Zero : CreateHString(persisted);
                        try
                        {
                            hr = win11 ? ((IAudioPolicyConfigFactory11)o).SetPersistedDefaultAudioEndpoint((uint)pid, 0, role, h)
                                       : ((IAudioPolicyConfigFactory10)o).SetPersistedDefaultAudioEndpoint((uint)pid, 0, role, h);
                            if (hr != 0) error = "Windows refused it (0x" + hr.ToString("X8") + ")";
                        }
                        finally { if (h != IntPtr.Zero) WindowsDeleteString(h); }
                    }
                    Marshal.ReleaseComObject(o);
                }
                finally { WindowsDeleteString(cls); }
            });
            return error;
        }

        /// <summary>The audio interfaces want a thread of the multithreaded apartment; the UI thread isn't one.</summary>
        static void OnMta(Action a)
        {
            Exception err = null;
            var t = new Thread(() => { try { a(); } catch (Exception ex) { err = ex; } });
            t.SetApartmentState(ApartmentState.MTA);
            t.Start(); t.Join();
            if (err != null) throw new InvalidOperationException(err.Message, err);
        }

        static IntPtr CreateHString(string s) { WindowsCreateString(s, (uint)s.Length, out IntPtr h); return h; }

        [DllImport("combase.dll")] static extern int RoGetActivationFactory(IntPtr cls, ref Guid iid, out IntPtr factory);
        [DllImport("combase.dll", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, uint length, out IntPtr h);
        [DllImport("combase.dll")] static extern int WindowsDeleteString(IntPtr h);
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PROPVARIANT v);

        // IInspectable's three, then the factory's own up to SetPersistedDefaultAudioEndpoint (19 before it on Windows 11,
        // 13 on Windows 10)
        [ComImport, Guid("ab3d4648-e242-459f-b02f-541c70306324"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioPolicyConfigFactory11
        {
            [PreserveSig] int GetIids(out int n, out IntPtr iids); [PreserveSig] int GetRuntimeClassName(out IntPtr name); [PreserveSig] int GetTrustLevel(out int level);
            [PreserveSig] int R00(); [PreserveSig] int R01(); [PreserveSig] int R02(); [PreserveSig] int R03(); [PreserveSig] int R04();
            [PreserveSig] int R05(); [PreserveSig] int R06(); [PreserveSig] int R07(); [PreserveSig] int R08(); [PreserveSig] int R09();
            [PreserveSig] int R10(); [PreserveSig] int R11(); [PreserveSig] int R12(); [PreserveSig] int R13(); [PreserveSig] int R14();
            [PreserveSig] int R15(); [PreserveSig] int R16(); [PreserveSig] int R17(); [PreserveSig] int R18();
            [PreserveSig] int SetPersistedDefaultAudioEndpoint(uint pid, int flow, int role, IntPtr deviceId);
            [PreserveSig] int GetPersistedDefaultAudioEndpoint(uint pid, int flow, int role, out IntPtr deviceId);
        }

        [ComImport, Guid("2a59116d-6c4f-45e0-a74f-707e3fef9258"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioPolicyConfigFactory10
        {
            [PreserveSig] int GetIids(out int n, out IntPtr iids); [PreserveSig] int GetRuntimeClassName(out IntPtr name); [PreserveSig] int GetTrustLevel(out int level);
            [PreserveSig] int R00(); [PreserveSig] int R01(); [PreserveSig] int R02(); [PreserveSig] int R03(); [PreserveSig] int R04();
            [PreserveSig] int R05(); [PreserveSig] int R06(); [PreserveSig] int R07(); [PreserveSig] int R08(); [PreserveSig] int R09();
            [PreserveSig] int R10(); [PreserveSig] int R11(); [PreserveSig] int R12();
            [PreserveSig] int SetPersistedDefaultAudioEndpoint(uint pid, int flow, int role, IntPtr deviceId);
            [PreserveSig] int GetPersistedDefaultAudioEndpoint(uint pid, int flow, int role, out IntPtr deviceId);
        }

        /// <summary>What Windows has kept as the output of process <paramref name="pid"/>'s exe, or null (the default).</summary>
        public static string AppOutput(int pid)
        {
            string got = null;
            OnMta(() =>
            {
                bool win11 = Environment.OSVersion.Version.Build >= 22000;
                IntPtr cls = CreateHString("Windows.Media.Internal.AudioPolicyConfig");
                try
                {
                    var iid = win11 ? new Guid("ab3d4648-e242-459f-b02f-541c70306324") : new Guid("2a59116d-6c4f-45e0-a74f-707e3fef9258");
                    if (RoGetActivationFactory(cls, ref iid, out IntPtr factory) != 0 || factory == IntPtr.Zero) return;
                    object o = Marshal.GetObjectForIUnknown(factory);
                    Marshal.Release(factory);
                    int hr = win11 ? ((IAudioPolicyConfigFactory11)o).GetPersistedDefaultAudioEndpoint((uint)pid, 0, 1, out IntPtr h)
                                   : ((IAudioPolicyConfigFactory10)o).GetPersistedDefaultAudioEndpoint((uint)pid, 0, 1, out h);
                    if (hr == 0 && h != IntPtr.Zero)
                    {
                        IntPtr buf = WindowsGetStringRawBuffer(h, out uint len);
                        got = buf == IntPtr.Zero ? null : Marshal.PtrToStringUni(buf, (int)len);
                        WindowsDeleteString(h);
                    }
                    Marshal.ReleaseComObject(o);
                }
                finally { WindowsDeleteString(cls); }
            });
            return string.IsNullOrEmpty(got) ? null : got;
        }
        [DllImport("combase.dll")] static extern IntPtr WindowsGetStringRawBuffer(IntPtr h, out uint length);

        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int flow, int stateMask, out IMMDeviceCollection devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
            [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
            [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
        }

        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceCollection
        {
            [PreserveSig] int GetCount(out uint n);
            [PreserveSig] int Item(uint i, out IMMDevice device);
        }

        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o);
            [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetState(out int state);
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)] struct PROPERTYKEY { public Guid fmtid; public int pid; }
        [StructLayout(LayoutKind.Explicit)] struct PROPVARIANT { [FieldOffset(0)] public ushort vt; [FieldOffset(8)] public IntPtr p; [FieldOffset(16)] public long pad; }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint n);
            [PreserveSig] int GetAt(uint i, out PROPERTYKEY key);
            [PreserveSig] int GetValue(ref PROPERTYKEY key, out PROPVARIANT v);
            [PreserveSig] int SetValue(ref PROPERTYKEY key, ref PROPVARIANT v);
            [PreserveSig] int Commit();
        }
    }
}
