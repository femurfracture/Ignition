// The Online tab: AmericasM's public servers (AmericasM.cs) as cards, each with Join. A page of the window rather than a
// card over it: the picture goes on behind the title and fades into the window's own color, where the servers are. The
// list is read when the tab is shown and with Refresh, never on its own.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Ignition
{
    sealed class OnlinePage : Panel
    {
        readonly HeroPanel scene;
        readonly Action<string> log, openUrl;
        readonly Func<bool> gameRunning;
        readonly PillButton refresh, get;
        readonly StayPanel host;
        readonly ServerCards cards;
        string count = "", note, empty = L.T("Looking for servers…");
        bool loading, loaded, installed, arranging;
        DateTime loadedAt;
        int players, head, textW;

        /// <summary>The space at the left and at the right, so the page lines up with the rest of its design.</summary>
        public int Inset { get; set; }
        public int InsetRight { get; set; }
        /// <summary>The page says its own name (the library's big title says it there).</summary>
        public bool ShowTitle { get; set; } = true;

        static readonly Font TitleFont = Theme.Display(30f);

        int S(float v) => (int)Math.Round(v * DeviceDpi / 96f * Theme.Zoom);

        public OnlinePage(HeroPanel scene, Action<string> log, Func<bool> gameRunning, Action<string> openUrl)
        {
            this.scene = scene; this.log = log; this.gameRunning = gameRunning; this.openUrl = openUrl;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Window;
            refresh = new PillButton(L.T("Refresh"), false, 9.75f);
            get = new PillButton(L.T("Get AmericasM"), true, 9.75f) { Visible = false };
            refresh.Click += (s, e) => Reload();
            get.Click += (s, e) => this.openUrl(AmericasM.DownloadPage);
            cards = new ServerCards();
            cards.Join += Join;
            host = new StayPanel { AutoScroll = true, BackColor = Theme.Window };
            host.HandleCreated += (s, e) => { try { SetWindowTheme(host.Handle, Theme.Light ? "Explorer" : "DarkMode_Explorer", null); } catch { } };
            host.Controls.Add(cards);
            Controls.AddRange(new Control[] { refresh, get, host });
        }

        [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);

        /// <summary>Each time the tab is shown: the servers as they are now (a list read just before is kept).</summary>
        public void Opened()
        {
            note = null;
            ShowInstalled();
            if (loaded && DateTime.UtcNow - loadedAt < TimeSpan.FromSeconds(15)) Arrange(); else Reload();
        }

        void ShowInstalled()
        {
            installed = AmericasM.Installed();
            cards.CanJoin = installed;
            get.Visible = !installed;
        }

        string About => installed
            ? L.T("AmericasM is a separate multiplayer program. Join opens it on the server you pick. It uses the game and port set up in AmericasM, not the ones here.")
            : L.T("AmericasM is a separate multiplayer program, and it isn't on this PC. Install it from its website, then press Refresh.");

        void Reload()
        {
            if (loading || IsDisposed) return;
            if (!IsHandleCreated) CreateHandle();
            loading = true;
            note = null;
            refresh.Enabled = false;
            ShowInstalled();
            Arrange();
            Task.Run(() => AmericasM.Fetch()).ContinueWith(t =>
            {
                string error = t.IsFaulted ? t.Exception.GetBaseException().Message : null;
                if (IsDisposed || !IsHandleCreated) return;
                BeginInvoke((Action)(() =>
                {
                    loading = false;
                    refresh.Enabled = true;
                    if (error != null)
                    {
                        // the servers read before stay
                        log?.Invoke("multiplayer: " + error);
                        string say = L.T("Couldn't load the server list. Check your connection and press Refresh.");
                        if (loaded) note = say; else empty = say;
                    }
                    else
                    {
                        loaded = true; loadedAt = DateTime.UtcNow;
                        cards.Items = t.Result;
                        players = t.Result.Sum(s => s.Players);
                        count = t.Result.Count == 0 ? "" : L.F("Servers: {0}  ·  Playing: {1}", t.Result.Count, players);
                        empty = t.Result.Count > 0 ? "" : L.T("No servers are open right now.");
                    }
                    Arrange();
                }));
            });
        }

        void Join(OnlineServer s)
        {
            if (gameRunning()) note = L.T("Close the game first, then join.");
            else
            {
                try
                {
                    AmericasM.Join(s);
                    log?.Invoke("multiplayer: opened AmericasM on " + s.Id);
                    note = L.F("Opening AmericasM: {0}", s.Name);
                }
                catch (Exception ex)
                {
                    log?.Invoke("multiplayer: " + ex.Message);
                    note = L.T("Couldn't open AmericasM. Open it once from its shortcut, then try again.");
                }
            }
            Arrange();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Arrange(); }

        const TextFormatFlags Wrap = TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
        const TextFormatFlags Line = TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;

        // the header, from the top: the name, the count of servers and players, and a line or two of text
        int TitleTop => ShowTitle ? S(34) : 0;
        int CountTop => ShowTitle ? TitleTop + Theme.Z(TitleFont).Height + S(8) : S(10);
        int TextTop => CountTop + Theme.Z(Theme.BodyBold).Height + S(8);

        public void Arrange()
        {
            if (arranging || Width <= 0 || Height <= 0) return;
            arranging = true;
            try
            {
                int W = Width - Inset - InsetRight, x = Inset + W, bh = S(38);
                foreach (var b in installed ? new[] { refresh } : new[] { refresh, get })
                {
                    b.Size = new Size(b.TextWidth + S(48), bh);
                    x -= b.Width; b.Location = new Point(x, ShowTitle ? CountTop - S(20) : S(2)); x -= S(10);
                }
                textW = Math.Max(S(200), Math.Min(S(760), x - S(24) - Inset));
                // room for two lines, so the servers don't move when the text changes
                int two = Theme.Z(Theme.Body).Height * 2;
                head = TextTop + Math.Max(two, TextRenderer.MeasureText(note ?? About, Theme.Z(Theme.Body), new Size(textW, 0), Wrap).Height) + S(20);
                int bar = SystemInformation.VerticalScrollBarWidth;
                // the scroll bar goes in the space at the right, when there is some
                int over = Math.Min(InsetRight, bar + S(10));
                host.Bounds = new Rectangle(Inset, head, W + over, Math.Max(S(60), Height - head));
                cards.Width = W;
                if (cards.HeightNeeded + S(28) > host.Height && over < bar) cards.Width = W - bar;
                cards.Height = Math.Max(1, cards.HeightNeeded + S(28));
                host.Visible = empty.Length == 0;
            }
            finally { arranging = false; }
            Invalidate();
            refresh.Invalidate(); get.Invalidate();
        }

        /// <summary>The picture behind the page moved on: the part of it that shows is drawn again.</summary>
        public void SceneChanged()
        {
            if (!ShowTitle) return;
            Invalidate(new Rectangle(0, 0, Width, head));
            refresh.Invalidate(); get.Invalidate();
        }

        protected override void OnPaintBackground(PaintEventArgs e)
        {
            var g = e.Graphics;
            using (var b = new SolidBrush(Theme.Window)) g.FillRectangle(b, e.ClipRectangle);
            if (!ShowTitle || head <= 0 || e.ClipRectangle.Y >= head) return;
            // the picture just as it is above the page's edge, fading into the window's color behind the text
            var top = new Rectangle(0, 0, Width, head);
            scene.PaintPart(g, new Rectangle(Location, top.Size));
            using (var b = new LinearGradientBrush(new Rectangle(0, -1, Width, head + 1), Color.Transparent, Theme.Window, 90f))
            {
                Color At(float a) => Color.FromArgb((int)(255 * a), Theme.Window);
                b.InterpolationColors = new ColorBlend
                {
                    Colors = new[] { At(0), At(0.62f), At(0.86f), At(0.96f), At(1) },
                    Positions = new[] { 0f, 0.22f, 0.45f, 0.7f, 1f },
                };
                g.FillRectangle(b, top);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            int x = Inset, y = CountTop;
            if (ShowTitle)
                TextRenderer.DrawText(g, Theme.Case(L.T("Multiplayer")), Theme.Z(TitleFont), new Rectangle(x - S(2), TitleTop, textW, Theme.Z(TitleFont).Height + 2), Theme.Heading, Line);
            var bold = Theme.Z(Theme.BodyBold);
            if (count.Length > 0)
            {
                // a dot, green while someone plays
                int d = S(8);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var b = new SolidBrush(players > 0 ? Theme.Good : Theme.Label)) g.FillEllipse(b, x, y + (bold.Height - d) / 2f, d, d);
                TextRenderer.DrawText(g, count, bold, new Rectangle(x + d + S(8), y, textW, bold.Height + 2), Theme.Heading, Line);
            }
            TextRenderer.DrawText(g, note ?? About, Theme.Z(Theme.Body), new Rectangle(x, TextTop, textW, head - TextTop), note != null ? Theme.Heading : Theme.DialogText, Wrap);
            if (empty.Length > 0)
                TextRenderer.DrawText(g, empty, bold, new Rectangle(x, head, Width - Inset - InsetRight, S(60)), Theme.DialogText, Wrap);
        }
    }

    /// <summary>The servers as cards, in as many columns as fit: the name, its players, what it says about itself, its
    /// version and tags, and Join.</summary>
    sealed class ServerCards : Control
    {
        List<OnlineServer> items = new List<OnlineServer>();
        int hot = -1; // the card under the pointer
        bool onJoin, canJoin;
        public event Action<OnlineServer> Join;

        public ServerCards()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Window;
        }

        public List<OnlineServer> Items { get => items; set { items = value ?? new List<OnlineServer>(); hot = -1; Invalidate(); } }
        public bool CanJoin { get => canJoin; set { if (canJoin == value) return; canJoin = value; Invalidate(); } }

        static readonly Font NameFont = Theme.Pick("Text Bold", 11.25f);
        static readonly Font TagFont = Theme.Pick("Text Medium", 7.5f);

        float K => DeviceDpi / 96f * Theme.Zoom;
        int P(float v) => (int)(v * K);
        int Gap => P(14);
        int Pad => P(18);
        int ButtonH => P(34);
        int Columns => Math.Max(1, Math.Min(3, (Width + Gap) / (P(360) + Gap)));
        int CardW => (Width - (Columns - 1) * Gap) / Columns;
        int CardH => Pad + Theme.Z(NameFont).Height + P(6) + Theme.Z(Theme.Small).Height * 2 + P(14) + ButtonH + Pad;

        public int HeightNeeded => items.Count == 0 ? 0 : (items.Count + Columns - 1) / Columns * (CardH + Gap) - Gap;

        Rectangle CardRect(int i) => new Rectangle(i % Columns * (CardW + Gap), i / Columns * (CardH + Gap), CardW, CardH);

        /// <summary>Every card's button is as wide as the wider of its two labels.</summary>
        Rectangle ButtonRect(Rectangle card)
        {
            int Wide(string s) => TextRenderer.MeasureText(Theme.Case(L.T(s)), Theme.Z(Theme.BodyBold)).Width;
            int w = Math.Max(P(104), Math.Max(Wide("Join"), Wide("Server full")) + P(24));
            return new Rectangle(card.Right - Pad - w, card.Bottom - Pad - ButtonH, w, ButtonH);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = -1;
            for (int i = 0; i < items.Count && h < 0; i++) if (CardRect(i).Contains(e.Location)) h = i;
            bool j = h >= 0 && canJoin && !items[h].Full && ButtonRect(CardRect(h)).Contains(e.Location);
            if (h != hot || j != onJoin)
            {
                if (hot >= 0) Invalidate(CardRect(hot));
                hot = h; onJoin = j;
                if (hot >= 0) Invalidate(CardRect(hot));
                Cursor = j ? Cursors.Hand : Cursors.Default;
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { hot = -1; onJoin = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (onJoin && hot >= 0 && e.Button == MouseButtons.Left) Join?.Invoke(items[hot]);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = K;
            Font name = Theme.Z(NameFont), small = Theme.Z(Theme.Small), bold = Theme.Z(Theme.BodyBold), tag = Theme.Z(TagFont);
            const TextFormatFlags One = TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            const TextFormatFlags Size1 = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix; // measured with an ellipsis, a text comes out as short as the ellipsis
            const TextFormatFlags Mid = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
            for (int i = 0; i < items.Count; i++)
            {
                var r = CardRect(i);
                if (!e.ClipRectangle.IntersectsWith(r)) continue;
                var s = items[i];
                bool h = i == hot, can = canJoin && !s.Full;
                using (var path = Theme.Rounded(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1, r.Height - 1), 10 * k))
                using (var b = new SolidBrush(Theme.Dialog))
                using (var pen = new Pen(h ? Theme.Accent : Theme.DialogLine, 1f))
                { g.FillPath(b, path); g.DrawPath(pen, path); }

                // the name, and the players at the right
                int x = r.X + Pad, y = r.Y + Pad, w = r.Width - Pad * 2;
                string on = s.MaxPlayers > 0 ? s.Players + " / " + s.MaxPlayers : s.Players.ToString();
                int cw = TextRenderer.MeasureText(g, on, name, Size.Empty, Size1).Width;
                TextRenderer.DrawText(g, on, name, new Rectangle(r.Right - Pad - cw, y, cw + 2, name.Height + 2), s.Players > 0 ? Theme.Good : Theme.Label, One);
                TextRenderer.DrawText(g, s.Name, name, new Rectangle(x, y, w - cw - P(16), name.Height + 2), Theme.Heading, One);
                y += name.Height + P(6);
                TextRenderer.DrawText(g, s.Description, small, new Rectangle(x, y, w, small.Height * 2 + P(5)), Theme.DialogText,
                    TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

                // Join: filled on the card under the pointer
                var button = ButtonRect(r);
                using (var path = Theme.Rounded(new RectangleF(button.X + 0.5f, button.Y + 0.5f, button.Width - 1, button.Height - 1), button.Height / 2f))
                {
                    bool lit = can && h;
                    using (var b = new SolidBrush(lit ? (onJoin ? Theme.PrimaryHover : Theme.Primary) : Theme.Field)) g.FillPath(b, path);
                    if (!lit) using (var pen = new Pen(Theme.FieldLine, 1.2f * k)) g.DrawPath(pen, path);
                    TextRenderer.DrawText(g, Theme.Case(s.Full ? L.T("Server full") : L.T("Join")), bold, button, !can ? Theme.Disabled : lit ? Theme.OnPrimary : Theme.FieldText, Mid);
                }

                // the version and the tags beside it, as many as fit
                int tx = x, th = tag.Height + P(8), ty = button.Y + (button.Height - th) / 2;
                foreach (string f in new[] { s.Version.Length > 0 ? "v" + s.Version : "", s.Whitelist ? L.T("whitelist") : "" }.Concat(s.Tags).Where(f => f.Length > 0))
                {
                    int tw = TextRenderer.MeasureText(g, f, tag, Size.Empty, Size1).Width + P(16);
                    if (tx + tw > button.X - P(12)) break;
                    var box = new Rectangle(tx, ty, tw, th);
                    using (var path = Theme.Rounded(box, 5 * k))
                    using (var b = new SolidBrush(Theme.Field)) g.FillPath(b, path);
                    TextRenderer.DrawText(g, f, tag, box, Theme.Label, Mid);
                    tx += tw + P(6);
                }
            }
        }
    }
}
