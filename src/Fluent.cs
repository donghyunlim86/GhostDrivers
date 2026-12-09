// Windows 11 Fluent 테마 엔진: 라이트/다크 전환, Windows 강조색 적용, Mica 배경, 제목 표시줄 통합.
// 색상 값 자체는 Theme.Light.xaml / Theme.Dark.xaml 에 있습니다.
using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shell;
using Microsoft.Win32;

namespace GhostDrivers
{
    static class Fluent
    {
        static Window window;
        static ResourceDictionary current;
        public static bool IsDark { get; private set; }
        public static bool MicaEnabled { get; private set; }

        public static void Attach(Window w)
        {
            window = w;
            WindowChrome.SetWindowChrome(w, new WindowChrome
            {
                CaptionHeight = 48,
                GlassFrameThickness = new Thickness(-1),
                ResizeBorderThickness = new Thickness(6),
                CornerRadius = new CornerRadius(0),
                UseAeroCaptionButtons = false
            });
            w.SourceInitialized += (s, e) =>
            {
                ApplyTheme();
                IntPtr hwnd = new WindowInteropHelper(w).Handle;
                // Mica 때문에 프레임을 창 전체로 넓히면 Windows가 기본 창 버튼을 또 그림 → WS_SYSMENU 제거로 숨김
                // (창 버튼은 MainWindow.xaml 의 MinButton/MaxButton/CloseButton 이 담당)
                const int GWL_STYLE = -16, WS_SYSMENU = 0x80000;
                SetWindowLong(hwnd, GWL_STYLE, GetWindowLong(hwnd, GWL_STYLE) & ~WS_SYSMENU);
                HwndSource src = HwndSource.FromHwnd(hwnd);
                if (src != null) src.AddHook(WndProc);
            };
            w.StateChanged += (s, e) => { FixMaximizedPadding(); UpdateMaxGlyph(); };
            WireCaptionButtons();
            SystemEvents.UserPreferenceChanged += (s, e) =>
            {
                if (e.Category == UserPreferenceCategory.General || e.Category == UserPreferenceCategory.VisualStyle || e.Category == UserPreferenceCategory.Color)
                    w.Dispatcher.BeginInvoke(new Action(ApplyTheme));
            };
            ApplyTheme();
        }

