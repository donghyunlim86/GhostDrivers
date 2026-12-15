using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;

namespace GhostDrivers
{
    // 각 탭 오른쪽 위의 "Windows 에서는 이렇게 보임" 예시.
    // 진짜 Windows 11 창처럼 보이도록 시스템 아이콘(장치 관리자 클래스 아이콘, 폴더, 앱)을 그대로 가져와 그림.
    // 창 자체는 라이트 테마 고정 (장치 관리자는 원래 라이트만 있음).
    static class Examples
    {
        public const double MinWidth = 400;
        const double MinScale = 0.75;       // 조금 모자라면 숨기지 않고 이만큼까지 줄여서 보여 줌 (제목이 긴 독일어 등)
        public const double MaxWidth = 600;
        const double MinTitleWidth = 240;   // 제목 아래 설명이 너무 좁게 꺾이지 않도록
        const double Height = 184;

        static readonly Brush Text = Rgb(0x1B, 0x1B, 0x1B);
        static readonly Brush Secondary = Rgb(0x5D, 0x5D, 0x5D);
        static readonly Brush Select = Rgb(0xCC, 0xE8, 0xFF);
        static readonly Brush Line = Rgb(0xE5, 0xE5, 0xE5);

        // 장치 관리자 클래스 GUID
        const string DisplayClass = "{4d36e968-e325-11ce-bfc1-08002be10318}";
        const string NetClass = "{4d36e972-e325-11ce-bfc1-08002be10318}";
        const string CdClass = "{4d36e965-e325-11ce-bfc1-08002be10318}";
        const string PortsClass = "{4d36e978-e325-11ce-bfc1-08002be10318}";
        const string ComputerClass = "{4d36e966-e325-11ce-bfc1-08002be10318}";

        public static FrameworkElement Devices()
        {
            StackPanel tree = new StackPanel();
            tree.Children.Add(TreeRow(0, true, ClassIcon(ComputerClass), "DESKTOP-PC", false, false));
            tree.Children.Add(TreeRow(1, true, ClassIcon(DisplayClass), Loc.T("Class.Display"), false, false));
            tree.Children.Add(TreeRow(2, null, ClassIcon(DisplayClass), "NVIDIA GeForce GTX 1060 6GB", true, false));
            tree.Children.Add(TreeRow(2, null, ClassIcon(DisplayClass), "NVIDIA GeForce RTX 4070", false, false));
            tree.Children.Add(TreeRow(1, true, ClassIcon(NetClass), Loc.T("Class.Net"), false, false));
            tree.Children.Add(TreeRow(2, null, ClassIcon(NetClass), "Intel(R) Wi-Fi 6 AX200 160MHz", true, false));
            tree.Children.Add(TreeRow(2, null, ClassIcon(NetClass), "Realtek USB GbE Family Controller", true, false));
            tree.Children.Add(TreeRow(2, null, ClassIcon(NetClass), "Realtek PCIe GbE Family Controller", false, false));
            return Window(DeviceManagerTitle(), tree);
        }

        public static FrameworkElement Renumber()
        {
            StackPanel tree = new StackPanel();
            tree.Children.Add(TreeRow(0, true, ClassIcon(ComputerClass), "DESKTOP-PC", false, false));
            tree.Children.Add(TreeRow(1, true, ClassIcon(NetClass), Loc.T("Class.Net"), false, false));
            tree.Children.Add(TreeRow(2, null, ClassIcon(NetClass), "Realtek PCIe GbE Family Controller", true, false));
            tree.Children.Add(TreeRow(2, null, ClassIcon(NetClass), "Realtek PCIe GbE Family Controller #2", false, true));
            tree.Children.Add(TreeRow(2, null, ClassIcon(NetClass), "Intel(R) Wi-Fi 6 AX200 160MHz", true, false));
            tree.Children.Add(TreeRow(2, null, ClassIcon(NetClass), "Intel(R) Wi-Fi 6 AX200 160MHz #2", false, false));
            tree.Children.Add(TreeRow(1, false, ClassIcon(DisplayClass), Loc.T("Class.Display"), false, false));
            return Window(DeviceManagerTitle(), tree);
        }

