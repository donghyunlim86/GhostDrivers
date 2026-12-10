// Windows 11 Fluent 테마 엔진
//   · 라이트/다크 자동 전환 (Windows 설정을 따라감)
//   · Windows 강조색 적용, Mica 배경, 제목 표시줄을 앱 화면과 하나로 합치기
// 색상 값 자체는 Theme.Light.xaml / Theme.Dark.xaml 에 있습니다.
// 사용: 창 생성 직후 Fluent.Attach(window) 한 번 호출.
using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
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
        static ResourceDictionary currentTheme;

        // 설정 › 앱 테마: "" (Windows 설정을 따름), "light", "dark"
        public static string Choice = "";

        public static bool IsDark { get; private set; }
        public static bool MicaEnabled { get; private set; }

        // ── 연결 ─────────────────────────────────────────

        public static void Attach(Window w)
        {
            window = w;

            // 제목 표시줄을 없애고 앱 화면이 창 맨 위까지 차지하게 함 (위쪽 48px 은 끌어서 창 이동)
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
                ApplyBackground();
                IntPtr hwnd = new WindowInteropHelper(w).Handle;
                HideSystemCaptionButtons(hwnd);

                HwndSource source = HwndSource.FromHwnd(hwnd);
                if (source != null)
                    source.AddHook(WndProc);
            };

            w.StateChanged += (s, e) =>
            {
                FixMaximizedPadding();
                UpdateMaxGlyph();
            };

            WireCaptionButtons();

            // Windows 설정에서 라이트/다크·강조색을 바꾸면 바로 따라감
            SystemEvents.UserPreferenceChanged += (s, e) =>
            {
                bool themeMayHaveChanged =
                    e.Category == UserPreferenceCategory.General ||
                    e.Category == UserPreferenceCategory.VisualStyle ||
                    e.Category == UserPreferenceCategory.Color;
                if (themeMayHaveChanged)
                    w.Dispatcher.BeginInvoke(new Action(ApplyTheme));
            };

            ApplyTheme();
        }

        // ── 테마 적용 ────────────────────────────────────

        public static void ApplyTheme()
        {
            IsDark = Choice == "" ? ReadAppsUseDark() : Choice == "dark";
            LoadTheme(IsDark);
            ApplyBackground();
        }

        // 창 배경. 창이 만들어진 뒤에야 Mica 를 켤 수 있음.
        static void ApplyBackground()
        {
            IntPtr hwnd = new WindowInteropHelper(window).Handle;
            MicaEnabled = false;
            if (hwnd != IntPtr.Zero)
            {
                int dark = IsDark ? 1 : 0;
                DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, 4);

                // Mica 는 Windows 11 22H2(빌드 22621) 부터
                if (Environment.OSVersion.Version.Build >= 22621)
                {
                    // WPF 가 칠하는 배경을 투명하게 해야 뒤의 Mica 가 비침
                    HwndSource source = HwndSource.FromHwnd(hwnd);
                    if (source != null && source.CompositionTarget != null)
                        source.CompositionTarget.BackgroundColor = Colors.Transparent;

                    int backdrop = DWMSBT_MAINWINDOW;
                    MicaEnabled = DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, 4) == 0;
                }
            }

            // Mica 가 없으면(Windows 10 등) 단색 배경
            window.Background = MicaEnabled
                ? Brushes.Transparent
                : (Brush)currentTheme["SolidBackgroundFillColorBaseBrush"];
        }

        // 미리보기/테스트용: Windows 설정과 상관없이 테마를 강제로 지정 (Mica 없이 단색 배경)
        public static void ForceTheme(bool dark)
        {
            IsDark = dark;
            ResourceDictionary theme = LoadTheme(dark);
            window.Background = (Brush)theme["SolidBackgroundFillColorBaseBrush"];
        }

        // 테마 사전을 읽어 강조색을 입힌 뒤, 창의 이전 테마 사전과 바꿔 끼움
        static ResourceDictionary LoadTheme(bool dark)
        {
            ResourceDictionary theme = LoadDictionary(dark ? "Theme.Dark.xaml" : "Theme.Light.xaml");
            ApplyAccent(theme, dark);

            if (currentTheme != null)
                window.Resources.MergedDictionaries.Remove(currentTheme);
            window.Resources.MergedDictionaries.Insert(0, theme);
            currentTheme = theme;
            return theme;
        }

        // exe 옆에 같은 이름의 .xaml 이 있으면 그것을 우선 사용 (빌드 없이 색 고쳐 보기용)
        public static ResourceDictionary LoadDictionary(string name)
        {
            string external = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name);
            Stream stream = File.Exists(external)
                ? File.OpenRead(external)
                : Assembly.GetExecutingAssembly().GetManifestResourceStream(name);
            using (stream)
                return (ResourceDictionary)XamlReader.Load(stream);
        }

        // ── 창 조절 버튼 ─────────────────────────────────
        // 창 버튼은 MainWindow.xaml 의 MinButton / MaxButton / CloseButton 이 직접 그림

        static Button FindButton(string name)
        {
            return window.FindName(name) as Button;
        }

        // Mica 때문에 프레임을 창 전체로 넓히면 Windows 가 기본 창 버튼을 또 그림 → WS_SYSMENU 를 빼서 숨김
        static void HideSystemCaptionButtons(IntPtr hwnd)
        {
            const int GWL_STYLE = -16;
            const int WS_SYSMENU = 0x80000;
            SetWindowLong(hwnd, GWL_STYLE, GetWindowLong(hwnd, GWL_STYLE) & ~WS_SYSMENU);
        }

        static void WireCaptionButtons()
        {
            Button min = FindButton("MinButton");
            Button max = FindButton("MaxButton");
            Button close = FindButton("CloseButton");

            if (min != null)
                min.Click += (s, e) => SystemCommands.MinimizeWindow(window);
            if (close != null)
                close.Click += (s, e) => SystemCommands.CloseWindow(window);
            if (max != null)
                max.Click += (s, e) => ToggleMaximize();
        }

        static void ToggleMaximize()
        {
            if (window.WindowState == WindowState.Maximized)
                SystemCommands.RestoreWindow(window);
            else
                SystemCommands.MaximizeWindow(window);
        }

        // Segoe Fluent Icons 글자:  = 이전 크기로,  = 최대화
        static void UpdateMaxGlyph()
        {
            Button max = FindButton("MaxButton");
            if (max != null)
                max.Content = window.WindowState == WindowState.Maximized ? "" : "";
        }

        // 최대화하면 창 가장자리가 화면 밖으로 살짝 나가므로 그만큼 안쪽 여백을 줌
        static void FixMaximizedPadding()
        {
            FrameworkElement root = window.Content as FrameworkElement;
            if (root == null)
                return;

            Thickness border = SystemParameters.WindowResizeBorderThickness;
            root.Margin = window.WindowState == WindowState.Maximized
                ? new Thickness(border.Left + 2, border.Top + 2, border.Right + 2, border.Bottom + 2)
                : new Thickness(0);
        }

        // ── 스냅 레이아웃 ────────────────────────────────
        // 최대화 버튼을 HTMAXBUTTON 으로 알려야 Windows 11 스냅 레이아웃이 뜹니다.
        // 이렇게 하면 버튼이 마우스 이벤트를 못 받으므로 hover/pressed 상태를 Tag 로 대신 전달.

        static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            const int WM_NCHITTEST = 0x84;
            const int WM_NCLBUTTONDOWN = 0xA1;
            const int WM_NCLBUTTONUP = 0xA2;
            const int WM_NCMOUSELEAVE = 0x2A2;
            const int HTMAXBUTTON = 9;

            Button max = FindButton("MaxButton");
            if (max == null)
                return IntPtr.Zero;

            switch (msg)
            {
                case WM_NCHITTEST:
                    if (IsPointerOver(max, lParam))
                    {
                        if (!"pressed".Equals(max.Tag))
                            max.Tag = "hover";
                        handled = true;
                        return new IntPtr(HTMAXBUTTON);
                    }
                    max.Tag = null;
                    break;

                case WM_NCLBUTTONDOWN:
                    if (wParam.ToInt32() == HTMAXBUTTON)
                    {
                        max.Tag = "pressed";
                        handled = true;
                    }
                    break;

                case WM_NCLBUTTONUP:
                    if (wParam.ToInt32() == HTMAXBUTTON)
                    {
                        max.Tag = null;
                        handled = true;
                        ToggleMaximize();
                    }
                    break;

                case WM_NCMOUSELEAVE:
                    max.Tag = null;
                    break;
            }
            return IntPtr.Zero;
        }

        // lParam 에 담긴 화면 좌표(아래 16비트 = x, 위 16비트 = y)가 요소 위인지
        static bool IsPointerOver(FrameworkElement element, IntPtr lParam)
        {
            if (!element.IsVisible)
                return false;

            int packed = unchecked((int)lParam.ToInt64());
            Point screen = new Point((short)(packed & 0xFFFF), (short)((packed >> 16) & 0xFFFF));
            try
            {
                Point p = element.PointFromScreen(screen);
                return p.X >= 0 && p.Y >= 0 && p.X < element.ActualWidth && p.Y < element.ActualHeight;
            }
            catch
            {
                return false;
            }
        }

        // ── 강조색 ───────────────────────────────────────

        static void ApplyAccent(ResourceDictionary theme, bool dark)
        {
            Color[] palette = ReadAccentPalette();
            Color light3 = palette[0];
            Color light2 = palette[1];
            Color dark1 = palette[4];
            Color dark2 = palette[5];
            Color dark3 = palette[6];

            // 다크 테마엔 밝은 강조색, 라이트 테마엔 어두운 강조색 (Windows 11 규칙)
            Color fill = dark ? light2 : dark1;

            theme["AccentFillColorDefaultBrush"] = SolidBrush(fill);
            theme["AccentFillColorSecondaryBrush"] = SolidBrush(WithAlpha(fill, 0xE6));
            theme["AccentFillColorTertiaryBrush"] = SolidBrush(WithAlpha(fill, 0xCC));
            theme["AccentTextFillColorPrimaryBrush"] = SolidBrush(dark ? light3 : dark2);
            theme["AccentTextFillColorSecondaryBrush"] = SolidBrush(dark ? light3 : dark3);
            theme["AccentTextFillColorTertiaryBrush"] = SolidBrush(dark ? light2 : dark1);

            // 입력창 포커스 시 아래쪽 강조선
            LinearGradientBrush focused = theme["TextControlElevationBorderFocusedBrush"] as LinearGradientBrush;
            if (focused != null)
            {
                focused = focused.Clone();
                focused.GradientStops[0].Color = fill;
                theme["TextControlElevationBorderFocusedBrush"] = Freeze(focused);
            }
        }

        // 레지스트리의 AccentPalette: Light3, Light2, Light1, Accent, Dark1, Dark2, Dark3 순서로 RGBA 4바이트씩
        static Color[] ReadAccentPalette()
        {
            // 값이 없을 때 쓰는 Windows 기본 파랑
            Color[] fallback =
            {
                Color.FromRgb(0x99, 0xEB, 0xFF),
                Color.FromRgb(0x4C, 0xC2, 0xFF),
                Color.FromRgb(0x00, 0x91, 0xF8),
                Color.FromRgb(0x00, 0x78, 0xD4),
                Color.FromRgb(0x00, 0x67, 0xC0),
                Color.FromRgb(0x00, 0x3E, 0x92),
                Color.FromRgb(0x00, 0x1A, 0x68)
            };

            try
            {
                const string accentKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent";
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(accentKey))
                {
                    byte[] bytes = key == null ? null : key.GetValue("AccentPalette") as byte[];
                    if (bytes == null || bytes.Length < 28)
                        return fallback;

                    Color[] palette = new Color[7];
                    for (int i = 0; i < 7; i++)
                        palette[i] = Color.FromRgb(bytes[i * 4], bytes[i * 4 + 1], bytes[i * 4 + 2]);
                    return palette;
                }
            }
            catch
            {
                return fallback;
            }
        }

        // AppsUseLightTheme = 0 이면 다크 모드
        static bool ReadAppsUseDark()
        {
            try
            {
                const string personalizeKey = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(personalizeKey))
                {
                    object value = key == null ? null : key.GetValue("AppsUseLightTheme");
                    return value is int && (int)value == 0;
                }
            }
            catch
            {
                return false;
            }
        }

        static Brush SolidBrush(Color color)
        {
            return Freeze(new SolidColorBrush(color));
        }

        static Brush Freeze(Brush brush)
        {
            if (brush.CanFreeze)
                brush.Freeze();
            return brush;
        }

        static Color WithAlpha(Color color, byte alpha)
        {
            return Color.FromArgb(alpha, color.R, color.G, color.B);
        }

        // ── Windows API ──────────────────────────────────

        const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
        const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
        const int DWMSBT_MAINWINDOW = 2;   // Mica

        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
        static extern int GetWindowLong(IntPtr hwnd, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")]
        static extern int SetWindowLong(IntPtr hwnd, int index, int value);

        [DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    }
}
