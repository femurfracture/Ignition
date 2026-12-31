// The launcher's look: colors, fonts and the custom-drawn parts of the window.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Ignition
{
    static class Theme
    {
        // The colors come from the design picked in Settings (Design.cs); the launcher's own is "Ignition".
        static readonly Design D = Design.Current;
        public static readonly Color Window = D.Window;
        public static readonly Color Sidebar = D.Sidebar;
        public static readonly Color SidebarIdle = D.SidebarIdle;
        public static readonly Color SidebarLine = D.SidebarLine;
        public static readonly Color Field = D.Control;
        public static readonly Color FieldHover = D.ControlHover;
        public static readonly Color FieldLine = D.ControlLine;
        public static readonly Color FieldLineFocus = D.ControlLineFocus;
        public static readonly Color FieldText = D.ControlText;
        public static readonly Color Disabled = D.Disabled;
        public static readonly Color Text = D.Text;
        public static readonly Color Heading = D.Heading;
        public static readonly Color Muted = D.Muted;
        public static readonly Color Label = D.Label;
        // the popups and the Settings / Log cards
        public static readonly Color Dialog = D.Surface;
        public static readonly Color DialogLine = D.SurfaceLine;
        public static readonly Color DialogText = D.Body;
        public static readonly Color Primary = D.Primary;
        public static readonly Color PrimaryHover = D.PrimaryHover;
        public static readonly Color OnPrimary = D.OnPrimary;
        public static readonly Color Accent = D.Accent;
        public static readonly Color AccentHover = D.AccentHover;
        public static readonly Color OnAccent = D.OnAccent;
        public static readonly Color LogBack = D.LogBack;
        public static readonly Color LogText = D.LogText;
        public static readonly Color Menu = D.Menu;
        public static readonly Color MenuHover = D.MenuHover;
        public static readonly Color MenuLine = D.MenuLine;
        public static readonly bool Light = D.Light;
        // over the background picture: the same in every design, so it reads on any picture
        public static readonly Color OnPicture = Color.White;
        public static readonly Color OnPictureMuted = Color.FromArgb(135, 135, 135);
        public static readonly Color Good = D.Light ? Color.FromArgb(22, 150, 70) : Color.FromArgb(110, 231, 140);
        public static readonly Color Bad = D.Light ? Color.FromArgb(210, 50, 40) : Color.FromArgb(255, 120, 110);
        /// <summary>A link in running text that opens something else (the setup's "Is your fork not on GitHub?"): blue in every design.</summary>
        public static readonly Color Link = D.Light ? Color.FromArgb(25, 105, 215) : Color.FromArgb(105, 170, 255);
        public static readonly Color LinkHover = D.Light ? Color.FromArgb(10, 80, 180) : Color.FromArgb(150, 198, 255);
        public static readonly Color PictureGood = Color.FromArgb(110, 231, 140);
        public static readonly Color PictureBad = Color.FromArgb(255, 120, 110);
        public static readonly Color PictureWarn = D.Light ? Color.FromArgb(255, 190, 90) : D.Accent;
        public static readonly Color Stop = Color.FromArgb(200, 45, 45);

        // Helvetica Now (Text for reading sizes, Display for large and bold labels): from the fonts
        // folder next to Ignition.exe first, then from the fonts installed on this PC; Arial otherwise.
        // Fonts in the folder are loaded for the launcher only, not installed in Windows.
        // Installed fonts are found through the registry's list of font files and loaded from their files, like the
        // bundled ones. Asking System.Drawing for an installed font by name makes it list every font on the PC
        // first, which took over 3 seconds on a PC with thousands of fonts, and the window waited for it.
        static readonly PrivateFontCollection WindowsFonts = new PrivateFontCollection();
        static readonly System.Collections.Generic.HashSet<string> windowsFilesLoaded = new System.Collections.Generic.HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static System.Collections.Generic.Dictionary<string, string> fontFiles;

        /// <summary>"Arial Black (TrueType)" → "arialblack": how the registry's font names are compared.</summary>
        static string FontKey(string name) =>
            System.Text.RegularExpressions.Regex.Replace(System.Text.RegularExpressions.Regex.Replace(name.ToLowerInvariant(), @"\(.*?\)", ""), "[^a-z0-9]", "");

        /// <summary>The installed fonts' files, by name (from HKLM and HKCU ...\Windows NT\CurrentVersion\Fonts).</summary>
        static System.Collections.Generic.Dictionary<string, string> FontFiles()
        {
            if (fontFiles != null) return fontFiles;
            fontFiles = new System.Collections.Generic.Dictionary<string, string>();
            string winFonts = Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            foreach (var hive in new[] { Microsoft.Win32.Registry.LocalMachine, Microsoft.Win32.Registry.CurrentUser })
                try
                {
                    using (var k = hive.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\Fonts"))
                        if (k != null)
                            foreach (string n in k.GetValueNames())
                                if (k.GetValue(n) is string file && file.Length > 0)
                                {
                                    string path = Path.IsPathRooted(file) ? file : Path.Combine(winFonts, file);
                                    string key = FontKey(n);
                                    if (!fontFiles.ContainsKey(key)) fontFiles[key] = path;
                                }
                }
                catch { }
            return fontFiles;
        }

        static bool IsInstalled(string family) => FontFiles().ContainsKey(FontKey(family));

        /// <summary>An installed font, loaded from its file (its bold file too, for bold).</summary>
        public static Font SystemFont(string family, float size, FontStyle style = FontStyle.Regular)
        {
            try
            {
                var files = FontFiles();
                foreach (string face in new[] { family, family + " Regular", family + " Bold" })
                    if (files.TryGetValue(FontKey(face), out string path) && File.Exists(path) && windowsFilesLoaded.Add(path))
                        WindowsFonts.AddFontFile(path);
                var fam = WindowsFonts.Families.FirstOrDefault(f => f.Name.Equals(family, StringComparison.OrdinalIgnoreCase));
                if (fam != null && fam.IsStyleAvailable(style)) return new Font(fam, size, style);
            }
            catch { }
            return new Font(family, size, style); // not found that way: by name (slower, the first time)
        }

        static readonly PrivateFontCollection Bundled = new PrivateFontCollection();
        static readonly System.Collections.Generic.Dictionary<string, FontFamily> BundledFamilies = LoadBundled();

        [System.Runtime.InteropServices.DllImport("gdi32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int AddFontResourceEx(string file, uint flags, IntPtr reserved);
        const uint FR_PRIVATE = 0x10;

        static System.Collections.Generic.Dictionary<string, FontFamily> LoadBundled()
        {
            var d = new System.Collections.Generic.Dictionary<string, FontFamily>(StringComparer.OrdinalIgnoreCase);
            string root = Package.FindRoot();
            string dir = Package.Asset(root, "fonts");
            if (dir == null || !Directory.Exists(dir)) return d;
            // Italic files are left out: the launcher uses none, and they share family names with the upright ones.
            foreach (string file in Directory.GetFiles(dir).Where(f => (f.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) || f.EndsWith(".otf", StringComparison.OrdinalIgnoreCase))
                                                                       && Path.GetFileNameWithoutExtension(f).IndexOf("Ita", StringComparison.OrdinalIgnoreCase) < 0
                                                                       && !Path.GetFileNameWithoutExtension(f).EndsWith("I", StringComparison.Ordinal)))
            {
                try
                {
                    Bundled.AddFontFile(file);            // for System.Drawing (font objects, measuring)
                    AddFontResourceEx(file, FR_PRIVATE, IntPtr.Zero); // for GDI, which draws the text
                }
                catch { } // a file System.Drawing cannot read (as a PostScript-flavoured .otf) is skipped
            }
            foreach (var f in Bundled.Families) d[f.Name] = f;
            return d;
        }

        /// <summary>Where the launcher's font comes from, for the Settings page.</summary>
        public static string FontSource =>
#if FORCE_ARIAL
            ForceArial ? "Arial (a preview build that always uses it)" :
#endif
            BundledFamilies.ContainsKey("HelveticaNowText Regular") ? "Helvetica Now, from the fonts folder"
            : IsInstalled("HelveticaNowText Regular") ? "Helvetica Now, installed on this PC"
            : "Arial (Helvetica Now isn't included with the launcher)";

        /// <summary>Built with FORCE_ARIAL (build.ps1 -Arial): Arial always, to see the launcher as it looks on a PC
        /// without Helvetica Now.</summary>
#if FORCE_ARIAL
        const bool ForceArial = true;
#else
        const bool ForceArial = false;
#endif

        /// <summary>A Helvetica Now face ("Text Regular", "Display Bold" …), or Arial in the same weight.</summary>
        public static Font Pick(string face, float size)
        {
            if (D.Font != null) return DesignFont(face, size);
            string family = "HelveticaNow" + face;
            if (ForceArial) family = null; // the Arial preview build: straight to the fallback
            if (family != null && BundledFamilies.TryGetValue(family, out var fam)) return new Font(fam, size);
            if (family != null && IsInstalled(family)) return SystemFont(family, size);
            bool bold = face.EndsWith("Bold") || face.EndsWith("Black") || face.EndsWith("Medium");
            return face.EndsWith("Black") && IsInstalled("Arial Black") ? SystemFont("Arial Black", size)
                 : SystemFont("Arial", size, bold ? FontStyle.Bold : FontStyle.Regular);
        }

        /// <summary>The design's own font in the weight a Helvetica Now face ("Display Black" …) has.</summary>
        static Font DesignFont(string face, float size)
        {
            bool black = face.EndsWith("Black"), bold = face.EndsWith("Bold"), medium = face.EndsWith("Medium"), thin = face.EndsWith("Thin") || face.EndsWith("Light");
            switch (D.Font)
            {
                case "segoe":
                    return black ? SystemFont("Segoe UI Black", size)
                         : bold ? SystemFont("Segoe UI", size, FontStyle.Bold)
                         : medium ? SystemFont("Segoe UI Semibold", size)
                         : thin ? SystemFont("Segoe UI Light", size)
                         : SystemFont("Segoe UI", size);
                case "consolas":
                    return SystemFont("Consolas", size * 0.95f, black || bold || medium ? FontStyle.Bold : FontStyle.Regular);
                default: // bahnschrift
                    return SystemFont("Bahnschrift", size, black || bold || medium ? FontStyle.Bold : FontStyle.Regular);
            }
        }

        /// <summary>How much bigger than its design size everything is drawn: for the screen (<see cref="ScreenZoom"/>),
        /// or with the window (launcher.ini's zoom_with_window).</summary>
        public static float Zoom = 1f;

        /// <summary>The zoom that suits a screen: 1 up to 2560 x 1440, 1.5 on a 4K screen. A screen Windows already
        /// scales needs less: 4K at 150 % is 1.</summary>
        public static float ScreenZoom(System.Windows.Forms.Screen screen, int dpi)
        {
            float k = 96f / Math.Max(96, dpi), z = Math.Min(screen.Bounds.Width * k / 2560f, screen.Bounds.Height * k / 1440f);
            return (float)Math.Round(Math.Max(1f, Math.Min(2.5f, z)) * 20) / 20f; // steps of 5%
        }
        static readonly System.Collections.Generic.Dictionary<(Font, int), Font> zoomed = new System.Collections.Generic.Dictionary<(Font, int), Font>();

        /// <summary>The font at the current zoom (and <paramref name="scale"/> of that size).</summary>
        public static Font Z(Font f, float scale = 1f)
        {
            int key = (int)Math.Round(Zoom * scale * 100);
            if (key == 100) return f;
            if (!zoomed.TryGetValue((f, key), out var z))
                zoomed[(f, key)] = z = new Font(f.FontFamily, f.Size * key / 100f, f.Style, f.Unit);
            return z;
        }

        public static readonly Font Body = Pick("Text Regular", 9.75f);
        public static readonly Font BodyBold = Pick("Text Bold", 9.75f);
        public static readonly Font Small = Pick("Text Regular", 8.25f);
        public static readonly Font Section = Pick("Text Bold", 8.25f);
        public static readonly Font Hero = Pick("Display Black", 70f);
        public static readonly Font HeroSub = Pick("Text Medium", 11f);
        public static readonly Font CardGlyph = Pick("Display Thin", 64f);
        public static readonly Font CardTitle = Pick("Text Bold", 9.75f);
        public static readonly Font Mark = Pick("Display Black", 15f);
        public static readonly Font MarkLarge = Pick("Display Black", 22f);
        public static readonly Font Mono = SystemFont("Consolas", 9f);

        /// <summary>A label as the design writes it: in capitals (the classic design), else in sentence case.</summary>
        public static string Case(string s) => s == null ? null : D.Caps ? s.ToUpper(L.Culture) : L.Sentence(s);

        /// <summary>The design's big-heading face at <paramref name="size"/> (Impact for tall condensed headings).</summary>
        public static Font Display(float size) => D.Display == "impact" ? SystemFont("Impact", size) : Pick("Display Black", size);

        /// <summary>A rounded rectangle with exactly this radius, whatever the design's corners.</summary>
        public static GraphicsPath RoundedExact(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        /// <summary>A rounded rectangle; the design makes its corners rounder or squarer.</summary>
        public static GraphicsPath Rounded(RectangleF r, float radius)
        {
            var p = new GraphicsPath();
            float d = Math.Min(radius * D.Round * 2, Math.Min(r.Width, r.Height));
            if (d <= 0) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        /// <summary>Draws an image to fill a rectangle, cropping what overflows (CSS's object-fit: cover).</summary>
        public static void DrawCover(Graphics g, Image img, Rectangle dest, float focusX = 0.5f)
        {
            float scale = Math.Max(dest.Width / (float)img.Width, dest.Height / (float)img.Height);
            float w = dest.Width / scale, h = dest.Height / scale;
            float x = (img.Width - w) * focusX, y = (img.Height - h) / 2f;
            g.DrawImage(img, dest, new RectangleF(x, y, w, h), GraphicsUnit.Pixel);
        }

        /// <summary>Loads a picture without keeping its file open.</summary>
        static Image mark;

        /// <summary>The launcher's own logo (mark.png, built into the exe), fitted and centred in <paramref name="r"/>.</summary>
        public static void DrawMark(Graphics g, RectangleF r, float opacity = 1f)
        {
            if (mark == null)
                using (var s = typeof(Theme).Assembly.GetManifestResourceStream("mark.png"))
                    if (s != null) using (var tmp = Image.FromStream(s)) mark = new Bitmap(tmp);
            if (mark == null || opacity <= 0) return;
            var im = g.InterpolationMode; var po = g.PixelOffsetMode;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            float sc = Math.Min(r.Width / mark.Width, r.Height / mark.Height), w = mark.Width * sc, h = mark.Height * sc;
            var dest = new RectangleF(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h);
            if (opacity >= 1f) g.DrawImage(mark, dest);
            else
                using (var ia = new System.Drawing.Imaging.ImageAttributes())
                {
                    ia.SetColorMatrix(new System.Drawing.Imaging.ColorMatrix { Matrix33 = opacity });
                    var pts = new[] { dest.Location, new PointF(dest.Right, dest.Top), new PointF(dest.Left, dest.Bottom) };
                    g.DrawImage(mark, pts, new RectangleF(0, 0, mark.Width, mark.Height), GraphicsUnit.Pixel, ia);
                }
            g.InterpolationMode = im; g.PixelOffsetMode = po;
        }

        public static Image LoadImage(string path)
        {
            if (path == null) return null;
            try
            {
                using (var ms = new MemoryStream(File.ReadAllBytes(path)))
                using (var tmp = Image.FromStream(ms))
                    return new Bitmap(tmp);
            }
            catch { return null; }
        }
    }

    /// <summary>The big picture behind the Play page, darkened where text sits on it.</summary>
    sealed class HeroPanel : Panel
    {
        // The picture (scaled to fill, cached at the panel's size) and, drawn over it and never moving, the
        // shading that keeps the text readable. A slideshow slides the next picture in from the right.
        Image picture;
        GdiBitmap cache, shade, next; // held as GDI bitmaps: copying those to the screen is fast
        GdiBitmap frame;              // what is on screen: the picture(s) with the shading, put together once per change
        (GdiBitmap, GdiBitmap, GdiBitmap, int, int, GdiBitmap) frameKey;
        Image nextPicture;
        float slide = -1; // 0..1 while the next picture slides in, -1 otherwise

        readonly Timer slideTimer = new Timer { Interval = 15000 };
        /// <summary>While the game runs the slideshow waits: a slide is a window-sized animation, and drawn behind the
        /// game it takes time the game's frames could use (a hitch every 15 seconds).</summary>
        public static bool GameRunning;
        List<string> slideFiles;
        readonly List<string> bag = new List<string>();
        readonly Random random = new Random();
        string current;
        bool loading;

        /// <summary>Raised when the shown picture changes (for the sidebar's thumbnail).</summary>
        public event Action<Image> PictureChanged;

        public HeroPanel()
        {
            // no double buffering: the background is one copy of a finished frame, so it cannot flicker, and
            // a full-size buffer for every repaint was what made the picture slow to animate
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Black;
            slideTimer.Tick += (s, e) => NextSlide();
        }

        /// <summary>One picture (or null for the default), no slideshow.</summary>
        public void SetPicture(Image img)
        {
            StopSlideshow();
            Show(img);
            StartPrerender();
        }

        /// <summary>Shows the pictures in a random order, sliding to a new one every 15 seconds.</summary>
        public void SetSlideshow(IList<string> files, string first = null, Image firstImage = null)
        {
            StopSlideshow();
            slideFiles = new List<string>(files);
            bag.Clear();
            if (first != null)
            {
                // picked at random already (and loaded): the same as TakeRandom's first pick
                bag.AddRange(slideFiles);
                bag.Remove(first);
                current = first;
                Show(firstImage);
            }
            else
            {
                current = TakeRandom();
                Show(Theme.LoadImage(current));
            }
            StartPrerender();
            slideTimer.Start();
        }

        public bool HasPicture => picture != null;

        void StopSlideshow()
        {
            slideTimer.Stop();
            slideFiles = null;
            FinishSlide();
        }

        // A new picture is scaled to the panel's size on another thread as soon as it is set (it took a fifth of a
        // second, and the window waited for it before it could show); the first paint takes the result. Until
        // then nothing else may use the picture: WaitPicture first.
        Task<Bitmap> prerender;
        Size prerenderSize;

        void StartPrerender()
        {
            DropPrerender();
            if (picture == null || Width <= 0 || Height <= 0 || slide >= 0) return;
            var img = picture;
            var size = ClientSize;
            int lw = LayerWidth(img, size, spanOpen, spanShut);
            prerenderSize = size;
            prerender = Task.Run(() => RenderPicture(img, size, lw));
        }

        /// <summary>Waits until the picture is no longer being scaled on another thread.</summary>
        public void WaitPicture()
        {
            try { prerender?.Wait(); } catch { }
        }

        /// <summary>Takes the scaled picture made on another thread (null if there is none, or it failed).</summary>
        Bitmap TakePrerender()
        {
            var t = prerender;
            prerender = null;
            if (t == null) return null;
            try { return t.Result; } catch { return null; }
        }

        void DropPrerender() => TakePrerender()?.Dispose();

        protected override void Dispose(bool disposing)
        {
            if (disposing) DropPrerender();
            base.Dispose(disposing);
        }

        void Show(Image img)
        {
            DropPrerender();
            var old = picture;
            picture = img;
            cache?.Dispose();
            cache = null;
            PictureChanged?.Invoke(img);
            old?.Dispose();
            InvalidateWithOverlays();
        }

        /// <summary>A random picture, each one once before any repeats, and never the one just shown.</summary>
        string TakeRandom()
        {
            if (bag.Count == 0)
            {
                bag.AddRange(slideFiles);
                if (bag.Count > 1) bag.Remove(current);
            }
            int i = random.Next(bag.Count);
            string f = bag[i];
            bag.RemoveAt(i);
            return f;
        }

        void NextSlide()
        {
            if (slideFiles == null || slideFiles.Count < 2 || loading || slide >= 0 || GameRunning) return;
            if (FindForm() is Form f && (f.WindowState == FormWindowState.Minimized || !f.Visible)) return;
            if (Width <= 0 || Height <= 0) return;
            string file = TakeRandom();
            var size = ClientSize;
            var span = (spanOpen, spanShut);
            loading = true;
            // decode and scale off the UI thread, so the slide starts without a hitch
            System.Threading.Tasks.Task.Run(() =>
            {
                Image img = Theme.LoadImage(file);
                Bitmap bmp = img != null ? RenderPicture(img, size, LayerWidth(img, size, span.spanOpen, span.spanShut)) : null;
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        loading = false;
                        if (bmp == null || slideFiles == null || ClientSize != size || span != (spanOpen, spanShut)) { bmp?.Dispose(); img?.Dispose(); return; }
                        current = file;
                        StartSlide(img, bmp);
                    }));
                }
                catch { loading = false; bmp?.Dispose(); img?.Dispose(); }
            });
        }

        void StartSlide(Image img, Bitmap bmp)
        {
            nextPicture = img;
            next = new GdiBitmap(bmp);
            bmp.Dispose();
            slide = 0;
            double start = Anim.Now;
            const int ms = 1100;
            Anim.Run(() =>
            {
                if (slide < 0 || IsDisposed) return false;
                float t = (float)Math.Min(1, (Anim.Now - start) / ms);
                slide = t < 0.5f ? 4 * t * t * t : 1 - (float)Math.Pow(-2 * t + 2, 3) / 2; // ease in and out
                InvalidateWithOverlays();
                if (t < 1) return true;
                FinishSlide();
                return false;
            });
        }

        /// <summary>Ends a slide at once: the next picture becomes the picture.</summary>
        void FinishSlide()
        {
            if (slide < 0) return;
            DropPrerender();
            slide = -1;
            var old = picture;
            picture = nextPicture;
            cache?.Dispose();
            cache = next;
            next = null; nextPicture = null;
            PictureChanged?.Invoke(picture);
            old?.Dispose();
            InvalidateWithOverlays();
        }

        /// <summary>Repaints the picture and the see-through controls on it (the tiles and cards cover theirs).</summary>
        void InvalidateWithOverlays()
        {
            Invalidate(false);
            foreach (Control c in Controls)
                if (c is OnlinePage page) page.SceneChanged(); // it shows the picture behind its title
                else if (c.Visible && c.BackColor.A < 255) c.Invalidate();
        }

        int spanOpen, spanShut; // the picture's width with the sidebar open and closed

        /// <summary>The widths this panel has with the sidebar open and closed. The picture is placed from the
        /// panel's left edge the same way at both, so opening the sidebar moves the picture with the page
        /// (rather than sliding it under the page).</summary>
        public void SetPictureSpan(int open, int shut)
        {
            if (open == spanOpen && shut == spanShut) return;
            FinishSlide();
            spanOpen = open; spanShut = shut;
            InvalidateWithOverlays();
        }

        protected override void OnResize(EventArgs e)
        {
            FinishSlide();
            base.OnResize(e);
        }

        // The picture is kept scaled to the panel's height (or wider, so it covers the panel at either width)
        // and placed by its left edge, so a change of width alone needs no new scaling.
        static int LayerWidth(Image p, Size size, int open, int shut)
        {
            int need = size.Width;
            if (open > 0 && shut >= open) need = Math.Max(need, shut + (int)Math.Ceiling((shut - open) * 1.5f));
            return p == null ? need : Math.Max(need, (int)Math.Ceiling(p.Width * (size.Height / (float)p.Height)));
        }

        int LayerX(GdiBitmap layer) => (int)(((spanOpen > 0 ? spanOpen : Width) - layer.Width) * 0.6f);

        int shadeFor; // the width the shading was laid out for

        void EnsureLayers()
        {
            var size = ClientSize;
            using (var made = TakePrerender())
                if (made != null && cache == null && size == prerenderSize) cache = new GdiBitmap(made);
            int lw = LayerWidth(picture, size, spanOpen, spanShut);
            if (cache == null || cache.Height != size.Height || cache.Width != lw)
            {
                cache?.Dispose();
                using (var b = RenderPicture(picture, size, lw)) cache = new GdiBitmap(b);
            }
            // the shading, like the picture, is laid out for the open-sidebar width and made wide enough for
            // the closed one, so opening and closing the sidebar needs no new one
            int forWidth = spanOpen > 0 ? spanOpen : size.Width, shadeW = Math.Max(size.Width, spanShut);
            if (shade == null || shade.Height != size.Height || shade.Width < size.Width || shadeFor != forWidth || shadeMade != shadeKind)
            {
                shade?.Dispose();
                using (var b = RenderShade(new Size(shadeW, size.Height), forWidth, shadeKind)) shade = new GdiBitmap(b);
                shadeFor = forWidth;
                shadeMade = shadeKind;
            }
            if (plates.Count > 0 && (platesBmp == null || platesBmp.Width != size.Width || platesBmp.Height != size.Height))
            {
                platesBmp?.Dispose();
                using (var b = RenderPlates(size, plates)) platesBmp = new GdiBitmap(b);
            }
        }

        /// <summary>A panel drawn on the picture under the controls: a see-through card, a bar, or (Outside) the window's
        /// own color everywhere but a rounded rectangle, so the picture shows as a card.</summary>
        public sealed class Plate
        {
            public RectangleF R;
            public float Radius;
            public Color Fill, Line;
            public bool Outside;
            /// <summary>Darkening inside R, from its left edge and its bottom (0 to 255), so text reads on the picture.</summary>
            public int ShadeLeft, ShadeBottom;

            public override string ToString() =>
                R + "|" + Radius + "|" + Fill.ToArgb() + "|" + Line.ToArgb() + "|" + Outside + "|" + ShadeLeft + "|" + ShadeBottom;
        }

        List<Plate> plates = new List<Plate>();
        string platesSig = "";
        GdiBitmap platesBmp;

        /// <summary>The panels drawn on the picture (the designs with their own arrangement); the same ones again change nothing.</summary>
        public void SetPlates(List<Plate> list)
        {
            string sig = string.Join(";", list) + "@" + ClientSize;
            if (sig == platesSig) return;
            platesSig = sig;
            plates = list;
            platesBmp?.Dispose();
            platesBmp = null;
            frameKey = default;
            InvalidateWithOverlays();
        }

        static Bitmap RenderPlates(Size size, List<Plate> plates)
        {
            var bmp = new Bitmap(Math.Max(1, size.Width), Math.Max(1, size.Height), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                foreach (var p in plates)
                    using (var path = Theme.RoundedExact(p.R, p.Radius))
                    {
                        if (p.Outside)
                        {
                            using (var around = new GraphicsPath(FillMode.Alternate))
                            using (var b = new SolidBrush(p.Fill))
                            {
                                around.AddRectangle(new RectangleF(-2, -2, size.Width + 4, size.Height + 4));
                                if (p.R.Width > 0 && p.R.Height > 0) around.AddPath(path, false); // an empty R: all of it
                                g.FillPath(b, around);
                            }
                        }
                        else if (p.Fill.A > 0) using (var b = new SolidBrush(p.Fill)) g.FillPath(b, path);
                        if (p.ShadeLeft > 0 || p.ShadeBottom > 0)
                        {
                            var state = g.Save();
                            g.SetClip(path);
                            if (p.ShadeLeft > 0)
                            {
                                var r = new RectangleF(p.R.X, p.R.Y, p.R.Width * 0.7f, p.R.Height);
                                using (var b = new LinearGradientBrush(new RectangleF(r.X - 1, r.Y, r.Width + 2, r.Height), Color.FromArgb(p.ShadeLeft, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), 0f) { WrapMode = WrapMode.TileFlipXY })
                                    g.FillRectangle(b, r);
                            }
                            if (p.ShadeBottom > 0)
                            {
                                var r = new RectangleF(p.R.X, p.R.Bottom - p.R.Height * 0.55f, p.R.Width, p.R.Height * 0.55f);
                                using (var b = new LinearGradientBrush(new RectangleF(r.X, r.Y - 1, r.Width, r.Height + 2), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(p.ShadeBottom, 0, 0, 0), 90f) { WrapMode = WrapMode.TileFlipXY })
                                    g.FillRectangle(b, r);
                            }
                            g.Restore(state);
                        }
                        if (p.Line.A > 0)
                            using (var pen = new Pen(p.Line, 1f) { Alignment = PenAlignment.Inset })
                                g.DrawPath(pen, path);
                    }
            }
            return bmp;
        }

        static void Layer(IntPtr hdc, GdiBitmap bmp, int layerX, Rectangle area, int ox, int oy)
        {
            if (area.Width > 0 && area.Height > 0)
                bmp.Blit(hdc, area.X + ox, area.Y + oy, area.X - layerX, area.Y, area.Width, area.Height);
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            // Draw only the part asked for: see-through controls on the picture each ask for their own piece.
            var clip = Rectangle.Intersect(e.ClipRectangle, ClientRectangle);
            if (clip.Width <= 0 || clip.Height <= 0) return;
            EnsureFrame();
            GdiBitmap.WithHdc(e.Graphics, (hdc, ox, oy) => frame.Blit(hdc, clip.X + ox, clip.Y + oy, clip.X, clip.Y, clip.Width, clip.Height));
        }

        /// <summary>Draws a part of what this panel shows at the top left of <paramref name="g"/>: for a page on it that
        /// lets the picture through.</summary>
        public void PaintPart(Graphics g, Rectangle part)
        {
            var r = Rectangle.Intersect(part, ClientRectangle);
            if (r.Width <= 0 || r.Height <= 0) return;
            EnsureFrame();
            GdiBitmap.WithHdc(g, (hdc, ox, oy) => frame.Blit(hdc, r.X - part.X + ox, r.Y - part.Y + oy, r.X, r.Y, r.Width, r.Height));
        }

        /// <summary>The frame as it is now: the picture(s), the shading and the panels.</summary>
        void EnsureFrame()
        {
            EnsureLayers();
            int dx = slide >= 0 && next != null ? (int)Math.Round(Width * slide) : -1;
            var key = (cache, dx >= 0 ? next : null, shade, dx, Width, platesBmp);
            if (frame == null || frame.Width != Width || frame.Height != Height || !key.Equals(frameKey))
            {
                if (frame == null || frame.Width != Width || frame.Height != Height) { frame?.Dispose(); frame = new GdiBitmap(Width, Height); }
                var all = ClientRectangle;
                IntPtr fdc = frame.Hdc;
                if (dx >= 0)
                {
                    int split = Width - dx;
                    Layer(fdc, cache, LayerX(cache) - dx, Rectangle.FromLTRB(0, 0, split, Height), 0, 0);
                    Layer(fdc, next, LayerX(next) + split, Rectangle.FromLTRB(split, 0, Width, Height), 0, 0);
                }
                else Layer(fdc, cache, LayerX(cache), all, 0, 0);
                shade.Blend(fdc, 0, 0, 0, 0, Width, Height);
                platesBmp?.Blend(fdc, 0, 0, 0, 0, Width, Height);
                frameKey = key;
            }
        }

        static Bitmap RenderPicture(Image picture, Size size, int layerWidth)
        {
            var layer = new Size(layerWidth, size.Height);
            var bmp = new Bitmap(layer.Width, layer.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                if (picture != null) Theme.DrawCover(g, picture, new Rectangle(Point.Empty, layer), 0.6f);
                else DrawSunset(g, layer);
            }
            return bmp;
        }

        string shadeMade;
        string shadeKind = "left";

        /// <summary>Where the shading darkens the picture: "left" (the classic Play page), "middle" (its centred layout),
        /// "showcase" (the left, the top and a deep bottom) or "none" (the designs that frame the picture shade their own).</summary>
        public string ShadeKind
        {
            get => shadeKind;
            set { if (shadeKind == value) return; shadeKind = value; frameKey = default; Invalidate(); }
        }

        /// <summary>Shading on the left (title and Play), the top (tabs) and the bottom, so text reads on any picture;
        /// with <paramref name="middle"/>, a soft oval in the middle in place of the left.</summary>
        static Bitmap RenderShade(Size size, int forWidth, string kind)
        {
            var bmp = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            if (kind == "none") return bmp;
            using (var g = Graphics.FromImage(bmp))
            {
                if (kind == "showcase")
                {
                    var left = new Rectangle(0, 0, (int)(forWidth * 0.55f) + 1, size.Height);
                    using (var b = new LinearGradientBrush(left, Color.FromArgb(160, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), 0f) { WrapMode = WrapMode.TileFlipXY })
                        g.FillRectangle(b, left);
                    int deep = Math.Max(1, (int)(size.Height * 0.45f));
                    using (var b = new LinearGradientBrush(new Rectangle(0, size.Height - deep, size.Width, deep), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(215, 0, 0, 0), 90f) { WrapMode = WrapMode.TileFlipXY })
                        g.FillRectangle(b, 0, size.Height - deep, size.Width, deep);
                    return bmp;
                }
                bool middle = kind == "middle";
                if (middle)
                {
                    var oval = new RectangleF(forWidth * 0.08f, size.Height * 0.02f, forWidth * 0.84f, size.Height * 1.0f);
                    using (var path = new GraphicsPath())
                    {
                        path.AddEllipse(oval);
                        using (var b = new PathGradientBrush(path) { CenterColor = Color.FromArgb(150, 0, 0, 0), SurroundColors = new[] { Color.FromArgb(0, 0, 0, 0) } })
                            g.FillPath(b, path);
                    }
                }
                else
                {
                    var left = new Rectangle(0, 0, (int)(forWidth * 0.62f) + 1, size.Height);
                    using (var b = new LinearGradientBrush(left, Color.FromArgb(120, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), 0f) { WrapMode = WrapMode.TileFlipXY })
                        g.FillRectangle(b, left);
                }
                int topH = Math.Max(1, size.Height / 6);
                using (var b = new LinearGradientBrush(new Rectangle(0, 0, size.Width, topH), Color.FromArgb(150, 0, 0, 0), Color.FromArgb(0, 0, 0, 0), 90f) { WrapMode = WrapMode.TileFlipXY })
                    g.FillRectangle(b, 0, 0, size.Width, topH);
                int botH = Math.Max(1, size.Height / 4);
                using (var b = new LinearGradientBrush(new Rectangle(0, size.Height - botH, size.Width, botH), Color.FromArgb(0, 0, 0, 0), Color.FromArgb(170, 0, 0, 0), 90f) { WrapMode = WrapMode.TileFlipXY })
                    g.FillRectangle(b, 0, size.Height - botH, size.Width, botH);
            }
            return bmp;
        }

        /// <summary>The picture when there is no background file: a dusk skyline with a pylon.</summary>
        static void DrawSunset(Graphics g, Size s)
        {
            float W = s.Width, H = s.Height;
            using (var sky = new LinearGradientBrush(new RectangleF(0, 0, W, H), Color.FromArgb(242, 150, 60), Color.FromArgb(200, 86, 38), 90f))
                g.FillRectangle(sky, 0, 0, W, H);
            using (var sun = new SolidBrush(Color.FromArgb(150, 255, 200, 110)))
                g.FillEllipse(sun, W * 0.70f, H * 0.18f, H * 0.32f, H * 0.32f);

            var dark = Color.FromArgb(120, 52, 20);
            var darker = Color.FromArgb(74, 32, 12);
            // skyline
            var rnd = new Random(7);
            using (var b = new SolidBrush(dark))
            {
                float x = 0;
                while (x < W)
                {
                    float w = 30 + (float)rnd.NextDouble() * 70;
                    float h = H * (0.12f + (float)rnd.NextDouble() * 0.28f);
                    if (x > W * 0.45f) // the left side stays clear for the title and Play
                        g.FillRectangle(b, x, H * 0.78f - h, w + 1, h + 1);
                    x += w;
                }
                g.FillRectangle(b, 0, H * 0.78f, W, H * 0.22f);
            }
            using (var b = new SolidBrush(darker))
                g.FillRectangle(b, 0, H * 0.86f, W, H * 0.14f);

            // pylon and wires
            using (var pen = new Pen(darker, Math.Max(3, W / 220f)))
            {
                float px = W * 0.12f, top = H * 0.12f, bot = H * 0.95f, half = W * 0.06f;
                g.DrawLine(pen, px, top, px - half, bot);
                g.DrawLine(pen, px, top, px + half, bot);
                for (int i = 1; i <= 4; i++)
                {
                    float y = top + (bot - top) * i / 5f;
                    float hw = half * i / 5f;
                    g.DrawLine(pen, px - hw - W * 0.03f, y, px + hw + W * 0.03f, y);
                }
                pen.Width = 1.5f;
                for (int i = 0; i < 3; i++)
                {
                    float y0 = top + (bot - top) * (i + 1) / 5f;
                    g.DrawBezier(pen, px, y0, W * 0.4f, y0 + H * 0.12f, W * 0.7f, y0 + H * 0.06f, W, y0 - H * 0.04f);
                }
            }
        }
    }

    /// <summary>A text-only control drawn over the hero picture (transparent background).</summary>
    abstract class OverlayControl : Control
    {
        protected bool hover;
        protected readonly Fader hoverF;

        protected OverlayControl()
        {
            hoverF = new Fader(this);
            SetStyle(ControlStyles.SupportsTransparentBackColor | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; hoverF.To(true); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; hoverF.To(false); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
    }


    /// <summary>A tab at the top right: upper-case, bold white when selected, light grey otherwise.</summary>
    sealed class TabButton : OverlayControl
    {
        static readonly Font Bold = Theme.Pick("Display Bold", 13f);
        static readonly Font Plain = Theme.Pick("Display Medium", 13f);
        const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;

        /// <summary>Width of the text drawn one letter at a time with extra space between letters.</summary>
        internal static int SpacedWidth(Graphics g, string text, Font f, float tracking)
        {
            int w = 0;
            foreach (char ch in text) w += TextRenderer.MeasureText(g, ch.ToString(), f, Size.Empty, Flags).Width;
            return w + (int)Math.Round(tracking * (text.Length - 1));
        }

        internal static void DrawSpaced(Graphics g, string text, Font f, Rectangle r, Color c, float tracking)
        {
            int w = SpacedWidth(g, text, f, tracking);
            int h = TextRenderer.MeasureText(g, text, f, Size.Empty, Flags).Height;
            float x = r.X + (r.Width - w) / 2f;
            int y = r.Y + (r.Height - h) / 2;
            foreach (char ch in text)
            {
                TextRenderer.DrawText(g, ch.ToString(), f, new Point((int)Math.Round(x), y), c, Flags);
                x += TextRenderer.MeasureText(g, ch.ToString(), f, Size.Empty, Flags).Width + tracking;
            }
        }

        float Tracking => 0.8f * DeviceDpi / 96f * Theme.Zoom;
        bool selected;
        readonly Fader selF;
        public bool Selected { get => selected; set { if (selected == value) return; selected = value; if (IsHandleCreated && Visible) selF.To(value); else selF.Set(value); } }

        /// <summary>How the tabs look: the classic letter-spaced capitals, a pill around the chosen one (showcase), bold
        /// words underlined in the accent (dashboard), or an icon in a rail (library). Set before any tab is made.</summary>
        public enum TabLook { Classic, Pill, Underline, Rail }
        public static TabLook Look = TabLook.Classic;
        /// <summary>How much smaller the tabs' text is drawn so a row of them fits a narrow window (MainForm.FitTabs).</summary>
        public static float Squeeze = 1f;
        static readonly Font PillFont = Theme.Pick("Text Medium", 9.75f);
        static readonly Font UnderlineFont = Theme.Pick("Text Bold", 9.75f);
        static readonly Font RailFont = Theme.SystemFont("Segoe MDL2 Assets", 15f);

        /// <summary>The tab's name as given (the classic look shows it in capitals).</summary>
        public string Label { get; }
        /// <summary>Its icon in the rail (a Segoe MDL2 Assets character).</summary>
        public string Glyph { get; set; }

        /// <summary>A soft blue that fades in and out (and a dot that stays), to say the tab has something new: the Mods
        /// tab when an installed mod has an update.</summary>
        public bool Glow
        {
            get => glow;
            set
            {
                if (glow == value) return;
                glow = value; glowFrom = Anim.Now; Invalidate();
                if (glow && !glowing) { glowing = true; Anim.Run(GlowStep); }
            }
        }
        bool glow, glowing;
        double glowFrom, glowPainted;
        public static readonly Color GlowBlue = Color.FromArgb(64, 140, 255);

        /// <summary>0 to 1 and back, every 1.8 s.</summary>
        float Pulse => glow ? (float)(0.5 - 0.5 * Math.Cos((Anim.Now - glowFrom) / 1800.0 * 2 * Math.PI)) : 0f;

        bool GlowStep()
        {
            if (IsDisposed || !glow) { glowing = false; if (!IsDisposed) Invalidate(); return false; }
            if (Visible && Anim.Now - glowPainted >= 33) { glowPainted = Anim.Now; Invalidate(); } // 30 frames a second is smooth enough
            return true;
        }

        void PaintGlow(Graphics g)
        {
            if (!glow) return;
            float k = K, p = Pulse;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            if (p > 0.01f)
                using (var path = Theme.RoundedExact(r, Look == TabLook.Rail ? 10 * k : Math.Min(r.Height / 2, 8 * k)))
                using (var b = new SolidBrush(Color.FromArgb((int)(90 * p), GlowBlue)))
                    g.FillPath(b, path);
            float d = 6 * k;
            using (var b = new SolidBrush(GlowBlue))
                g.FillEllipse(b, Width - d - 2 * k, 2 * k, d, d);
        }

        public TabButton(string text)
        {
            selF = new Fader(this, 200);
            Label = text;
            Text = text.ToUpperInvariant();
            Cursor = Cursors.Hand;
        }

        float K => DeviceDpi / 96f * Theme.Zoom;

        static readonly StringFormat Typo = StringFormat.GenericTypographic;

        /// <summary>Width of the text drawn one letter at a time with GDI+ (which, unlike GDI, draws see-through text).</summary>
        static float AlphaWidth(Graphics g, string text, Font f, float tracking)
        {
            float w = 0;
            foreach (char ch in text) w += g.MeasureString(ch.ToString(), f, PointF.Empty, Typo).Width;
            return w + tracking * (text.Length - 1);
        }

        static void DrawAlpha(Graphics g, string text, Font f, RectangleF r, Color c, float tracking)
        {
            float x = r.X + (r.Width - AlphaWidth(g, text, f, tracking)) / 2f;
            float y = r.Y + (r.Height - f.GetHeight(g)) / 2f;
            using (var b = new SolidBrush(c))
                foreach (char ch in text)
                {
                    g.DrawString(ch.ToString(), f, b, x, y, Typo);
                    x += g.MeasureString(ch.ToString(), f, PointF.Empty, Typo).Width + tracking;
                }
        }

        public Size Preferred(Graphics g)
        {
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            switch (Look)
            {
                case TabLook.Pill:
                    return new Size(TextRenderer.MeasureText(g, Label, Theme.Z(PillFont, Squeeze), Size.Empty, Flags).Width + (int)(30 * K), (int)(34 * K));
                case TabLook.Underline:
                    return new Size(TextRenderer.MeasureText(g, Label, Theme.Z(UnderlineFont, Squeeze), Size.Empty, Flags).Width + (int)(8 * K), (int)(34 * K));
                case TabLook.Rail:
                    return new Size((int)(44 * K), (int)(44 * K));
            }
            return new Size((int)Math.Ceiling(AlphaWidth(g, Text, Theme.Z(Bold, Squeeze), Tracking)) + 8, (int)Math.Ceiling(Theme.Z(Bold, Squeeze).GetHeight(g)) + 10);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            PaintGlow(e.Graphics);
            if (Look != TabLook.Classic) { PaintLook(e.Graphics); return; }
            var g = e.Graphics;
            g.TextRenderingHint = TextRenderingHint.AntiAlias;
            var r = new RectangleF(0, 0, Width, Height);
            float k = DeviceDpi / 96f * Theme.Zoom;
            // a faint shadow, then the text: white when selected, see-through white otherwise
            var f = Theme.Z(selected ? Bold : Plain, Squeeze);
            float sv = selF.Value;
            DrawAlpha(g, Text, f, new RectangleF(r.X + k, r.Y + k, r.Width, r.Height), Color.FromArgb((int)(45 + 45 * sv), 0, 0, 0), Tracking);
            var c = Anim.Mix(Anim.Mix(Color.FromArgb(175, 255, 255, 255), Color.FromArgb(235, 255, 255, 255), hoverF.Value), Color.White, sv);
            DrawAlpha(g, Text, f, r, c, Tracking);
        }

        void PaintLook(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = K, sv = selF.Value, hv = hoverF.Value;
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            switch (Look)
            {
                case TabLook.Pill:
                {
                    int a = (int)(26 * hv * (1 - sv) + 40 * sv);
                    if (a > 0)
                        using (var path = Theme.RoundedExact(r, r.Height / 2))
                        using (var b = new SolidBrush(Color.FromArgb(a, 255, 255, 255)))
                            g.FillPath(b, path);
                    var c = Anim.Mix(Anim.Mix(Color.FromArgb(178, 178, 182), Color.FromArgb(232, 232, 236), hv), Color.White, sv);
                    TextRenderer.DrawText(g, Label, Theme.Z(PillFont, Squeeze), Rectangle.Round(r), c,
                        Flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    break;
                }
                case TabLook.Underline:
                {
                    // drawn on the window's own color, so its inks come from the palette
                    var c = Anim.Mix(Anim.Mix(Theme.Muted, Anim.Mix(Theme.Muted, Theme.Heading, 0.6f), hv), Theme.Heading, sv);
                    TextRenderer.DrawText(g, Label, Theme.Z(UnderlineFont, Squeeze), Rectangle.Round(r), c,
                        Flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                    if (sv > 0.01f)
                    {
                        float w = (Width - 6 * k) * sv;
                        using (var b = new SolidBrush(Theme.Accent))
                            g.FillRectangle(b, (Width - w) / 2f, Height - 3 * k, w, 2 * k);
                    }
                    break;
                }
                case TabLook.Rail:
                {
                    var box = RectangleF.Inflate(r, -1 * k, -1 * k);
                    var fill = Anim.Mix(Color.FromArgb((int)(34 * hv), 255, 255, 255), Theme.Accent, sv);
                    if (fill.A > 0)
                        using (var path = Theme.RoundedExact(box, 10 * k))
                        using (var b = new SolidBrush(fill))
                            g.FillPath(b, path);
                    var c = Anim.Mix(Anim.Mix(Color.FromArgb(150, 150, 150), Color.White, hv), Theme.OnAccent, sv);
                    TextRenderer.DrawText(g, Glyph ?? "", Theme.Z(RailFont), Rectangle.Round(r), c,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    break;
                }
            }
        }
    }

    /// <summary>The Play / Stop button: white fading to light grey, a black outline with a thin white rim
    /// inside it, a solid black shadow offset to the bottom right, and a heavy letter-spaced label.</summary>
    sealed class PlayButton : OverlayControl
    {
        static readonly Font Label = Theme.Pick("Display Bold", 14f);
        bool running, needsFolder;
        readonly Fader pressF;
        public bool Running { get => running; set { running = value; Invalidate(); } }
        /// <summary>No game folder yet: the button says CHOOSE A FOLDER instead of PLAY.</summary>
        public bool NeedsFolder { get => needsFolder; set { if (needsFolder == value) return; needsFolder = value; Invalidate(); } }

        public PlayButton() { Cursor = Cursors.Hand; pressF = new Fader(this, 90); }

        protected override void OnMouseDown(MouseEventArgs e) { pressF.To(true); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressF.To(false); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = DeviceDpi / 96f * Theme.Zoom;
            float rad = 4 * k, sh = 3 * k;
            var face = new RectangleF(1.5f * k, 1 + 1.5f * k * pressF.Value, Width - 3 * k, Height - sh - 2);

            // soft shadow under the button
            for (int i = 3; i >= 1; i--)
                using (var path = Theme.Rounded(RectangleF.Inflate(new RectangleF(face.X, face.Y + sh, face.Width, face.Height), i * 0.6f * k, i * 0.4f * k), rad + i * k))
                using (var b = new SolidBrush(Color.FromArgb(34, 0, 0, 0)))
                    g.FillPath(b, path);

            Color top, bottom, text, border;
            float h = hoverF.Value;
            var d = Design.Current;
            if (running) { top = Anim.Mix(Color.FromArgb(220, 66, 66), Color.FromArgb(236, 88, 88), h); bottom = Color.FromArgb(158, 30, 30); text = Color.White; border = Color.FromArgb(110, 20, 20); }
            else { top = d.PlayTop; bottom = Anim.Mix(d.PlayBottom, d.PlayBottomHover, h); text = d.PlayText; border = d.PlayBorder; }

            using (var path = Theme.Rounded(face, rad))
            {
                using (var b = new LinearGradientBrush(face, top, bottom, 90f) { WrapMode = WrapMode.TileFlipXY }) g.FillPath(b, path);
                using (var pen = new Pen(border, 1f * k) { Alignment = PenAlignment.Inset }) g.DrawPath(pen, path);
            }
            var rim = RectangleF.Inflate(face, -1.5f * k, -1.5f * k);
            using (var path = Theme.Rounded(rim, Math.Max(0.5f, rad - 1.5f * k)))
            if (running || d.PlayRim > 0)
                using (var pen = new Pen(Color.FromArgb(running ? 90 : d.PlayRim, 255, 255, 255), 1f * k))
                    g.DrawPath(pen, path);

            string label = Theme.Case(L.T(running ? "STOP" : needsFolder ? "CHOOSE A FOLDER" : "PLAY"));
            var font = Theme.Z(Label);
            float tracking = 0.8f * k;
            if (TabButton.SpacedWidth(g, label, font, tracking) > face.Width - 20 * k)
            {
                // a longer label than PLAY: a smaller size of the same font, so it fits the button
                float size = font.Size;
                Font smaller = null;
                while (size > 6)
                {
                    size -= 0.5f;
                    smaller?.Dispose();
                    smaller = new Font(font.FontFamily, size, font.Style, font.Unit);
                    if (TabButton.SpacedWidth(g, label, smaller, tracking) <= face.Width - 20 * k) break;
                }
                TabButton.DrawSpaced(g, label, smaller, Rectangle.Round(face), text, tracking);
                smaller.Dispose();
                return;
            }
            TabButton.DrawSpaced(g, label, font, Rectangle.Round(face), text, tracking);
        }
    }

    /// <summary>The square ⋮ button beside Play that opens its menu.</summary>
    sealed class DotsButton : OverlayControl
    {
        public DotsButton() { Cursor = Cursors.Hand; }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = DeviceDpi / 96f * Theme.Zoom;
            var r = new RectangleF(1.5f * k, 1 + 0, Width - 3 * k, Height - 3 * k - 2);
            using (var path = Theme.Rounded(r, 4 * k))
            using (var b = new SolidBrush(Anim.Mix(Color.FromArgb(8, 8, 8), Color.FromArgb(36, 36, 36), hoverF.Value)))
            using (var pen = new Pen(Color.FromArgb(235, 235, 235), 1.5f * k) { Alignment = PenAlignment.Inset })
            {
                g.FillPath(b, path);
                g.DrawPath(pen, path);
            }
            float d = 3.2f * k, cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            using (var b = new SolidBrush(Color.White))
                for (int i = -1; i <= 1; i++)
                    g.FillEllipse(b, cx - d / 2, cy + i * d * 2.1f - d / 2, d, d);
        }
    }

    /// <summary>The open list of a <see cref="DropdownBox"/>: dark rows with a soft highlight under the mouse,
    /// the chosen one marked with an orange tick.</summary>
    sealed class ChoiceList : Control
    {
        readonly string[] choices;
        readonly int chosen, textX;
        readonly Fader[] rowF;
        int hot = -1;

        public event Action<int> Picked;

        public ChoiceList(string[] choices, int chosen, int textX)
        {
            this.choices = choices; this.chosen = chosen; this.textX = textX;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            rowF = new Fader[choices.Length];
            for (int i = 0; i < choices.Length; i++) { int r = i; rowF[i] = new Fader(this, () => Row(r), 120); }
        }

        float K => DeviceDpi / 96f * Theme.Zoom;
        /// <summary>Row height in 96-dpi pixels: 44 for a dropdown's choices, less for a menu's actions.</summary>
        public int RowDip { get; set; } = 44;
        int RowH => (int)(RowDip * K);
        int Pad => (int)(5 * K);

        public int HeightFor(float k) => Shown * (int)(RowDip * k) + 2 * (int)(5 * k);

        /// <summary>The most rows shown at once (0: all of them); the others are scrolled to with the mouse wheel or the
        /// bar at the right.</summary>
        public int MaxRows { get; set; }
        int top;            // the first row shown
        int dragFrom = -1;  // where the bar's thumb was grabbed (its offset in it), or -1
        int Shown => MaxRows > 0 ? Math.Min(MaxRows, choices.Length) : choices.Length;
        bool Scrolls => Shown < choices.Length;
        int BarW => (int)(4 * K);
        Rectangle Track => new Rectangle(Width - Pad - BarW, Pad, BarW, Shown * RowH);
        Rectangle Thumb
        {
            get
            {
                var t = Track;
                int h = Math.Max(BarW * 3, t.Height * Shown / choices.Length);
                return new Rectangle(t.X, t.Y + (t.Height - h) * top / (choices.Length - Shown), t.Width, h);
            }
        }

        void ScrollTo(int first)
        {
            first = Math.Max(0, Math.Min(choices.Length - Shown, first));
            if (first == top) return;
            top = first;
            Hover(At(PointToClient(Cursor.Position)));
            Invalidate();
        }

        /// <summary>Scrolls so that row <paramref name="i"/> is shown.</summary>
        public void Reveal(int i)
        {
            if (i < 0) return;
            if (i < top) ScrollTo(i); else if (i >= top + Shown) ScrollTo(i - Shown + 1);
        }

        void Hover(int h) { if (h != hot) { if (hot >= 0) rowF[hot].To(false); hot = h; if (hot >= 0) rowF[hot].To(true); } }

        /// <summary>Draws a row's picture (an account's) in the square given, before its text; null for none.</summary>
        public Action<Graphics, int, Rectangle> Icon { get; set; }
        /// <summary>A row's tags, small labels at its right (the cards a larp build is made for: NVIDIA, AMD, ARC); null for none.</summary>
        public Func<int, string[]> Tags { get; set; }

        static Color TagColor(string tag) =>
            tag == "NVIDIA" ? Color.FromArgb(118, 185, 0) : tag == "AMD" ? Color.FromArgb(237, 28, 36) : tag == "ARC" ? Color.FromArgb(59, 150, 230) : Theme.Text;

        int TagGap => (int)(6 * K);
        int TagPadX => (int)(7 * K);
        int TagsWidth(Font font, string[] tags)
        {
            int w = 0;
            foreach (string t in tags ?? new string[0]) w += TextRenderer.MeasureText(t, font, Size.Empty, TextFormatFlags.NoPadding).Width + 2 * TagPadX + TagGap;
            return w;
        }
        /// <summary>The picture's size in 96-dpi pixels, with the space after it.</summary>
        public const int IconDip = 26, IconGapDip = 10;

        /// <summary>The choices in a list dropped down under <paramref name="under"/> (as wide as it), as the dropdowns
        /// show them; <paramref name="picked"/> gets the one picked, or -1 when the list closed without one. With
        /// <paramref name="maxRows"/>, that many rows show and the list scrolls to the rest (the chosen one in view).</summary>
        public static void ShowUnder(Control under, string[] choices, int chosen, Action<int> picked, int maxRows = 0, Func<int, string[]> tags = null)
        {
            float k = under.DeviceDpi / 96f * Theme.Zoom;
            var list = new ChoiceList(choices, chosen, (int)(16 * k)) { Font = Theme.Z(Theme.Body), MaxRows = maxRows, Tags = tags };
            int width = under.Width;
            var small = Theme.Z(Theme.Small); // shared: not disposed
            if (tags != null)
                for (int i = 0; i < choices.Length; i++) // wide enough for each row's name, tags, tick and scroll bar
                    width = Math.Max(width, (int)(16 * k) + TextRenderer.MeasureText(choices[i], list.Font, Size.Empty, TextFormatFlags.NoPadding).Width
                                            + (int)(16 * k) + list.TagsWidth(small, tags(i)) + (int)(48 * k));
            list.Size = new Size(width, list.HeightFor(k));
            list.Reveal(chosen);
            int result = -1;
            var host = new ToolStripControlHost(list) { Margin = Padding.Empty, Padding = Padding.Empty, AutoSize = false, Size = list.Size };
            var popup = new ToolStripDropDown { Padding = Padding.Empty, Margin = Padding.Empty, DropShadowEnabled = false, AutoSize = false, Size = list.Size };
            popup.Items.Add(host);
            using (var path = Theme.Rounded(new RectangleF(0, 0, list.Width, list.Height), 4 * k))
                popup.Region = new Region(path);
            list.Picked += i => { result = i; popup.Close(); };
            popup.Closed += (s, e) =>
            {
                under.BeginInvoke((Action)(() => { popup.Dispose(); picked(result); }));
            };
            popup.Show(under, new Point(0, under.Height + (int)(6 * k)));
            if (list.Scrolls) list.Focus(); // the mouse wheel goes to the control with the focus
        }

        Rectangle Row(int i) => new Rectangle(Pad, Pad + (i - top) * RowH, Width - 2 * Pad - (Scrolls ? BarW + Pad : 0), RowH);

        int At(Point p) { for (int i = top; i < top + Shown; i++) if (Row(i).Contains(p)) return i; return -1; }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (Scrolls) ScrollTo(top - Math.Sign(e.Delta) * Math.Max(1, Math.Abs(e.Delta) / 120));
            base.OnMouseWheel(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (!Scrolls || e.Button != MouseButtons.Left || e.X < Track.X - BarW) return;
            var th = Thumb;
            // on the thumb: drag it; above or below it: a page that way
            if (e.Y >= th.Top && e.Y < th.Bottom) { dragFrom = e.Y - th.Top; Capture = true; }
            else ScrollTo(top + (e.Y < th.Top ? -Shown : Shown));
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragFrom >= 0)
            {
                var t = Track; int room = t.Height - Thumb.Height;
                if (room > 0) ScrollTo((int)Math.Round((double)(e.Y - dragFrom - t.Top) * (choices.Length - Shown) / room));
            }
            else Hover(At(e.Location));
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { Hover(-1); base.OnMouseLeave(e); }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (dragFrom >= 0 || Scrolls && e.X >= Track.X - BarW) { dragFrom = -1; Capture = false; return; } // the bar, not a row
            int i = At(e.Location);
            if (i >= 0 && e.Button == MouseButtons.Left) Picked?.Invoke(i);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float k = K;
            g.Clear(Theme.Field);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            for (int i = top; i < top + Shown; i++)
            {
                var r = Row(i);
                float v = rowF[i].Value;
                if (v > 0)
                    using (var path = Theme.Rounded(new RectangleF(r.X, r.Y, r.Width, r.Height), 3 * k))
                    using (var b = new SolidBrush(Color.FromArgb((int)(255 * v), Theme.FieldHover)))
                        g.FillPath(b, path);
                var c = i == chosen ? Theme.Heading : Anim.Mix(Theme.Text, Theme.Heading, v);
                int x = textX;
                if (Icon != null)
                {
                    int s = (int)(IconDip * k);
                    Icon(g, i, new Rectangle(x, r.Y + (r.Height - s) / 2, s, s));
                    x += s + (int)(IconGapDip * k);
                }
                int textRight = r.Right;
                string[] tags = Tags?.Invoke(i);
                if (tags != null && tags.Length > 0)
                {
                    var small = Theme.Z(Theme.Small); // shared: not disposed
                    // right to left, ending where the tick goes
                    int tx = r.Right - (int)(34 * k), th = small.Height + (int)(4 * k);
                    for (int t = tags.Length - 1; t >= 0; t--)
                    {
                        int tw = TextRenderer.MeasureText(tags[t], small, Size.Empty, TextFormatFlags.NoPadding).Width + 2 * TagPadX;
                        tx -= tw;
                        var tr = new Rectangle(tx, r.Y + (r.Height - th) / 2, tw, th);
                        var tc = TagColor(tags[t]);
                        using (var path = Theme.Rounded(new RectangleF(tr.X, tr.Y, tr.Width, tr.Height), th / 2f))
                        {
                            using (var b = new SolidBrush(Color.FromArgb(40, tc))) g.FillPath(b, path);
                            using (var pen = new Pen(Color.FromArgb(150, tc), 1f)) g.DrawPath(pen, path);
                        }
                        TextRenderer.DrawText(g, tags[t], small, tr, tc, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
                        tx -= TagGap;
                    }
                    textRight = tx - (int)(6 * k);
                }
                TextRenderer.DrawText(g, choices[i], Font, new Rectangle(x, r.Y, textRight - x, r.Height), c,
                                      TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis);
                if (i == chosen)
                {
                    // a tick at the right, where the box has its chevron
                    float cx = r.Right - 17 * k, cy = r.Y + r.Height / 2f, a = 4.5f * k;
                    using (var pen = new Pen(Theme.Accent, 1.8f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                        g.DrawLines(pen, new[] { new PointF(cx - a, cy), new PointF(cx - a / 3, cy + a * 0.7f), new PointF(cx + a, cy - a * 0.7f) });
                }
            }
            if (Scrolls)
            {
                // the scroll bar: a faint track and its thumb
                var t = Track; var th = Thumb;
                using (var path = Theme.Rounded(t, t.Width / 2f))
                using (var b = new SolidBrush(Theme.FieldHover))
                    g.FillPath(b, path);
                using (var path = Theme.Rounded(th, th.Width / 2f))
                using (var b = new SolidBrush(dragFrom >= 0 ? Theme.Heading : Theme.Text))
                    g.FillPath(b, path);
            }
            using (var path = Theme.Rounded(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 4 * k))
            using (var pen = new Pen(Theme.DialogLine, 1f))
                g.DrawPath(pen, path);
        }
    }

    /// <summary>A tab's pages, shown while the pointer rests on the tab (the Mods tab: Mod browser and ReShade): the
    /// same dark list as a dropdown's, under the tab (beside it in the library design's rail). It never takes the focus
    /// or a click from the window, so clicking the tab itself still opens its first page; it closes when the pointer
    /// has left both the tab and the list.</summary>
    sealed class HoverMenu : Form
    {
        static HoverMenu open;
        readonly Control anchor;
        readonly Timer watch = new Timer { Interval = 100 };
        int away;

        public static bool IsOpen => open != null && !open.IsDisposed;
        public static void CloseOpen() { if (IsOpen) open.Close(); }

        /// <summary><paramref name="icon"/> draws a picture before a row's text (ChoiceList.Icon); <paramref name="closed"/>
        /// runs once the menu has closed, picked or not.</summary>
        public static void Show(Control anchor, string[] choices, int chosen, bool beside, Action<int> picked,
                                Action<Graphics, int, Rectangle> icon = null, Action closed = null)
        {
            CloseOpen();
            open = new HoverMenu(anchor, choices, chosen, beside, picked, icon);
            if (closed != null) open.FormClosed += (s, e) => closed();
            open.Show(anchor.FindForm());
        }

        HoverMenu(Control anchor, string[] choices, int chosen, bool beside, Action<int> picked, Action<Graphics, int, Rectangle> icon)
        {
            this.anchor = anchor;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Field;
            float k = anchor.DeviceDpi / 96f * Theme.Zoom;
            var font = Theme.Z(Theme.Body);
            var list = new ChoiceList(choices, chosen, (int)(16 * k)) { Font = font, RowDip = 40, Dock = DockStyle.Fill, Icon = icon };
            int w = choices.Max(c => TextRenderer.MeasureText(c, font).Width) + (int)(16 * k) + (int)(44 * k)
                    + (icon != null ? (int)(ChoiceList.IconDip * k) + (int)(ChoiceList.IconGapDip * k) : 0);
            if (!beside) w = Math.Max(w, anchor.Width);
            var size = new Size(w, list.HeightFor(k));
            var at = anchor.PointToScreen(Point.Empty);
            var where = beside ? new Point(at.X + anchor.Width + (int)(8 * k), at.Y) : new Point(at.X, at.Y + anchor.Height + (int)(6 * k));
            var form = anchor.FindForm();
            if (!beside && form != null)
            {
                // under an anchor near the window's right edge (the account button): right-aligned with it, inside the window
                var inside = form.RectangleToScreen(form.ClientRectangle);
                if (where.X + size.Width > inside.Right) where.X = at.X + anchor.Width - size.Width;
            }
            var screen = Screen.FromControl(anchor).WorkingArea;
            where.X = Math.Max(screen.Left, Math.Min(where.X, screen.Right - size.Width));
            where.Y = Math.Max(screen.Top, Math.Min(where.Y, screen.Bottom - size.Height));
            Bounds = new Rectangle(where, size);
            using (var path = Theme.Rounded(new RectangleF(0, 0, size.Width, size.Height), 4 * k))
                Region = new Region(path);
            Controls.Add(list);
            list.Picked += i => { Close(); picked(i); };
            watch.Tick += (s, e) =>
            {
                var p = Cursor.Position;
                bool over = Bounds.Contains(p) || (anchor.Visible && anchor.RectangleToScreen(anchor.ClientRectangle).Contains(p))
                            || Gap(anchor.RectangleToScreen(anchor.ClientRectangle), Bounds, beside).Contains(p);
                var owner = anchor.FindForm();
                away = over ? 0 : away + 1;
                if (away >= 3 || !anchor.Visible || owner == null || !owner.Visible || owner.WindowState == FormWindowState.Minimized
                    || (Form.ActiveForm != owner && Form.ActiveForm != this)) Close();
            };
            watch.Start();
        }

        /// <summary>The space between the tab and the list, so moving from one to the other doesn't close it.</summary>
        static Rectangle Gap(Rectangle tab, Rectangle menu, bool beside) => beside
            ? Rectangle.FromLTRB(tab.Right, Math.Min(tab.Top, menu.Top), menu.Left, Math.Max(tab.Bottom, menu.Top + 1))
            : Rectangle.FromLTRB(Math.Min(tab.Left, menu.Left), tab.Bottom, Math.Max(tab.Right, menu.Right), menu.Top);

        protected override bool ShowWithoutActivation => true;

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x21) { m.Result = (IntPtr)3; return; } // WM_MOUSEACTIVATE: MA_NOACTIVATE, a click picks without taking the focus
            base.WndProc(ref m);
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x08000000 | 0x00000080; // WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW
                return cp;
            }
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            watch.Stop(); watch.Dispose();
            if (open == this) open = null;
            base.OnFormClosed(e);
        }
    }

    /// <summary>A dropdown under Play: a small caption ("CONSOLE"), the choice under it, and a chevron.
    /// Clicking it opens a dark menu of the choices.</summary>
    sealed class DropdownBox : OverlayControl
    {
        static readonly Font CaptionFont = Theme.Pick("Text Bold", 6.75f);
        static readonly Font ValueFont = Theme.Pick("Text Medium", 9.75f);
        readonly string caption;
        readonly string[] choices;
        int index;
        ToolStripDropDown popup;
        bool open;
        double closedAt = -1000;

        public event EventHandler SelectedChanged;

        public DropdownBox(string caption, params string[] choices)
        {
            this.caption = Theme.Case(caption); this.choices = choices;
            Cursor = Cursors.Hand;
        }

        public int SelectedIndex
        {
            get => index;
            set { if (value == index) return; index = value; Invalidate(); }
        }

        protected override void OnEnabledChanged(EventArgs e) { Cursor = Enabled ? Cursors.Hand : Cursors.Default; base.OnEnabledChanged(e); }

        protected override void OnClick(EventArgs e)
        {
            base.OnClick(e);
            if (!Enabled) return;
            if (open) { popup?.Close(); return; }
            if (Anim.Now - closedAt < 250) return; // this click is the one that just closed the list
            popup?.Dispose();
            float k = DeviceDpi / 96f * Theme.Zoom;
            var list = new ChoiceList(choices, index, (int)(16 * k)) { Font = Theme.Z(ValueFont) };
            list.Size = new Size(Width, list.HeightFor(k));
            list.Picked += i =>
            {
                popup.Close();
                if (i != index) { index = i; Invalidate(); SelectedChanged?.Invoke(this, EventArgs.Empty); }
            };
            var host = new ToolStripControlHost(list) { Margin = Padding.Empty, Padding = Padding.Empty, AutoSize = false, Size = list.Size };
            popup = new ToolStripDropDown { Padding = Padding.Empty, Margin = Padding.Empty, DropShadowEnabled = false, AutoSize = false, Size = list.Size };
            popup.Items.Add(host);
            using (var path = Theme.Rounded(new RectangleF(0, 0, list.Width, list.Height), 4 * k))
                popup.Region = new Region(path); // the same rounded corners as the box
            popup.Closed += (s, ev) => { open = false; closedAt = Anim.Now; Invalidate(); };
            open = true; Invalidate();
            popup.Show(this, new Point(0, Height + (int)(6 * k)));
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = DeviceDpi / 96f * Theme.Zoom;
            var r = new RectangleF(0.75f * k, 0.75f * k, Width - 1.5f * k - 1, Height - 1.5f * k - 1);
            float hv = Math.Max(hoverF.Value, open ? 1 : 0);
            using (var path = Theme.Rounded(r, 4 * k))
            using (var b = new SolidBrush(Anim.Mix(Color.FromArgb(185, 8, 8, 8), Color.FromArgb(215, 30, 30, 30), hv)))
            using (var pen = new Pen(Anim.Mix(Color.FromArgb(70, 255, 255, 255), Color.FromArgb(150, 255, 255, 255), hv), 1f * k))
            {
                g.FillPath(b, path);
                g.DrawPath(pen, path);
            }
            int x = (int)(16 * k);
            var muted = Enabled ? Color.FromArgb(150, 150, 154) : Color.FromArgb(100, 100, 104);
            var cf = Theme.Z(CaptionFont); var vf = Theme.Z(ValueFont);
            int ch = TextRenderer.MeasureText(g, caption, cf, Size.Empty, TextFormatFlags.NoPadding).Height;
            int vh = TextRenderer.MeasureText(g, "Xg", vf, Size.Empty, TextFormatFlags.NoPadding).Height;
            int y = (Height - ch - vh - (int)(3 * k)) / 2;
            TextRenderer.DrawText(g, caption, cf, new Point(x, y), muted, TextFormatFlags.NoPadding);
            TextRenderer.DrawText(g, choices[index], vf, new Point(x, y + ch + (int)(3 * k)),
                                  Enabled ? Color.White : Color.FromArgb(150, 150, 154), TextFormatFlags.NoPadding);
            // chevron
            float cx = Width - 22 * k, cy = Height / 2f + (open ? -1.5f : 1.5f) * k, a = 4.5f * k;
            using (var pen = new Pen(Enabled ? Color.White : muted, 1.6f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                if (open) g.DrawLines(pen, new[] { new PointF(cx - a, cy + a / 2), new PointF(cx, cy - a / 2), new PointF(cx + a, cy + a / 2) });
                else g.DrawLines(pen, new[] { new PointF(cx - a, cy - a / 2), new PointF(cx, cy + a / 2), new PointF(cx + a, cy - a / 2) });
            }
        }
    }

    /// <summary>Plain text over the hero picture.</summary>
    sealed class OverlayLabel : OverlayControl
    {
        public OverlayLabel(Font font, Color color) { Font = font; ForeColor = color; }

        public bool Link { get; set; }

        /// <summary>A see-through dark box behind the text, so it reads on a bright picture. Measure counts the box in.</summary>
        public bool Backdrop { get; set; }
        /// <summary>How far the text sits inside the box on the left (0 without one), so a layout can line the text up.</summary>
        public int PadX => Backdrop && Text.Length > 0 ? Px(8) : 0;
        int PadY => Backdrop && Text.Length > 0 ? Px(3) : 0;
        int Px(float v) => (int)Math.Round(v * DeviceDpi / 96f * Theme.Zoom);

        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        public Size Measure(Graphics g, int maxWidth)
        {
            var s = TextRenderer.MeasureText(g, Text, Theme.Z(Font), new Size(Math.Max(1, maxWidth - PadX * 2), 0), TextFormatFlags.WordBreak);
            return new Size(s.Width + PadX * 2, s.Height + PadY * 2);
        }

        /// <summary>A picture shown instead of the text (the game's logo), fitted into the label.</summary>
        public Image Picture { get; set; }
        Bitmap scaled; // the picture at the label's size, made once per size

        /// <summary>The label's size for the picture at <paramref name="height"/>.</summary>
        public Size PictureSize(int height) =>
            new Size((int)Math.Round(Picture.Width * height / (float)Picture.Height), height);

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Picture != null)
            {
                if (scaled == null || scaled.Size != ClientSize)
                {
                    scaled?.Dispose();
                    scaled = new Bitmap(Math.Max(1, Width), Math.Max(1, Height), System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
                    using (var g = Graphics.FromImage(scaled))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                        float sc = Math.Min(Width / (float)Picture.Width, Height / (float)Picture.Height);
                        g.DrawImage(Picture, 0, 0, Picture.Width * sc, Picture.Height * sc);
                    }
                }
                e.Graphics.DrawImageUnscaled(scaled, 0, 0);
                return;
            }
            var zf = Theme.Z(Font);
            var f = Link && hover ? new Font(zf, FontStyle.Underline) : zf;
            var text = ClientRectangle;
            if (PadX > 0)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = Theme.RoundedExact(new RectangleF(0, 0, Width - 1, Height - 1), Px(6)))
                using (var b = new SolidBrush(Color.FromArgb(150, 0, 0, 0)))
                    e.Graphics.FillPath(b, path);
                text.Inflate(-PadX, -PadY);
            }
            TextRenderer.DrawText(e.Graphics, Text, f, text, ForeColor, TextFormatFlags.WordBreak | TextFormatFlags.NoPadding);
            if (!ReferenceEquals(f, zf)) f.Dispose();
        }
    }

    /// <summary>A tile on the Play page: a black frame, the art (a big letter or icon) and a caption of up to two
    /// lines. Console tiles can be selected (a check mark); shortcut tiles open something.</summary>
    sealed class Tile : Control
    {
        static readonly Font Caption = Theme.Pick("Text Bold", 9f);
        static readonly Font OverlineFont = Theme.Pick("Text Regular", 10f);
        static readonly Font IconFont = Theme.SystemFont("Segoe MDL2 Assets", 40f);
        bool selected, hover;
        string title;
        readonly Fader hoverF, selF;
        public bool Selected { get => selected; set { if (selected == value) return; selected = value; if (IsHandleCreated && Visible) selF.To(value); else selF.Set(value); } }
        public string Title { get => title; set { title = value; Invalidate(); } }
        public string Glyph { get; }
        public bool IsIcon { get; }
        public string Overline { get; }

        public Tile(string glyph, string title, bool isIcon, string overline = null)
        {
            Glyph = glyph; this.title = title; IsIcon = isIcon; Overline = overline;
            hoverF = new Fader(this); selF = new Fader(this, 220);
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Color.Black;
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; hoverF.To(true); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; hoverF.To(false); base.OnMouseLeave(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e) => PaintTo(e.Graphics);

        // ---- the looks of the designs with their own arrangement: a card with a picture beside its text (showcase), or a
        // poster with the picture above it (dashboard, on a card of its own; library, on the page)

        public enum TileLook { Classic, Card, Poster }
        TileLook look;
        public TileLook Look
        {
            get => look;
            set
            {
                look = value;
                if (value != TileLook.Classic) { SetStyle(ControlStyles.SupportsTransparentBackColor, true); BackColor = Color.Transparent; }
                Invalidate();
            }
        }
        /// <summary>A poster drawn on a card of the design's surface color (else straight on the page).</summary>
        public bool OnSurface { get; set; }
        /// <summary>The small word over the title, in the accent (LAUNCHER, SAVES …).</summary>
        public string Kicker { get; set; }
        string sub;
        /// <summary>A line under the title.</summary>
        public string Sub { get => sub; set { sub = value; Invalidate(); } }
        /// <summary>Which part of the background picture the tile's art shows: 0 its left, 1 its right.</summary>
        public float Focus { get; set; } = 0.5f;
        Image source;
        Bitmap art;
        Size artFor;

        float zoom = 1.5f;
        /// <summary>The tile's own picture, for the art of the card and poster looks (a crop of it, made when first drawn):
        /// how far it is zoomed in, 1 for the whole height. The tile keeps it and disposes it.</summary>
        public void SetPicture(Image img, float zoom)
        {
            var old = source;
            source = img; this.zoom = zoom; art?.Dispose(); art = null;
            if (old != null && old != img) old.Dispose();
            if (look != TileLook.Classic) Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { art?.Dispose(); source?.Dispose(); art = null; source = null; }
            base.Dispose(disposing);
        }

        Bitmap Art(Size size)
        {
            if (source == null || size.Width <= 0 || size.Height <= 0) return null;
            if (art != null && artFor == size) return art;
            art?.Dispose();
            art = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(art))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                try
                {
                    // a close-up: a part of the picture, a different one for each tile
                    float aspect = size.Width / (float)size.Height;
                    float sh = source.Height / zoom, sw = sh * aspect;
                    if (sw > source.Width) { sw = source.Width; sh = sw / aspect; }
                    var src = new RectangleF((source.Width - sw) * Focus, (source.Height - sh) * 0.45f, sw, sh);
                    g.DrawImage(source, new Rectangle(Point.Empty, size), src, GraphicsUnit.Pixel);
                }
                catch { }
            }
            artFor = size;
            return art;
        }

        static readonly Font KickerFont = Theme.Pick("Text Bold", 7.5f);
        static readonly Font CardTitleFont = Theme.Pick("Text Bold", 10f);
        static readonly Font SmallIcon = Theme.SystemFont("Segoe MDL2 Assets", 17f);
        static readonly Font PosterIcon = Theme.SystemFont("Segoe MDL2 Assets", 26f);
        const TextFormatFlags One = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding;

        /// <summary>The tile's art: a crop of the picture (or a dark gradient), darkened, with its icon in the middle.</summary>
        void DrawArt(Graphics g, Rectangle r, float radius, Font icon, float hv)
        {
            using (var path = Theme.RoundedExact(r, radius))
            {
                var state = g.Save();
                g.SetClip(path);
                var pic = Art(r.Size);
                if (pic != null) g.DrawImageUnscaled(pic, r.X, r.Y);
                else using (var b = new LinearGradientBrush(r, Color.FromArgb(70, 70, 74), Color.FromArgb(24, 24, 26), 90f)) g.FillRectangle(b, r);
                using (var b = new SolidBrush(Color.FromArgb((int)(96 - 50 * hv), 0, 0, 0))) g.FillRectangle(b, r);
                g.Restore(state);
            }
            TextRenderer.DrawText(g, Glyph, Theme.Z(icon), r, Enabled ? Color.White : Color.FromArgb(150, 150, 150),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        void PaintCard(Graphics g)
        {
            float k = DeviceDpi / 96f * Theme.Zoom, hv = Enabled ? hoverF.Value : 0;
            var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
            using (var path = Theme.RoundedExact(r, 12 * k))
            using (var b = new SolidBrush(Anim.Mix(Color.FromArgb(205, 16, 16, 18), Color.FromArgb(228, 34, 34, 38), hv)))
            using (var pen = new Pen(Anim.Mix(Color.FromArgb(36, 255, 255, 255), Color.FromArgb(96, 255, 255, 255), hv), 1f))
            {
                g.FillPath(b, path);
                g.DrawPath(pen, path);
            }
            int pad = (int)(10 * k), th = Height - pad * 2, tw = (int)(th * 1.3f);
            DrawArt(g, new Rectangle(pad, pad, tw, th), 8 * k, SmallIcon, hv);
            int x = pad + tw + (int)(14 * k), w = Width - x - (int)(12 * k);
            int y = pad + (int)(2 * k);
            var kf = Theme.Z(KickerFont); var tf = Theme.Z(CardTitleFont); var sf = Theme.Z(Theme.Small);
            if (!string.IsNullOrEmpty(Kicker))
            {
                TextRenderer.DrawText(g, Kicker, kf, new Rectangle(x, y, w, (int)(16 * k)), Theme.Accent, One);
                y += TextRenderer.MeasureText(g, Kicker, kf, Size.Empty, TextFormatFlags.NoPadding).Height + (int)(4 * k);
            }
            int sh = string.IsNullOrEmpty(sub) ? 0 : TextRenderer.MeasureText(g, "Xg", sf, Size.Empty, TextFormatFlags.NoPadding).Height;
            int bottom = Height - pad - (sh > 0 ? sh + (int)(4 * k) : 0);
            TextRenderer.DrawText(g, title, tf, new Rectangle(x, y, w, Math.Max(0, bottom - y)), Enabled ? Color.White : Color.FromArgb(130, 130, 130),
                TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
            if (sh > 0)
                TextRenderer.DrawText(g, sub, sf, new Rectangle(x, Height - pad - sh, w, sh), Color.FromArgb(150, 150, 156), One);
        }

        void PaintPoster(Graphics g)
        {
            float k = DeviceDpi / 96f * Theme.Zoom, hv = Enabled ? hoverF.Value : 0;
            var kf = Theme.Z(KickerFont); var tf = Theme.Z(CardTitleFont); var sf = Theme.Z(Theme.Small);
            int lh(Font f) => TextRenderer.MeasureText(g, "Xg", f, Size.Empty, TextFormatFlags.NoPadding).Height;
            int gap = (int)(4 * k);
            int captionH = (OnSurface ? lh(kf) + gap + (int)(16 * k) : (int)(10 * k)) + lh(tf) + gap + lh(sf) + (int)(8 * k);
            Rectangle art;
            if (OnSurface)
            {
                var r = new RectangleF(0.5f, 0.5f, Width - 1, Height - 1);
                using (var path = Theme.RoundedExact(r, 12 * k))
                using (var b = new SolidBrush(Anim.Mix(Theme.Dialog, Theme.FieldHover, hv * 0.6f)))
                using (var pen = new Pen(Anim.Mix(Theme.DialogLine, Theme.Accent, hv * 0.7f), 1f))
                {
                    g.FillPath(b, path);
                    g.DrawPath(pen, path);
                }
                int m = (int)(8 * k);
                art = new Rectangle(m, m, Width - m * 2, Height - captionH - m);
                DrawArt(g, art, 8 * k, PosterIcon, hv);
            }
            else
            {
                art = new Rectangle((int)(1.5f * k), (int)(1.5f * k), Width - (int)(3 * k), Height - captionH);
                DrawArt(g, art, 14 * k, PosterIcon, hv);
                if (hv > 0.01f)
                    using (var path = Theme.RoundedExact(art, 14 * k))
                    using (var pen = new Pen(Color.FromArgb((int)(255 * hv), Theme.Accent), 2.5f * k))
                        g.DrawPath(pen, path);
                if (!string.IsNullOrEmpty(Kicker))
                {
                    var ks = TextRenderer.MeasureText(g, Kicker, kf, Size.Empty, TextFormatFlags.NoPadding);
                    var chip = new RectangleF(art.X + 10 * k, art.Y + 10 * k, ks.Width + 16 * k, ks.Height + 8 * k);
                    using (var path = Theme.RoundedExact(chip, chip.Height / 2))
                    using (var b = new SolidBrush(Color.White)) g.FillPath(b, path);
                    TextRenderer.DrawText(g, Kicker, kf, Rectangle.Round(chip), Color.FromArgb(17, 17, 17),
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
            }
            int x = OnSurface ? (int)(14 * k) : art.X + (int)(2 * k), w = Width - x - (int)(10 * k);
            int y = art.Bottom + (int)((OnSurface ? 12 : 10) * k);
            if (OnSurface && !string.IsNullOrEmpty(Kicker))
            {
                TextRenderer.DrawText(g, Kicker, kf, new Rectangle(x, y, w, lh(kf)), Theme.Accent, One);
                y += lh(kf) + gap;
            }
            TextRenderer.DrawText(g, title, tf, new Rectangle(x, y, w, lh(tf)), Enabled ? Theme.Heading : Theme.Disabled, One);
            y += lh(tf) + gap;
            if (!string.IsNullOrEmpty(sub))
                TextRenderer.DrawText(g, sub, sf, new Rectangle(x, y, w, lh(sf)), Theme.Muted, One);
        }

        /// <summary>Paints the tile (its top left at 0,0 of <paramref name="g"/>).</summary>
        public void PaintTo(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (look == TileLook.Card) { PaintCard(g); return; }
            if (look == TileLook.Poster) { PaintPoster(g); return; }
            float k = DeviceDpi / 96f * Theme.Zoom;
            float hv = Enabled ? hoverF.Value : 0, sv = selF.Value, lv = Math.Max(hv, sv);
            using (var black = new SolidBrush(Color.Black)) g.FillRectangle(black, 0, 0, Width, Height);
            int frame = (int)Math.Round(3 * k);
            int captionH = (int)Math.Round(40 * k);
            var art = new Rectangle(frame, frame, Width - frame * 2, Height - frame - captionH);
            using (var b = new LinearGradientBrush(art, Anim.Mix(Color.FromArgb(42, 42, 42), Color.FromArgb(64, 64, 64), lv),
                                                   Anim.Mix(Color.FromArgb(16, 16, 16), Color.FromArgb(24, 24, 24), lv), 90f))
                g.FillRectangle(b, art);

            var glyphColor = !Enabled ? Color.FromArgb(80, 80, 80)
                           : Anim.Mix(Anim.Mix(Color.FromArgb(160, 160, 160), Color.FromArgb(225, 225, 225), hv), Theme.Accent, sv);
            TextRenderer.DrawText(g, Glyph, IsIcon ? Theme.Z(IconFont) : Theme.Z(Theme.CardGlyph), art, glyphColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            if (Overline != null)
                TextRenderer.DrawText(g, Overline, Theme.Z(OverlineFont), new Rectangle(art.X, art.Bottom - (int)(30 * k), art.Width, (int)(20 * k)),
                    Color.FromArgb(120, 120, 120), TextFormatFlags.HorizontalCenter);

            if (sv > 0.01f)
            {
                float d = 24 * k * (0.6f + 0.4f * sv); // the check grows in
                var badge = new RectangleF(art.Right - d - 9 * k, art.Y + 9 * k, d, d);
                using (var b = new SolidBrush(Color.FromArgb((int)(255 * sv), Theme.Accent))) g.FillEllipse(b, badge);
                using (var pen = new Pen(Color.FromArgb((int)(255 * sv), Color.Black), 2f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(pen, new[]
                    {
                        new PointF(badge.X + d * 0.27f, badge.Y + d * 0.52f),
                        new PointF(badge.X + d * 0.44f, badge.Y + d * 0.68f),
                        new PointF(badge.X + d * 0.74f, badge.Y + d * 0.34f),
                    });
            }

            TextRenderer.DrawText(g, title, Theme.Z(Caption),
                new Rectangle((int)(12 * k), art.Bottom, Width - (int)(24 * k), captionH - frame),
                Enabled ? Color.White : Color.FromArgb(130, 130, 130),
                TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

            float border = hv * (1 - sv);
            if (border > 0.01f)
                using (var pen = new Pen(Color.FromArgb((int)(255 * border), 110, 110, 110), 2f) { Alignment = PenAlignment.Inset })
                    g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }

    /// <summary>A round, dark button with a chevron, to page through the tiles.</summary>
    sealed class ArrowButton : OverlayControl
    {
        public bool PointsLeft { get; }

        public ArrowButton(bool left) { PointsLeft = left; Cursor = Cursors.Hand; }

        /// <summary>See-through controls only show the parent through them, so the arrow over a cut-off tile
        /// would punch a hole in it: draw the tiles under the arrow first.</summary>
        protected override void OnPaintBackground(PaintEventArgs e)
        {
            base.OnPaintBackground(e);
            if (Parent == null) return;
            foreach (Control c in Parent.Controls)
            {
                if (c == this || !c.Visible || !(c is Tile tile) || !c.Bounds.IntersectsWith(Bounds)) continue;
                var state = e.Graphics.Save();
                e.Graphics.TranslateTransform(c.Left - Left, c.Top - Top);
                tile.PaintTo(e.Graphics);
                e.Graphics.Restore(state);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = DeviceDpi / 96f * Theme.Zoom, cx = Width / 2f, cy = Height / 2f, a = Width * 0.13f;
            using (var path = Theme.Rounded(new RectangleF(0, 0, Width - 1, Height - 1), 3 * k))
            using (var b = new SolidBrush(Anim.Mix(Color.FromArgb(165, 20, 20, 20), Color.FromArgb(220, 20, 20, 20), hoverF.Value)))
                g.FillPath(b, path);
            using (var pen = new Pen(Color.White, 2f * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, PointsLeft
                    ? new[] { new PointF(cx + a / 2, cy - a), new PointF(cx - a / 2, cy), new PointF(cx + a / 2, cy + a) }
                    : new[] { new PointF(cx - a / 2, cy - a), new PointF(cx + a / 2, cy), new PointF(cx - a / 2, cy + a) });
        }
    }

    /// <summary>The black column on the left: the mark, "My library" with the game and quick links, and the
    /// collapse button.</summary>
    sealed class Sidebar : Control
    {
        static readonly Font Header = Theme.Pick("Display Bold", 11f);
        static readonly Font RowFont = Theme.Pick("Text Regular", 9f);
        static readonly Font IconFont = Theme.SystemFont("Segoe MDL2 Assets", 15f);

        // Row 0 is the game; the others are quick links (icons from Segoe MDL2 Assets).
        static readonly string[] RowIcons = { null, "\uE74E", "\uE8A5", "\uE7FC", "\uE838", "\uE81C" };
        static readonly string[] RowTexts = { "Grand Theft Auto VI", L.T("Saves folder"), L.T("Open log"), L.T("Game folder"), L.T("Package folder"), L.T("Changelog") };

        Bitmap thumb;

        /// <summary>The game's own icon (symbol_logo.png in the larp folder); shown in place of the picture
        /// thumbnail when there is one.</summary>
        public Image Logo { get; set; }

        /// <summary>The game's picture. A small copy is kept, so painting never scales the full-size picture.</summary>
        public Image Thumb
        {
            set
            {
                thumb?.Dispose();
                thumb = null;
                thumbSource = value;
                Invalidate(RowRect(0));
            }
        }

        // The thumbnail is made from the picture when it is first drawn: the game's own icon is shown in its place
        // when there is one, and then it never is. Making it took a tenth of a second before the window showed.
        Image thumbSource;

        /// <summary>Called before the picture is read for the thumbnail (the picture may be busy on another thread).</summary>
        public Action BeforeThumb;

        void MakeThumb()
        {
            var value = thumbSource;
            thumbSource = null;
            if (value == null) return;
            BeforeThumb?.Invoke();
            float scale = 128f / Math.Min(value.Width, value.Height);
            var size = new Size(Math.Max(1, (int)(value.Width * scale)), Math.Max(1, (int)(value.Height * scale)));
            thumb = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppPArgb);
            using (var g = Graphics.FromImage(thumb))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.DrawImage(value, new Rectangle(Point.Empty, size));
            }
        }

        bool collapsed, toggleHover;
        int hoverRow = -1;
        readonly Fader[] rowF;
        readonly Fader toggleF;
        public bool Collapsed { get => collapsed; set { collapsed = value; Invalidate(); } }

        /// <summary>Which way the collapse button's arrow points: right (to open) when closed or closing.</summary>
        public bool ArrowRight { get; set; }
        public event EventHandler ToggleClicked;
        public event Action<int> RowClicked;

        public Sidebar()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Sidebar;
            rowF = new Fader[RowTexts.Length];
            for (int i = 0; i < rowF.Length; i++) { int row = i; rowF[i] = new Fader(this, () => RowRect(row)); }
            toggleF = new Fader(this, () => Rectangle.Inflate(ToggleRect, 4, 4));
        }

        void SetHover(int row, bool toggle)
        {
            for (int i = 0; i < rowF.Length; i++) rowF[i].To(i == row);
            toggleF.To(toggle);
            toggleHover = toggle; hoverRow = row;
        }

        float S(float v) => v * DeviceDpi / 96f * Theme.Zoom;

        /// <summary>Where the logo sits (in the sidebar, which is at the window's top left).</summary>
        public RectangleF MarkBounds => new RectangleF(S(36), S(43), S(40), S(40));

        /// <summary>Leaves the logo out (while the opening draws it on its way to that place).</summary>
        public bool HideMark { get; set; }

        bool showVersion;
        /// <summary>Ignition's version in small grey type under the logo (Settings > Launcher; off by default).</summary>
        public bool ShowVersion { get => showVersion; set { if (showVersion == value) return; showVersion = value; Invalidate(); } }
        static readonly string VersionText = "v" + GitHub.IgnitionVersionText;

        Rectangle ToggleRect => new Rectangle((int)S(36), Height - (int)S(62), (int)S(30), (int)S(30));
        // "My library" (the game) at 160, "Shortcuts" (the rest) at 252
        Rectangle RowRect(int i) => new Rectangle(0, (int)(i == 0 ? S(186) : S(278) + (i - 1) * S(50)), Width, (int)S(50));

        int RowAt(Point p)
        {
            for (int i = 0; i < RowTexts.Length; i++) if (RowRect(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool over = ToggleRect.Contains(e.Location);
            int row = RowAt(e.Location);
            if (over != toggleHover || row != hoverRow) SetHover(row, over);
            Cursor = over || row >= 0 ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { SetHover(-1, false); Cursor = Cursors.Default; base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                if (ToggleRect.Contains(e.Location)) ToggleClicked?.Invoke(this, EventArgs.Empty);
                else { int row = RowAt(e.Location); if (row >= 0) RowClicked?.Invoke(row); }
            }
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;

            // mark
            if (!HideMark)
            {
                Theme.DrawMark(g, MarkBounds);
                if (showVersion)
                {
                    // centred under the logo
                    var mb = MarkBounds;
                    var font = Theme.Z(Theme.Small);
                    var size = TextRenderer.MeasureText(g, VersionText, font, Size.Empty, TextFormatFlags.NoPadding);
                    TextRenderer.DrawText(g, VersionText, font, new Point((int)Math.Round(mb.X + (mb.Width - size.Width) / 2f), (int)Math.Round(mb.Bottom + S(7))),
                                          Theme.Muted, TextFormatFlags.NoPadding);
                }
            }

            if (!collapsed)
            {
                TextRenderer.DrawText(g, L.T("My library"), Theme.Z(Header), new Point((int)S(36), (int)S(158)), Theme.Text);
                TextRenderer.DrawText(g, L.T("Shortcuts"), Theme.Z(Header), new Point((int)S(36), (int)S(250)), Theme.Text);
            }
            // a thin line under the list
            float line = RowRect(RowTexts.Length - 1).Bottom + S(10);
            using (var pen = new Pen(Theme.SidebarLine, S(1))) g.DrawLine(pen, S(14), line, Width - S(14), line);

            for (int i = 0; i < RowTexts.Length; i++)
            {
                var row = RowRect(i);
                var icon = new Rectangle((int)S(36), row.Y + (int)S(9), (int)S(32), (int)S(32));
                bool game = i == 0;
                if (game)
                {
                    // the game: selected, with an accent bar and its picture
                    using (var b = new SolidBrush(Theme.Accent)) g.FillRectangle(b, 0, row.Y + S(8), S(3), row.Height - S(16));
                    if (Logo != null)
                    {
                        // fitted whole into the square, centred
                        float sc = Math.Min(icon.Width / (float)Logo.Width, icon.Height / (float)Logo.Height);
                        float lw = Logo.Width * sc, lh = Logo.Height * sc;
                        var mode = g.InterpolationMode;
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(Logo, icon.X + (icon.Width - lw) / 2, icon.Y + (icon.Height - lh) / 2, lw, lh);
                        g.InterpolationMode = mode;
                    }
                    else using (var clip = Theme.Rounded(icon, S(4)))
                    {
                        var state = g.Save();
                        g.SetClip(clip);
                        if (thumbSource != null) MakeThumb();
                        if (thumb != null) Theme.DrawCover(g, thumb, icon, 0.6f);
                        else using (var b = new SolidBrush(Color.FromArgb(232, 121, 43))) g.FillRectangle(b, icon);
                        g.Restore(state);
                        using (var pen = new Pen(Theme.Text, S(1.3f))) g.DrawPath(pen, clip);
                    }
                }
                else
                {
                    var ic = Anim.Mix(Anim.Mix(Theme.SidebarIdle, Theme.Text, 0.7f), Theme.Text, rowF[i].Value);
                    TextRenderer.DrawText(g, RowIcons[i], Theme.Z(IconFont), icon, ic,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                }
                if (!collapsed)
                {
                    var tc = game ? Theme.Text : Anim.Mix(Theme.SidebarIdle, Theme.Text, rowF[i].Value);
                    TextRenderer.DrawText(g, RowTexts[i], Theme.Z(RowFont),
                        new Rectangle((int)S(86), row.Y, Width - (int)S(96), row.Height), tc,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine); // cut off by the edge while the sidebar moves
                }
            }

            // collapse / expand
            var t = ToggleRect;
            var c = Anim.Mix(Theme.Muted, Theme.Text, toggleF.Value);
            using (var pen = new Pen(c, S(1.5f)))
            {
                g.DrawRectangle(pen, t.X, t.Y, t.Width, t.Height);
                float bar = t.X + t.Width * 0.30f;
                g.DrawLine(pen, bar, t.Y, bar, t.Bottom);
                float mx = t.X + t.Width * 0.66f, my = t.Y + t.Height / 2f, a = t.Width * 0.14f;
                if (ArrowRight) { g.DrawLine(pen, mx - a / 2, my - a, mx + a / 2, my); g.DrawLine(pen, mx + a / 2, my, mx - a / 2, my + a); }
                else { g.DrawLine(pen, mx + a / 2, my - a, mx - a / 2, my); g.DrawLine(pen, mx - a / 2, my, mx + a / 2, my + a); }
            }
        }
    }
}

namespace Ignition
{
    /// <summary>Minimize, maximize and close, drawn over the picture (the window has no title bar).</summary>
    sealed class CaptionButton : OverlayControl
    {
        public enum Kind { Minimize, Maximize, Close }
        public Kind Role { get; }
        public bool Maximized { get; set; }

        public CaptionButton(Kind role) { Role = role; }

        /// <summary>The lines' color: white on the picture, dark where the buttons sit on a light design's own background.</summary>
        public static Color Ink = Color.White;

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            float hv = hoverF.Value;
            if (hv > 0.01f)
                using (var b = new SolidBrush(Role == Kind.Close ? Color.FromArgb((int)(255 * hv), 220, 40, 40)
                                            : Ink.GetBrightness() < 0.5f ? Color.FromArgb((int)(28 * hv), 0, 0, 0) : Color.FromArgb((int)(70 * hv), 255, 255, 255)))
                    g.FillRectangle(b, ClientRectangle);
            float k = DeviceDpi / 96f * Theme.Zoom, s = 3.8f * k, cx = Width / 2f, cy = Height / 2f;
            using (var pen = new Pen(Role == Kind.Close && hv > 0.5f ? Color.White : Ink, 1.2f * k))
            {
                switch (Role)
                {
                    case Kind.Minimize: g.DrawLine(pen, cx - s, cy, cx + s, cy); break;
                    case Kind.Maximize:
                        if (Maximized)
                        {
                            g.DrawRectangle(pen, cx - s, cy - s + 3 * k, 2 * s - 3 * k, 2 * s - 3 * k);
                            g.DrawLines(pen, new[] { new PointF(cx - s + 3 * k, cy - s + 3 * k), new PointF(cx - s + 3 * k, cy - s), new PointF(cx + s, cy - s), new PointF(cx + s, cy + s - 3 * k), new PointF(cx + s - 3 * k, cy + s - 3 * k) });
                        }
                        else g.DrawRectangle(pen, cx - s, cy - s, 2 * s, 2 * s);
                        break;
                    case Kind.Close:
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        g.DrawLine(pen, cx - s, cy - s, cx + s, cy + s);
                        g.DrawLine(pen, cx + s, cy - s, cx - s, cy + s);
                        break;
                }
            }
        }
    }
}
