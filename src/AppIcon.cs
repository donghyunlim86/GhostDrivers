// 앱 아이콘(app.ico)을 창 아이콘과 화면 속 아이콘(제목 표시줄, 설정 › 정보)에 적용.
// app.ico 는 크기별로 그림이 다름 (48px 이상 글래스 / 20~40px 단색 / 16px 픽셀아트, tools\build-icon.ps1 로 생성).
// 화면 배율(DPI)에 맞는 실제 픽셀 크기의 그림을 골라 쓰므로 픽셀아트도 흐려지지 않음.
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GhostDrivers
{
    static class AppIcon
    {
        static BitmapFrame[] frames;

        public static void Attach(Window window, params string[] imageNames)
        {
            frames = Load();
            if (frames.Length == 0) return;
            window.Icon = frames.OrderByDescending(f => f.PixelWidth).First();
            Action apply = () =>
            {
                double scale = VisualTreeHelper.GetDpi(window).DpiScaleX;
                foreach (string name in imageNames)
                {
                    Image img = window.FindName(name) as Image;
                    if (img != null) Set(img, scale);
                }
            };
            window.Loaded += (s, e) => apply();
            window.DpiChanged += (s, e) => apply();
        }

        static void Set(Image img, double scale)
        {
            int want = (int)Math.Round(img.Width * scale);
            BitmapFrame exact = frames.FirstOrDefault(f => f.PixelWidth == want);
            BitmapFrame pick = exact
                ?? frames.Where(f => f.PixelWidth > want).OrderBy(f => f.PixelWidth).FirstOrDefault()
                ?? frames.OrderByDescending(f => f.PixelWidth).First();
            img.Source = pick;
            // 딱 맞는 크기면 픽셀 그대로(픽셀아트 선명), 아니면 부드럽게 축소
            RenderOptions.SetBitmapScalingMode(img, exact != null ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality);
            img.SnapsToDevicePixels = true;
            img.UseLayoutRounding = true;
        }

        static BitmapFrame[] Load()
        {
            try
            {
                Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico");
                if (s == null) return new BitmapFrame[0];
                using (s)
                {
                    var dec = new IconBitmapDecoder(s, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    return dec.Frames.ToArray();
                }
            }
            catch { return new BitmapFrame[0]; }
        }
    }
}
