// 앱 아이콘(app.ico)을 창 아이콘과 화면 속 아이콘(제목 표시줄, 설정 › 정보)에 적용합니다.
// app.ico 는 크기별로 그림이 다름 (48px 이상 글래스 / 20~40px 단색 / 16px 픽셀아트, tools\build-icon.ps1 로 생성).
// 화면 배율(DPI)에 맞는 실제 픽셀 크기의 그림을 골라 쓰므로 픽셀아트도 흐려지지 않습니다.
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
        // app.ico 안의 크기별 그림들 + 시작 화면용 큰 그림 (icon-512.png, .ico 에는 256px 까지만 들어감)
        static BitmapFrame[] frames;

        // ── 창에 붙이기 ──────────────────────────────────

        public static void Attach(Window window, params string[] imageNames)
        {
            frames = LoadFrames();
            if (frames.Length == 0) return;

            window.Icon = Largest();
            BitmapFrame big = LoadBig();
            if (big != null) frames = frames.Concat(new[] { big }).ToArray();

            // 배율은 창이 화면에 뜬 뒤에야 알 수 있고, 다른 모니터로 옮기면 바뀜
            Action applyAll = () =>
            {
                double scale = VisualTreeHelper.GetDpi(window).DpiScaleX;
                foreach (string name in imageNames)
                {
                    Image image = window.FindName(name) as Image;
                    if (image != null) ApplyTo(image, scale);
                }
            };
            window.Loaded += (s, e) => applyAll();
            window.DpiChanged += (s, e) => applyAll();
        }

        // ── 크기에 맞는 그림 고르기 ──────────────────────

        static void ApplyTo(Image image, double scale)
        {
            int wantedWidth = (int)Math.Round(image.Width * scale);

            // 딱 맞는 크기 → 없으면 그보다 큰 것 중 가장 작은 것 → 그래도 없으면 가장 큰 것
            BitmapFrame exact = frames.FirstOrDefault(f => f.PixelWidth == wantedWidth);
            BitmapFrame chosen = exact
                ?? frames.Where(f => f.PixelWidth > wantedWidth).OrderBy(f => f.PixelWidth).FirstOrDefault()
                ?? Largest();
            image.Source = chosen;

            // 딱 맞는 크기면 픽셀 그대로(픽셀아트 선명), 아니면 부드럽게 축소
            BitmapScalingMode scaling = exact != null ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality;
            RenderOptions.SetBitmapScalingMode(image, scaling);
            image.SnapsToDevicePixels = true;
            image.UseLayoutRounding = true;
        }

        static BitmapFrame Largest()
        {
            return frames.OrderByDescending(f => f.PixelWidth).First();
        }

        // ── app.ico 읽기 ─────────────────────────────────

        static BitmapFrame LoadBig()
        {
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("icon-512.png"))
                    return stream == null ? null : BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            }
            catch
            {
                return null;
            }
        }

        // exe 에 넣어 둔 app.ico 를 읽음. 없거나 깨져 있으면 빈 배열 (아이콘 없이 실행)
        static BitmapFrame[] LoadFrames()
        {
            try
            {
                Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico");
                if (stream == null) return new BitmapFrame[0];
                using (stream)
                {
                    IconBitmapDecoder decoder = new IconBitmapDecoder(
                        stream, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                    return decoder.Frames.ToArray();
                }
            }
            catch
            {
                return new BitmapFrame[0];
            }
        }
    }
}
