using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Interop;
using System.Windows.Markup;
using Microsoft.Win32;

namespace SwitchDesk {
    internal static class Theme {
        internal static string Mode { get; private set; }
        internal static bool IsDark { get; private set; }
        static ResourceDictionary activeDict;

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        static Theme() {
            Mode = "system";
            IsDark = DetectSystemDark();
        }

        internal static string Normalize(string value) {
            if (string.IsNullOrEmpty(value)) return "system";
            string lower = value.Trim().ToLowerInvariant();
            if (lower == "light" || lower == "dark" || lower == "system") return lower;
            return "system";
        }

        internal static bool DetectSystemDark() {
            try {
                object val = Registry.GetValue(
                    @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                    "AppsUseLightTheme", 1);
                if (val is int) return (int)val == 0;
            } catch {}
            return false;
        }

        internal static void SetMode(string mode) {
            Mode = Normalize(mode);
            IsDark = Mode == "dark" || (Mode == "system" && DetectSystemDark());
        }

        internal static void Apply(Window window) {
            string res = IsDark ? "AppleDark.xaml" : "AppleLight.xaml";
            ResourceDictionary next;
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(res)) {
                next = (ResourceDictionary)XamlReader.Load(stream);
            }
            var dicts = window.Resources.MergedDictionaries;
            if (activeDict != null) dicts.Remove(activeDict);
            dicts.Insert(0, next);
            activeDict = next;
            ApplyTitleBar(window);
        }

        internal static void ApplyTitleBar(Window window) {
            if (window == null) return;
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            if (hwnd == IntPtr.Zero) {
                window.SourceInitialized -= OnSourceInit;
                window.SourceInitialized += OnSourceInit;
                return;
            }
            try {
                int build = Environment.OSVersion.Version.Build;
                int dark = IsDark ? 1 : 0;
                if (build >= 18985) DwmSetWindowAttribute(hwnd, 20, ref dark, 4);
                else if (build >= 17763) DwmSetWindowAttribute(hwnd, 19, ref dark, 4);
                if (build >= 22000) {
                    int round = 2; // DWMWCP_ROUND
                    DwmSetWindowAttribute(hwnd, 33, ref round, 4);
                }
            } catch {}
        }