        // 남은 필터 때문에 경고가 뜬 DVD 드라이브, 앞 번호가 예약돼 있어 COM8 이 된 USB 장치
        public static FrameworkElement Traces()
        {
            StackPanel tree = new StackPanel();
            tree.Children.Add(TreeRow(0, true, ClassIcon(ComputerClass), "DESKTOP-PC", false, false));
            tree.Children.Add(TreeRow(1, true, ClassIcon(CdClass), Loc.T("Class.CDROM"), false, false));
            tree.Children.Add(TreeRow(2, null, ClassIcon(CdClass), "HL-DT-ST DVDRAM GH24NSD1", false, true, true));
            tree.Children.Add(TreeRow(1, true, ClassIcon(PortsClass), Loc.T("Class.Ports"), false, false));
            tree.Children.Add(TreeRow(2, null, ClassIcon(PortsClass), "USB Serial Port (COM8)", false, true));
            tree.Children.Add(TreeRow(1, false, ClassIcon(DisplayClass), Loc.T("Class.Display"), false, false));
            tree.Children.Add(TreeRow(1, false, ClassIcon(NetClass), Loc.T("Class.Net"), false, false));
            return Window(DeviceManagerTitle(), tree);
        }

        // 설정 › 앱 › 설치된 앱
        public static FrameworkElement Apps()
        {
            CultureInfo culture = Culture();
            StackPanel page = new StackPanel();
            page.Margin = new Thickness(18, 12, 14, 0);

            StackPanel crumb = new StackPanel();
            crumb.Orientation = Orientation.Horizontal;
            crumb.Children.Add(Label(Loc.T("ExApps"), 17, Secondary, FontWeights.SemiBold));
            TextBlock chevron = Glyph("\uE76C", 9, Secondary);
            chevron.Margin = new Thickness(9, 3, 9, 0);
            chevron.VerticalAlignment = VerticalAlignment.Center;
            crumb.Children.Add(chevron);
            crumb.Children.Add(Label(Loc.T("ExInstalledApps"), 17, Text, FontWeights.SemiBold));
            page.Children.Add(crumb);

            string[][] apps =
            {
                new[] { "Intel(R) Rapid Storage Technology", "17.8.0.1065", "Intel Corporation", "2019-07-02", "38.6MB" },
                new[] { "Realtek Audio Driver", "6.0.9088.1", "Realtek Semiconductor Corp.", "2021-01-07", "301MB" },
                new[] { "NVIDIA PhysX System Software 9.21.0713", "9.21.0713", "NVIDIA Corporation", "2021-02-18", "412MB" },

                new[] { "AMD Chipset Software", "4.03.03.431", "Advanced Micro Devices, Inc.", "2022-04-11", "86.2MB" },
            };
            for (int i = 0; i < apps.Length; i++)
            {
                string[] app = apps[i];
                Border card = new Border();
                card.Background = Brushes.White;
                card.BorderBrush = Rgb(0xE8, 0xE8, 0xE8);
                card.BorderThickness = new Thickness(1);
                card.CornerRadius = new CornerRadius(4);
                card.Margin = new Thickness(0, i == 0 ? 10 : 3, 0, 0);
                card.Padding = new Thickness(12, 7, 8, 7);

                Grid row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                Image icon = new Image();
                icon.Source = StockIcon(SIID_APPLICATION, false);
                icon.Width = 18;
                icon.Height = 18;
                icon.Margin = new Thickness(0, 0, 11, 0);
                icon.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(icon);

                StackPanel text = new StackPanel();
                Grid.SetColumn(text, 1);
                TextBlock name = Label(app[0], 11.5, Text, FontWeights.Normal);
                name.TextTrimming = TextTrimming.CharacterEllipsis;
                text.Children.Add(name);
                string date = DateTime.ParseExact(app[3], "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString(culture.DateTimeFormat.ShortDatePattern, culture);
                TextBlock meta = Label(app[1] + "  |  " + app[2] + "  |  " + date, 9.5, Secondary, FontWeights.Normal);
                meta.TextTrimming = TextTrimming.CharacterEllipsis;
                text.Children.Add(meta);
                row.Children.Add(text);

                TextBlock size = Label(app[4], 11, Secondary, FontWeights.Normal);
                size.VerticalAlignment = VerticalAlignment.Center;
                size.Margin = new Thickness(10, 0, 12, 0);
                Grid.SetColumn(size, 2);
                row.Children.Add(size);

                TextBlock more = Glyph("\uE712", 12, Text);
                more.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(more, 3);
                row.Children.Add(more);

                card.Child = row;
                page.Children.Add(card);
            }
            return Window(null, page, Rgb(0xF3, 0xF3, 0xF3));
        }

        // 탐색기: C:\Windows\System32\DriverStore\FileRepository (같은 드라이버의 옛 버전 폴더가 여럿)
        public static FrameworkElement Drivers()
        {
            CultureInfo culture = Culture();
            StackPanel page = new StackPanel();

            // 주소 표시줄
            Border address = new Border();
            address.Background = Rgb(0xF7, 0xF9, 0xFC);
            address.BorderBrush = Line;
            address.BorderThickness = new Thickness(0, 0, 0, 1);
            address.Padding = new Thickness(10, 6, 10, 6);
            Border box = new Border();
            box.Background = Brushes.White;
            box.BorderBrush = Rgb(0xE3, 0xE3, 0xE3);
            box.BorderThickness = new Thickness(1);
            box.CornerRadius = new CornerRadius(4);
            box.Padding = new Thickness(8, 3, 8, 4);
            StackPanel path = new StackPanel();
            path.Orientation = Orientation.Horizontal;
            foreach (string part in new[] { "\u00B7\u00B7\u00B7", "System32", "DriverStore", "FileRepository" })
            {
                TextBlock chevron = Glyph("\uE76C", 8, Secondary);
                chevron.Margin = new Thickness(path.Children.Count == 0 ? 0 : 9, 2, 9, 0);
                chevron.VerticalAlignment = VerticalAlignment.Center;
                path.Children.Add(chevron);
                path.Children.Add(Label(part, 12, Text, FontWeights.Normal));
            }
            box.Child = path;
            address.Child = box;
            address.Margin = new Thickness(0, 0, 0, 6);
            page.Children.Add(address);

            // 열 이름과 '파일 폴더'는 언어별 공식 표기를 확인하지 못해 넣지 않음

            object[][] folders =
            {
                new object[] { "nv_dispsi.inf_amd64_8f3b2c1d9e0a4f57", new DateTime(2023, 3, 12, 15, 41, 0), true },
                new object[] { "nv_dispsi.inf_amd64_1a7e9d40c2b6f813", new DateTime(2024, 9, 2, 9, 18, 0), true },
                new object[] { "nv_dispsi.inf_amd64_c45d02e7b91f6a38", new DateTime(2026, 11, 20, 8, 40, 0), false },
                new object[] { "rt640x64.inf_amd64_5b0f8e2a7d13c946", new DateTime(2023, 6, 18, 21, 5, 0), true },
                new object[] { "rt640x64.inf_amd64_e2c79a1f40db8357", new DateTime(2026, 10, 5, 12, 54, 0), false },
                new object[] { "heci.inf_amd64_b14e7d902fa5c836", new DateTime(2022, 8, 30, 10, 27, 0), true },
            };
            string pattern = culture.DateTimeFormat.ShortDatePattern + " " + culture.DateTimeFormat.ShortTimePattern;
            foreach (object[] folder in folders)
            {
                Grid row = Columns();
                Border back = new Border();
                back.Margin = new Thickness(6, 0, 6, 1);
                back.CornerRadius = new CornerRadius(3);
                if ((bool)folder[2]) back.Background = Select;
                Grid.SetColumnSpan(back, 2);
                row.Children.Add(back);

                DockPanel name = new DockPanel();
                Image icon = new Image();
                icon.Source = StockIcon(SIID_FOLDER, true);
                icon.Width = 16;
                icon.Height = 16;
                icon.Margin = new Thickness(0, 0, 6, 0);
                name.Children.Add(icon);
                TextBlock label = Label((string)folder[0], 12, Text, FontWeights.Normal);
                label.TextTrimming = TextTrimming.CharacterEllipsis;
                name.Children.Add(label);
                AddCell(row, 0, name);
                AddCell(row, 1, Label(((DateTime)folder[1]).ToString(pattern, culture), 12, Secondary, FontWeights.Normal));
                page.Children.Add(row);
            }
            return Window(null, page);
        }

        // 모든 탭의 예시를 같은 폭으로: 가장 긴 제목 옆에 남는 공간에 맞춤.
        // MinWidth 보다 좁으면 MinWidth 로 그린 뒤 줄이고, MinScale 보다 더 줄여야 하면 모두 숨김.
        // 제목 아래 설명은 개수에 따라 길이가 바뀌므로 계산에 넣지 않고, 길면 줄을 바꿈.
        public static void Fit(IList<ContentControl> slots)
        {
            double titleWidth = MinTitleWidth, pageWidth = 0, gap = 0;
            foreach (ContentControl slot in slots)
            {
                Grid header = (Grid)slot.Parent;
                FrameworkElement page = (FrameworkElement)header.Parent;
                FrameworkElement area = (FrameworkElement)page.Parent;
                pageWidth = area.ActualWidth - page.Margin.Left - page.Margin.Right;   // 숨은 탭도 폭은 같음
                gap = slot.Margin.Left + 16;

                UIElement title = ((StackPanel)header.Children[0]).Children[0];
                title.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                titleWidth = Math.Max(titleWidth, title.DesiredSize.Width);
            }
            if (pageWidth <= 0) return;

            double width = Math.Floor(Math.Min(MaxWidth, pageWidth - titleWidth - gap));
            double scale = width >= MinWidth ? 1 : width / MinWidth;
            bool show = scale >= MinScale;
            foreach (ContentControl slot in slots)
            {
                Border holder = slot.Content as Border;
                slot.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                if (holder == null || !show) continue;
                ((FrameworkElement)holder.Child).Width = Math.Max(width, MinWidth);
                holder.LayoutTransform = scale < 1 ? (Transform)new ScaleTransform(scale, scale) : Transform.Identity;
            }
        }

        // ── 창 틀 ────────────────────────────────────────

        static FrameworkElement DeviceManagerTitle()
        {
            Grid bar = new Grid();
            bar.Height = 30;
            StackPanel left = new StackPanel();
            left.Orientation = Orientation.Horizontal;
            left.Margin = new Thickness(10, 0, 0, 0);
            Image icon = new Image();
            icon.Source = ClassIcon(ComputerClass);
            icon.Width = 16;
            icon.Height = 16;
            icon.VerticalAlignment = VerticalAlignment.Center;
            left.Children.Add(icon);
            TextBlock title = Label(Loc.T("ExDeviceManager"), 12, Text, FontWeights.Normal);
            title.Margin = new Thickness(8, 0, 0, 1);
            title.VerticalAlignment = VerticalAlignment.Center;
            left.Children.Add(title);
            bar.Children.Add(left);

            StackPanel buttons = new StackPanel();
            buttons.Orientation = Orientation.Horizontal;
            buttons.HorizontalAlignment = HorizontalAlignment.Right;
            foreach (string glyph in new[] { "\uE921", "\uE922", "\uE8BB" })
            {
                TextBlock button = Glyph(glyph, 10, Text);
                button.Width = 46;
                button.TextAlignment = TextAlignment.Center;
                button.VerticalAlignment = VerticalAlignment.Center;
                buttons.Children.Add(button);
            }
            bar.Children.Add(buttons);
            return bar;
        }

        static FrameworkElement Window(FrameworkElement title, FrameworkElement content, Brush background = null)
        {
            DockPanel inside = new DockPanel();
            inside.LastChildFill = true;
            if (title != null)
            {
                DockPanel.SetDock(title, Dock.Top);
                inside.Children.Add(title);
                Border rule = new Border();
                rule.Height = 1;
                rule.Background = Line;
                DockPanel.SetDock(rule, Dock.Top);
                inside.Children.Add(rule);
                content.Margin = new Thickness(4, 4, 0, 0);
            }
            inside.Children.Add(content);

            // 아래쪽은 잘린 것처럼 흐려지게
            LinearGradientBrush fade = new LinearGradientBrush();
            fade.StartPoint = new Point(0, 0);
            fade.EndPoint = new Point(0, 1);
            fade.GradientStops.Add(new GradientStop(Colors.Black, 0.86));
            fade.GradientStops.Add(new GradientStop(Colors.Transparent, 1));

            Border clip = new Border();
            clip.CornerRadius = new CornerRadius(8);
            clip.Background = background ?? Brushes.White;
            clip.Child = inside;
            clip.ClipToBounds = true;

            Border frame = new Border();
            frame.Width = MaxWidth;
            frame.Height = Height;
            frame.CornerRadius = new CornerRadius(8);
            frame.BorderBrush = Rgb(0xD9, 0xD9, 0xD9);
            frame.BorderThickness = new Thickness(1);
            frame.Background = background ?? Brushes.White;
            frame.Child = clip;
            frame.OpacityMask = fade;
            frame.SnapsToDevicePixels = true;
            frame.SetResourceReference(TextBlock.FontFamilyProperty, "BodyFont");
            TextOptions.SetTextFormattingMode(frame, TextFormattingMode.Display);

            DropShadowEffect shadow = new DropShadowEffect();
            shadow.BlurRadius = 18;
            shadow.ShadowDepth = 3;
            shadow.Direction = 270;
            shadow.Opacity = 0.16;
            Border holder = new Border();
            holder.Child = frame;
            holder.Effect = shadow;
            holder.IsHitTestVisible = false;
            holder.Focusable = false;
            return holder;
        }

        // 장치 관리자 트리 한 줄. expanded: true 펼침, false 접힘, null 끝 항목
        static FrameworkElement TreeRow(int level, bool? expanded, ImageSource icon, string text, bool ghost, bool selected, bool warning = false)
        {
            StackPanel row = new StackPanel();
            row.Orientation = Orientation.Horizontal;
            row.Height = 19;

            TextBlock chevron = Glyph(expanded == true ? "\uE70D" : expanded == false ? "\uE76C" : "", 8, Secondary);
            chevron.Width = 16;
            chevron.TextAlignment = TextAlignment.Center;
            chevron.VerticalAlignment = VerticalAlignment.Center;
            chevron.Margin = new Thickness(6 + level * 19, 0, 2, 0);
            row.Children.Add(chevron);

            Image image = new Image();
            image.Source = icon;
            image.Width = 16;
            image.Height = 16;
            image.VerticalAlignment = VerticalAlignment.Center;
            if (ghost) image.Opacity = 0.45;   // 숨겨진 장치는 아이콘만 흐리게 (장치 관리자와 같음)
            Grid icons = new Grid();
            icons.Children.Add(image);
            if (warning)
            {
                // 문제 있는 장치의 노란 경고 표시
                Image mark = new Image();
                mark.Source = StockIcon(SIID_WARNING, true);
                mark.Width = 11;
                mark.Height = 11;
                mark.HorizontalAlignment = HorizontalAlignment.Right;
                mark.VerticalAlignment = VerticalAlignment.Bottom;
                mark.Margin = new Thickness(0, 0, -3, 0);
                icons.Children.Add(mark);
            }
            row.Children.Add(icons);

            Border label = new Border();
            label.Margin = new Thickness(4, 0, 0, 0);
            label.Padding = new Thickness(2, 0, 3, 1);
            label.VerticalAlignment = VerticalAlignment.Center;
            if (selected)
            {
                label.Background = Select;
                label.BorderBrush = Rgb(0x99, 0xD1, 0xFF);
                label.BorderThickness = new Thickness(1);
            }
            label.Child = Label(text, 12, Text, FontWeights.Normal);
            row.Children.Add(label);
            return row;
        }

        static Grid Columns()
        {
            Grid grid = new Grid();
            grid.Height = 22;
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(142) });
            return grid;
        }