        public static void ApplyTheme()
        {
            IsDark = ReadAppsUseDark();
            ResourceDictionary dict = LoadDictionary(IsDark ? "Theme.Dark.xaml" : "Theme.Light.xaml");
            ApplyAccent(dict, IsDark);

            if (current != null) window.Resources.MergedDictionaries.Remove(current);
            window.Resources.MergedDictionaries.Insert(0, dict);
            current = dict;

            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            MicaEnabled = false;
            if (hwnd != IntPtr.Zero)
            {
                int dark = IsDark ? 1 : 0;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, 4);
                if (Environment.OSVersion.Version.Build >= 22621)
                {
                    HwndSource src = HwndSource.FromHwnd(hwnd);
                    if (src != null && src.CompositionTarget != null) src.CompositionTarget.BackgroundColor = Colors.Transparent;
                    int backdrop = DWMSBT_MAINWINDOW;
                    MicaEnabled = DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, 4) == 0;
                }
            }
            // Mica 가 없으면(Windows 10 등) 단색 배경
            window.Background = MicaEnabled ? Brushes.Transparent : (Brush)dict["SolidBackgroundFillColorBaseBrush"];
        }

        // ── 창 조절 버튼 ─────────────────────────────

        static System.Windows.Controls.Button Btn(string name) { return window.FindName(name) as System.Windows.Controls.Button; }

        static void WireCaptionButtons()
        {
            System.Windows.Controls.Button min = Btn("MinButton"), max = Btn("MaxButton"), close = Btn("CloseButton");
            if (min != null) min.Click += (s, e) => SystemCommands.MinimizeWindow(window);
            if (close != null) close.Click += (s, e) => SystemCommands.CloseWindow(window);
            if (max != null) max.Click += (s, e) => ToggleMaximize();
        }

        static void ToggleMaximize()
        {
            if (window.WindowState == WindowState.Maximized) SystemCommands.RestoreWindow(window);
            else SystemCommands.MaximizeWindow(window);
        }

        static void UpdateMaxGlyph()
        {
            System.Windows.Controls.Button max = Btn("MaxButton");
            if (max != null) max.Content = window.WindowState == WindowState.Maximized ? "" : "";
        }

        // 최대화 버튼을 HTMAXBUTTON 으로 알려야 Windows 11 스냅 레이아웃이 뜹니다.
        static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WM_NCHITTEST = 0x84, WM_NCLBUTTONDOWN = 0xA1, WM_NCLBUTTONUP = 0xA2, WM_NCMOUSELEAVE = 0x2A2, HTMAXBUTTON = 9;
            System.Windows.Controls.Button max = Btn("MaxButton");
            if (max == null) return IntPtr.Zero;
            switch (msg)
            {
                case WM_NCHITTEST:
                    if (IsOver(max, lParam))
                    {
                        if (!"pressed".Equals(max.Tag)) max.Tag = "hover";
                        handled = true;
                        return new IntPtr(HTMAXBUTTON);
                    }
                    max.Tag = null;
                    break;
                case WM_NCLBUTTONDOWN:
                    if (wParam.ToInt32() == HTMAXBUTTON) { max.Tag = "pressed"; handled = true; }
                    break;
                case WM_NCLBUTTONUP:
                    if (wParam.ToInt32() == HTMAXBUTTON) { max.Tag = null; handled = true; ToggleMaximize(); }
                    break;
                case WM_NCMOUSELEAVE:
                    max.Tag = null;
                    break;
            }
            return IntPtr.Zero;
        }

        static bool IsOver(FrameworkElement el, IntPtr lParam)
        {
            if (!el.IsVisible) return false;
            int v = unchecked((int)lParam.ToInt64());
            Point screen = new Point((short)(v & 0xFFFF), (short)((v >> 16) & 0xFFFF));
            try
            {
                Point p = el.PointFromScreen(screen);
                return p.X >= 0 && p.Y >= 0 && p.X < el.ActualWidth && p.Y < el.ActualHeight;
            }
            catch { return false; }
        }

        static void FixMaximizedPadding()
        {
            FrameworkElement root = window.Content as FrameworkElement;
            if (root == null) return;
            Thickness t = SystemParameters.WindowResizeBorderThickness;
            double pad = SystemParameters.WindowNonClientFrameThickness.Left > 0 ? 0 : 0;
            root.Margin = window.WindowState == WindowState.Maximized
                ? new Thickness(t.Left + 2 + pad, t.Top + 2 + pad, t.Right + 2 + pad, t.Bottom + 2 + pad)
                : new Thickness(0);
        }

        static ResourceDictionary LoadDictionary(string name)
        {
            string external = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name);
            Stream s = File.Exists(external) ? File.OpenRead(external) : Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
            using (s) return (ResourceDictionary)XamlReader.Load(s);
        }

        // ── 강조색 ───────────────────────────────────
        // AccentPalette: Light3, Light2, Light1, Accent, Dark1, Dark2, Dark3 (RGBA 4바이트씩)
        static void ApplyAccent(ResourceDictionary d, bool dark)
        {
            Color[] p = ReadAccentPalette();
            Color light2 = p[1], light3 = p[0], dark1 = p[4], dark2 = p[5], dark3 = p[6];
            Color fill = dark ? light2 : dark1;

            d["AccentFillColorDefaultBrush"] = Freeze(new SolidColorBrush(fill));
            d["AccentFillColorSecondaryBrush"] = Freeze(new SolidColorBrush(WithAlpha(fill, 0xE6)));
            d["AccentFillColorTertiaryBrush"] = Freeze(new SolidColorBrush(WithAlpha(fill, 0xCC)));
            d["AccentTextFillColorPrimaryBrush"] = Freeze(new SolidColorBrush(dark ? light3 : dark2));
            d["AccentTextFillColorSecondaryBrush"] = Freeze(new SolidColorBrush(dark ? light3 : dark3));
            d["AccentTextFillColorTertiaryBrush"] = Freeze(new SolidColorBrush(dark ? light2 : dark1));

            // 입력창 포커스 시 아래쪽 강조선
            LinearGradientBrush focused = d["TextControlElevationBorderFocusedBrush"] as LinearGradientBrush;
            if (focused != null)
            {
                focused = focused.Clone();
                focused.GradientStops[0].Color = fill;
                d["TextControlElevationBorderFocusedBrush"] = Freeze(focused);
            }
        }

        static Brush Freeze(Brush b) { if (b.CanFreeze) b.Freeze(); return b; }
        static Color WithAlpha(Color c, byte a) { return Color.FromArgb(a, c.R, c.G, c.B); }

        static Color[] ReadAccentPalette()
        {
            Color[] fallback =
            {
                Color.FromRgb(0x99, 0xEB, 0xFF), Color.FromRgb(0x4C, 0xC2, 0xFF), Color.FromRgb(0x00, 0x91, 0xF8),
                Color.FromRgb(0x00, 0x78, 0xD4), Color.FromRgb(0x00, 0x67, 0xC0), Color.FromRgb(0x00, 0x3E, 0x92),
                Color.FromRgb(0x00, 0x1A, 0x68)
            };
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent"))
                {
                    byte[] b = k == null ? null : k.GetValue("AccentPalette") as byte[];
                    if (b == null || b.Length < 28) return fallback;
                    Color[] r = new Color[7];
                    for (int i = 0; i < 7; i++) r[i] = Color.FromRgb(b[i * 4], b[i * 4 + 1], b[i * 4 + 2]);
                    return r;
                }
            }
            catch { return fallback; }
        }

        static bool ReadAppsUseDark()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    object v = k == null ? null : k.GetValue("AppsUseLightTheme");
                    return v is int && (int)v == 0;
                }
            }
            catch { return false; }
        }

        // 미리보기/테스트용: 강제로 테마 지정
        public static void ForceTheme(bool dark)
        {
            IsDark = dark;
            ResourceDictionary dict = LoadDictionary(dark ? "Theme.Dark.xaml" : "Theme.Light.xaml");
            ApplyAccent(dict, dark);
            if (current != null) window.Resources.MergedDictionaries.Remove(current);
            window.Resources.MergedDictionaries.Insert(0, dict);
            current = dict;
            window.Background = (Brush)dict["SolidBackgroundFillColorBaseBrush"];
        }

        const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
        const int DWMSBT_MAINWINDOW = 2;   // Mica

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] static extern int SetWindowLong(IntPtr h, int i, int v);

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    }
}