        static void OnSourceInit(object sender, EventArgs e) {
            var w = sender as Window;
            if (w != null) ApplyTitleBar(w);
        }
    }

    internal sealed class AppleMenuColors : ProfessionalColorTable {
        Color Bg { get { return Theme.IsDark ? Color.FromArgb(38, 38, 40) : Color.FromArgb(252, 252, 253); } }
        Color Border { get { return Theme.IsDark ? Color.FromArgb(62, 255, 255, 255) : Color.FromArgb(210, 210, 215); } }
        Color Sep { get { return Theme.IsDark ? Color.FromArgb(46, 255, 255, 255) : Color.FromArgb(228, 228, 232); } }

        public override Color ToolStripDropDownBackground { get { return Bg; } }
        public override Color MenuBorder { get { return Border; } }
        public override Color ImageMarginGradientBegin { get { return Bg; } }
        public override Color ImageMarginGradientMiddle { get { return Bg; } }
        public override Color ImageMarginGradientEnd { get { return Bg; } }
        public override Color SeparatorDark { get { return Sep; } }
        public override Color SeparatorLight { get { return Color.Transparent; } }
        public override Color MenuItemBorder { get { return Color.Transparent; } }
        public override Color MenuItemSelected { get { return Color.Transparent; } }
    }

    // Apple macOS Sequoia styled menu renderer for the System Tray menu.
    internal sealed class AppleMenuRenderer : ToolStripProfessionalRenderer {
        internal AppleMenuRenderer() : base(new AppleMenuColors()) {
            RoundedEdges = false;
        }

        Color Accent { get { return Theme.IsDark ? Color.FromArgb(10, 132, 255) : Color.FromArgb(0, 122, 255); } }
        Color TextColor { get { return Theme.IsDark ? Color.FromArgb(245, 245, 247) : Color.FromArgb(29, 29, 31); } }
        Color DisabledColor { get { return Theme.IsDark ? Color.FromArgb(110, 110, 115) : Color.FromArgb(142, 142, 147); } }
        Color ShortcutColor { get { return Theme.IsDark ? Color.FromArgb(161, 161, 166) : Color.FromArgb(110, 110, 115); } }

        static GraphicsPath Round(RectangleF r, float radius) {
            GraphicsPath p = new GraphicsPath();
            float d = Math.Min(Math.Min(r.Width, r.Height), radius * 2);
            if (d <= 1) { p.AddRectangle(r); return p; }
            p.AddArc(r.Left, r.Top, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) {
            e.Graphics.Clear(Theme.IsDark ? Color.FromArgb(38, 38, 40) : Color.FromArgb(252, 252, 253));
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) {
            var r = new Rectangle(0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
            Color border = Theme.IsDark ? Color.FromArgb(62, 255, 255, 255) : Color.FromArgb(212, 212, 216);
            using (var pen = new Pen(border, 1)) e.Graphics.DrawRectangle(pen, r);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e) {
            var item = e.Item;
            if (!item.Selected || !item.Enabled) return;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var rect = new RectangleF(5, 1, item.Width - 10, item.Height - 2);
            using (var path = Round(rect, 6))
            using (var brush = new SolidBrush(Accent)) g.FillPath(brush, path);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e) {
            var g = e.Graphics;
            var oldHint = g.TextRenderingHint;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var item = e.Item as ToolStripMenuItem;
            bool sel = e.Item.Selected && e.Item.Enabled;
            Color color = !e.Item.Enabled ? DisabledColor : sel ? Color.White : TextColor;
            if (item != null && !string.IsNullOrEmpty(e.Text) && e.Text == item.ShortcutKeyDisplayString) {
                color = sel ? Color.FromArgb(230, 255, 255, 255) : ShortcutColor;
            }
            using (var fmt = new StringFormat(StringFormatFlags.NoWrap)) {
                fmt.LineAlignment = StringAlignment.Center;
                fmt.Trimming = StringTrimming.EllipsisCharacter;
                bool right = (e.TextFormat & TextFormatFlags.Right) == TextFormatFlags.Right;
                fmt.Alignment = right ? StringAlignment.Far : StringAlignment.Near;
                var rect = new RectangleF(e.TextRectangle.X, 0, e.TextRectangle.Width, e.Item.Height);
                using (var brush = new SolidBrush(color)) {
                    g.DrawString(e.Text, e.TextFont, brush, rect, fmt);
                }
            }
            g.TextRenderingHint = oldHint;
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e) {
            int y = e.Item.Height / 2;
            Color sep = Theme.IsDark ? Color.FromArgb(44, 255, 255, 255) : Color.FromArgb(228, 228, 232);
            using (var pen = new Pen(sep, 1)) e.Graphics.DrawLine(pen, 12, y, e.Item.Width - 12, y);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e) {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool sel = e.Item.Selected && e.Item.Enabled;
            Color c = sel ? Color.White : Accent;
            int cx = 14;
            int cy = e.Item.Height / 2;
            using (var pen = new Pen(c, 1.8f)) {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, new[] {
                    new System.Drawing.Point(cx - 4, cy),
                    new System.Drawing.Point(cx - 1, cy + 3),
                    new System.Drawing.Point(cx + 4, cy - 3)
                });
            }
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e) {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            bool sel = e.Item.Selected && e.Item.Enabled;
            Color c = !e.Item.Enabled ? DisabledColor : sel ? Color.White : ShortcutColor;
            int cx = e.ArrowRectangle.Left + e.ArrowRectangle.Width / 2;
            int cy = e.ArrowRectangle.Top + e.ArrowRectangle.Height / 2;
            using (var pen = new Pen(c, 1.5f)) {
                pen.StartCap = LineCap.Round; pen.EndCap = LineCap.Round; pen.LineJoin = LineJoin.Round;
                g.DrawLines(pen, new[] {
                    new System.Drawing.Point(cx - 2, cy - 4),
                    new System.Drawing.Point(cx + 2, cy),
                    new System.Drawing.Point(cx - 2, cy + 4)
                });
            }
        }
    }
}