        static void AddCell(Grid row, int column, FrameworkElement cell)
        {
            cell.VerticalAlignment = VerticalAlignment.Center;
            cell.Margin = new Thickness(column == 0 ? 14 : 4, 0, 4, 0);
            Grid.SetColumn(cell, column);
            row.Children.Add(cell);
        }

        static TextBlock Label(string text, double size, Brush brush, FontWeight weight)
        {
            TextBlock block = new TextBlock();
            block.Text = text;
            block.FontSize = size;
            block.Foreground = brush;
            block.FontWeight = weight;
            return block;
        }

        static TextBlock Glyph(string glyph, double size, Brush brush)
        {
            TextBlock block = Label(glyph, size, brush, FontWeights.Normal);
            block.FontFamily = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
            return block;
        }

        static Brush Rgb(byte r, byte g, byte b)
        {
            SolidColorBrush brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        static CultureInfo Culture()
        {
            string[][] map =
            {
                new[] { "ko", "ko-KR" }, new[] { "ja", "ja-JP" }, new[] { "zh-Hans", "zh-CN" }, new[] { "zh-Hant", "zh-TW" },
                new[] { "de", "de-DE" }, new[] { "fr", "fr-FR" }, new[] { "es", "es-ES" }, new[] { "pt-BR", "pt-BR" }, new[] { "ru", "ru-RU" },
            };
            foreach (string[] entry in map)
                if (entry[0] == Loc.Language) return new CultureInfo(entry[1]);
            return new CultureInfo("en-US");
        }

        // ── 시스템 아이콘 ────────────────────────────────

        static readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>();

        [StructLayout(LayoutKind.Sequential)]
        struct SP_CLASSIMAGELIST_DATA { public uint cbSize; public IntPtr ImageList; public UIntPtr Reserved; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct SHSTOCKICONINFO
        {
            public uint cbSize; public IntPtr hIcon; public int iSysImageIndex; public int iIcon;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string szPath;
        }

        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiGetClassImageList(ref SP_CLASSIMAGELIST_DATA data);
        [DllImport("setupapi.dll", SetLastError = true)]
        static extern bool SetupDiGetClassImageIndex(ref SP_CLASSIMAGELIST_DATA data, ref Guid classGuid, out int index);
        [DllImport("setupapi.dll")]
        static extern bool SetupDiDestroyClassImageList(ref SP_CLASSIMAGELIST_DATA data);
        [DllImport("comctl32.dll")]
        static extern IntPtr ImageList_GetIcon(IntPtr imageList, int index, uint flags);
        [DllImport("shell32.dll")]
        static extern int SHGetStockIconInfo(uint id, uint flags, ref SHSTOCKICONINFO info);
        [DllImport("user32.dll")]
        static extern bool DestroyIcon(IntPtr icon);

        const uint SIID_APPLICATION = 2;
        const uint SIID_FOLDER = 3;
        const uint SIID_WARNING = 78;

        static ImageSource ClassIcon(string classGuid)
        {
            ImageSource cached;
            if (icons.TryGetValue(classGuid, out cached)) return cached;
            ImageSource result = null;
            try
            {
                SP_CLASSIMAGELIST_DATA data = new SP_CLASSIMAGELIST_DATA();
                data.cbSize = (uint)Marshal.SizeOf(typeof(SP_CLASSIMAGELIST_DATA));
                if (SetupDiGetClassImageList(ref data))
                {
                    Guid guid = new Guid(classGuid);
                    int index;
                    if (SetupDiGetClassImageIndex(ref data, ref guid, out index))
                        result = FromIcon(ImageList_GetIcon(data.ImageList, index, 0));
                    SetupDiDestroyClassImageList(ref data);
                }
            }
            catch (Exception) { }
            icons[classGuid] = result;
            return result;
        }

        static ImageSource StockIcon(uint id, bool small)
        {
            string key = "stock" + id + small;
            ImageSource cached;
            if (icons.TryGetValue(key, out cached)) return cached;
            ImageSource result = null;
            try
            {
                SHSTOCKICONINFO info = new SHSTOCKICONINFO();
                info.cbSize = (uint)Marshal.SizeOf(typeof(SHSTOCKICONINFO));
                if (SHGetStockIconInfo(id, 0x100 | (small ? 1u : 0u), ref info) == 0)
                    result = FromIcon(info.hIcon);
            }
            catch (Exception) { }
            icons[key] = result;
            return result;
        }

        static ImageSource FromIcon(IntPtr handle)
        {
            if (handle == IntPtr.Zero) return null;
            try
            {
                BitmapSource source = Imaging.CreateBitmapSourceFromHIcon(handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                source.Freeze();
                return source;
            }
            finally { DestroyIcon(handle); }
        }
    }
}
