// 시작 화면의 움직이는 유령 아이콘. 눈동자와 운전대가 마우스를 따라감.
// 그림은 assets\icon-glass.svg 와 같은 도형을 벡터로 그린 것 (좌표도 SVG 와 같음).
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace GhostDrivers
{
    class GhostIcon : Viewbox
    {
        const string TileShape = "M167.949,0 C193.303,0 205.98,0 217.412,3.773 L219.626,4.315 C234.525,9.738 246.262,21.475 251.685,36.374 L252.227,38.588 C256,50.02 256,62.697 256,88.051 L256,167.949 C256,193.303 256,205.98 252.227,217.412 L251.685,219.626 C246.262,234.525 234.525,246.262 219.626,251.685 L217.412,252.227 C205.98,256 193.303,256 167.949,256 L88.051,256 C62.697,256 50.02,256 38.588,252.227 L36.374,251.685 C21.475,246.262 9.738,234.525 4.315,219.626 L3.773,217.412 C0,205.98 0,193.303 0,167.949 L0,88.051 C0,62.697 0,50.02 3.773,38.588 L4.315,36.374 C9.738,21.475 21.475,9.738 36.374,4.315 L38.588,3.773 C50.02,0 62.697,0 88.051,0 Z";
        const string GhostShape = "M200,197.5 L200,112 A64,64 0 0 0 72,112 L72,197.5 A20.5,20.5 0 0 0 107,212 A10.25,10.25 0 0 1 121.5,212 A20.5,20.5 0 0 0 150.5,212 A10.25,10.25 0 0 1 165,212 A20.5,20.5 0 0 0 200,197.5 Z";

        static readonly Point WheelCenter = new Point(112, 164);
        static readonly Point[] EyeCenters = { new Point(110, 96), new Point(156, 96) };
        static readonly Vector[] HandOffsets = { new Vector(35, -29), new Vector(-35, -29) };
        static readonly Vector RestGaze = new Vector(-3, 4);   // 마우스를 안 따라갈 때 (원본 아이콘의 눈동자 자리)

        const double HandRadius = 16;
        const double MaxTurn = 55;               // 운전대가 도는 각도
        const double TurnDistance = 260;         // 이만큼 떨어지면 끝까지 돎
        const double GazeX = 4.5, GazeY = 7;     // 눈동자가 움직이는 거리 (흰자 안에 남도록)
        const double GazeDistance = 60;

        readonly RotateTransform wheelTurn = new RotateTransform(0, WheelCenter.X, WheelCenter.Y);
        readonly TranslateTransform[] pupilMoves = { new TranslateTransform(), new TranslateTransform() };
        readonly EllipseGeometry[] handShapes = { NewHand(), NewHand() };
        readonly TranslateTransform[] handMoves = { new TranslateTransform(), new TranslateTransform() };

        readonly Vector[] gaze = { RestGaze, RestGaze };
        double turn;
        readonly DispatcherTimer watch;
        bool moving;

        public GhostIcon()
        {
            IsHitTestVisible = false;
            Child = Draw();
            Pose(gaze[0], gaze[1], turn);

            // 마우스를 가끔 확인하다가, 움직일 게 있을 때만 화면 주사율로 움직임
            watch = new DispatcherTimer(DispatcherPriority.Background);
            watch.Interval = TimeSpan.FromMilliseconds(50);
            watch.Tick += (s, e) => { if (!moving && NeedsMove()) StartMoving(); };
#if !PREVIEW
            IsVisibleChanged += (s, e) => Watch();
            Unloaded += (s, e) => { watch.Stop(); StopMoving(); };
            Loaded += (s, e) => Watch();
#endif
        }

        // 검사 중: 마우스 대신 눈알을 굴리며 운전대를 좌우로 꺾음
        public static readonly DependencyProperty ScanningProperty =
            DependencyProperty.Register("Scanning", typeof(bool), typeof(GhostIcon));

        public bool Scanning
        {
            get { return (bool)GetValue(ScanningProperty); }
            set { SetValue(ScanningProperty, value); }
        }

        void Watch()
        {
            // Windows 의 애니메이션 효과를 껐거나 그래픽 가속이 없으면 가만히 있음
            if (IsVisible && SystemParameters.ClientAreaAnimation && RenderCapability.Tier >> 16 > 0) watch.Start();
            else
            {
                watch.Stop();
                StopMoving();
            }
        }

        // ── 움직임 ───────────────────────────────────────

        [StructLayout(LayoutKind.Sequential)]
        struct POINT { public int X, Y; }

        [DllImport("user32.dll")]
        static extern bool GetCursorPos(out POINT point);

        // 지금 마우스 자리에 맞는 눈동자와 운전대 (창이 뒤에 있으면 원래 표정)
        void FindTarget(out Vector left, out Vector right, out double angle)
        {
            left = right = RestGaze;
            angle = 0;
            POINT cursor;
            Window window = Window.GetWindow(this);
            if (window == null || !window.IsActive || PresentationSource.FromVisual(this) == null || ActualWidth <= 0) return;
            if (!GetCursorPos(out cursor)) return;

            Point mouse = PointFromScreen(new Point(cursor.X, cursor.Y));
            left = GazeAt(mouse, EyeCenters[0]);
            right = GazeAt(mouse, EyeCenters[1]);
            angle = Math.Max(-1, Math.Min(1, (mouse.X - ActualWidth / 2) / TurnDistance)) * MaxTurn;
        }

        Vector GazeAt(Point mouse, Point eye)
        {
            double scale = ActualWidth / 256;
            Vector away = mouse - new Point((128 + (eye.X - 132.5) * 1.18) * scale, (128 + (eye.Y - 132.5) * 1.18) * scale);
            double distance = away.Length;
            if (distance < 0.5) return new Vector();
            double strength = Math.Min(1, distance / GazeDistance);
            return new Vector(away.X / distance * GazeX * strength, away.Y / distance * GazeY * strength);
        }

        bool NeedsMove()
        {
            if (Scanning) return true;
            Vector left, right;
            double angle;
            FindTarget(out left, out right, out angle);
            return Far(left, right, angle);
        }

        bool Far(Vector left, Vector right, double angle)
        {
            return (left - gaze[0]).Length > 0.05 || (right - gaze[1]).Length > 0.05 || Math.Abs(angle - turn) > 0.1;
        }

        void StartMoving()
        {
            moving = true;
            lastFrame = TimeSpan.MinValue;
            CompositionTarget.Rendering += Move;
        }

        void StopMoving()
        {
            if (!moving) return;
            moving = false;
            CompositionTarget.Rendering -= Move;
        }

        TimeSpan lastFrame;

        void Move(object sender, EventArgs e)
        {
            TimeSpan now = ((RenderingEventArgs)e).RenderingTime;
            if (now == lastFrame) return;   // 한 프레임에 여러 번 불릴 수 있음
            double frames = lastFrame == TimeSpan.MinValue ? 1 : Math.Min(6, (now - lastFrame).TotalSeconds * 60);
            lastFrame = now;

            Vector left, right;
            double angle;
            if (Scanning)
            {
                double eyes = now.TotalSeconds * 2 * Math.PI / 0.93, hands = now.TotalSeconds * 2 * Math.PI / 1.4;
                left = right = new Vector(Math.Cos(eyes) * GazeX, Math.Sin(eyes) * GazeY);
                angle = Math.Sin(hands) * 42 + Math.Sin(hands * 3 + 0.6) * 7;
                Follow(left, right, angle, 1 - Math.Pow(0.65, frames), 1 - Math.Pow(0.65, frames));
                return;
            }
            FindTarget(out left, out right, out angle);
            if (!Far(left, right, angle))
            {
                StopMoving();
                return;
            }
            Follow(left, right, angle, 1 - Math.Pow(0.82, frames), 1 - Math.Pow(0.88, frames));   // 주사율과 상관없이 같은 빠르기
        }

        void Follow(Vector left, Vector right, double angle, double look, double steer)
        {
            Pose(gaze[0] + (left - gaze[0]) * look, gaze[1] + (right - gaze[1]) * look, turn + (angle - turn) * steer);
        }

        public void Pose(Vector left, Vector right, double angle)
        {
            gaze[0] = left;
            gaze[1] = right;
            turn = angle;
            wheelTurn.Angle = angle;
            Matrix rotation = Matrix.Identity;
            rotation.Rotate(angle);
            for (int i = 0; i < 2; i++)
            {
                pupilMoves[i].X = EyeCenters[i].X + gaze[i].X;
                pupilMoves[i].Y = EyeCenters[i].Y + gaze[i].Y;
                Point hand = WheelCenter + HandOffsets[i] * rotation;
                handShapes[i].Center = hand;
                handMoves[i].X = hand.X;
                handMoves[i].Y = hand.Y;
            }
        }

        // ── 그리기 ───────────────────────────────────────

        FrameworkElement Draw()
        {
            Geometry tile = Geometry.Parse(TileShape), ghost = Geometry.Parse(GhostShape);
            Geometry wheel = Wheel();
            wheel.Transform = wheelTurn;
            GeometryGroup hands = new GeometryGroup();
            hands.FillRule = FillRule.Nonzero;
            foreach (EllipseGeometry hand in handShapes) hands.Children.Add(hand);
            Brush red = Linear(0.3, 0, 0.7, 1, Stop(0xFFFF6E72, 0), Stop(0xFFE83A55, 1));

            Canvas root = new Canvas();
            root.Width = root.Height = 256;

            // ① 배경 타일
            root.Children.Add(Fill(tile, Linear(0.15, 0, 0.85, 1, Stop(0xFF4B5FCB, 0), Stop(0xFF2B2D7A, 0.45), Stop(0xFF171340, 1))));
            Rect tileLight = new Rect(0, 0, 256, 256);
            root.Children.Add(Rim(tile, tileLight, 7, 6, 0.45));
            root.Children.Add(Rim(tile, tileLight, 1.6, 1.1, 0.95 * 0.7));

            Canvas figure = new Canvas();
            figure.RenderTransform = new MatrixTransform(1.18, 0, 0, 1.18, 128 - 132.5 * 1.18, 128 - 132.5 * 1.18);
            root.Children.Add(figure);

            // ② 유령
            figure.Children.Add(Shadow(ghost));
            figure.Children.Add(Fill(ghost, red));
            Rect ghostLight = new Rect(72, 48, 128, 170);
            figure.Children.Add(Rim(ghost, ghostLight, 1.5, 0.8, 0.35));
            figure.Children.Add(Rim(ghost, ghostLight, 1.6, 1.1, 0.95));

            // 눈: 흰자 밖으로는 눈동자가 안 나감
            for (int i = 0; i < 2; i++)
            {
                EllipseGeometry white = new EllipseGeometry(EyeCenters[i], 17, 22);
                Canvas eye = new Canvas();
                eye.Clip = white;
                eye.Children.Add(Fill(white, Radial(0.42, 0.3, Stop(0xFFFFFFFF, 0), Stop(0xFFF6F5FF, 0.7), Stop(0xFFDCDAF4, 1))));
                Canvas pupil = Pupil();
                pupil.RenderTransform = pupilMoves[i];
                eye.Children.Add(pupil);
                Path edge = new Path();
                edge.Data = new EllipseGeometry(EyeCenters[i], 16.5, 21.5);
                edge.Stroke = Brushes.White;
                edge.StrokeThickness = 1.5;
                eye.Children.Add(edge);
                figure.Children.Add(eye);
            }

            // ③ 운전대 (서리 유리): 뒤의 유령이 뿌옇게 비침
            Canvas behindWheel = Behind();
            Path largeGhost = Fill(ghost, red);
            largeGhost.RenderTransform = new ScaleTransform(1.08, 1.08, WheelCenter.X, WheelCenter.Y);
            ((Canvas)behindWheel.Children[0]).Children.Add(largeGhost);
            behindWheel.Children.Add(Cover(Absolute(new Point(62, -40), new Point(198, 300), Stop(0xB8FFFFFF, 0), Stop(0x73F4EEFF, 0.6), Stop(0x66E2DAFF, 1))));
            figure.Children.Add(Shadow(wheel));
            figure.Children.Add(Fill(wheel, Seen(behindWheel)));
            Rect wheelLight = new Rect(71, 123, 82, 82);
            figure.Children.Add(Rim(wheel, wheelLight, 1.5, 0.8, 0.35));
            figure.Children.Add(Rim(wheel, wheelLight, 1.6, 1.1, 0.95));

            // ④ 손 (빨간 유리): 뒤의 유령과 운전대가 비침
            Canvas behindHands = Behind();
            Canvas blurred = (Canvas)behindHands.Children[0];
            blurred.Children.Add(Fill(ghost, red));
            Path paleWheel = Fill(wheel, Brushes.White);
            paleWheel.Opacity = 0.55;
            blurred.Children.Add(paleWheel);
            behindHands.Children.Add(Cover(Absolute(new Point(62, -40), new Point(198, 300), Stop(0xD1FF8E86, 0), Stop(0xE6E02A4A, 1))));
            figure.Children.Add(Shadow(hands));
            figure.Children.Add(Fill(hands, Seen(behindHands)));
            for (int i = 0; i < 2; i++)
            {
                // 빛은 늘 왼쪽 위에서: 손이 돌아도 하이라이트는 안 돎
                Geometry circle = new EllipseGeometry(new Point(), HandRadius, HandRadius);
                Rect handLight = new Rect(-HandRadius, -HandRadius, HandRadius * 2, HandRadius * 2);
                Canvas rim = new Canvas();
                rim.RenderTransform = handMoves[i];
                rim.Children.Add(Rim(circle, handLight, 1.5, 0.8, 0.35));
                rim.Children.Add(Rim(circle, handLight, 1.6, 1.1, 0.95));
                figure.Children.Add(rim);
            }
            return root;
        }

        static EllipseGeometry NewHand() { return new EllipseGeometry(new Point(), HandRadius, HandRadius); }

        static Geometry Wheel()
        {
            const double tolerance = 0.02;
            Pen pen = new Pen(Brushes.White, 14);
            pen.StartLineCap = pen.EndLineCap = PenLineCap.Round;
            Geometry spokes = Geometry.Parse("M112,164 L112,198 M112,164 L145.9,167 M112,164 L78.1,167")
                .GetWidenedPathGeometry(pen, tolerance, ToleranceType.Absolute);
            Geometry ring = Geometry.Combine(Circle(41), Circle(27), GeometryCombineMode.Exclude, null, tolerance, ToleranceType.Absolute);
            Geometry hub = Geometry.Combine(spokes, Circle(11), GeometryCombineMode.Union, null, tolerance, ToleranceType.Absolute);
            return Geometry.Combine(ring, hub, GeometryCombineMode.Union, null, tolerance, ToleranceType.Absolute);
        }

        static Geometry Circle(double radius) { return new EllipseGeometry(WheelCenter, radius, radius); }

        static Canvas Pupil()
        {
            Canvas pupil = new Canvas();
            pupil.Children.Add(Fill(new EllipseGeometry(new Point(), 10, 12),
                Radial(0.45, 0.68, Stop(0xFF4F92F0, 0), Stop(0xFF2459BC, 0.5), Stop(0xFF112C66, 1))));
            pupil.Children.Add(Fill(new EllipseGeometry(new Point(-1, -7), 5.5, 3.2), Linear(0, 0, 0, 1, Stop(0x99FFFFFF, 0), Stop(0x00FFFFFF, 1))));
            Path gleam = Fill(Geometry.Parse("M-6,5 Q0,11 6,5 Q0,8.5 -6,5 Z"), new SolidColorBrush(Rgb(0xFF9CCBFF)));
            gleam.Opacity = 0.3;
            pupil.Children.Add(gleam);
            pupil.Children.Add(Fill(new EllipseGeometry(new Point(-4, -6), 3, 3), Brushes.White));
            return pupil;
        }

        static Path Fill(Geometry shape, Brush brush)
        {
            Path path = new Path();
            path.Data = shape;
            path.Fill = brush;
            return path;
        }

        static Path Shadow(Geometry shape)
        {
            Path path = Fill(shape, Brushes.Black);
            path.Opacity = 0.25;
            path.Effect = Blur(2);
            path.RenderTransform = new TranslateTransform(0, 2);
            return path;
        }

        // 가장자리 안쪽으로 번지는 빛 띠 (왼쪽 위와 오른쪽 아래가 밝음)
        static Canvas Rim(Geometry shape, Rect light, double width, double blur, double opacity)
        {
            Path band = new Path();
            band.Data = shape;
            band.Stroke = Brushes.White;
            band.StrokeThickness = width * 2;
            band.Opacity = opacity;
            band.Effect = Blur(blur);
            Canvas rim = new Canvas();
            rim.Clip = shape;
            rim.OpacityMask = Absolute(light.TopLeft, light.BottomRight,
                Stop(0xFFFFFFFF, 0), Stop(0x73FFFFFF, 0.4), Stop(0x40FFFFFF, 0.6), Stop(0xE6FFFFFF, 1));
            rim.Children.Add(band);
            return rim;
        }

        // 유리 뒤로 비치는 그림: 첫 번째 칸(흐린 것)에 더 그려 넣음
        static Canvas Behind()
        {
            Canvas blurred = new Canvas();
            blurred.Effect = Blur(3.2);
            blurred.Children.Add(Cover(new SolidColorBrush(Rgb(0xFF2A2C78))));
            Canvas canvas = new Canvas();
            canvas.Width = canvas.Height = 265;
            canvas.Children.Add(blurred);
            return canvas;
        }

        static Path Cover(Brush brush) { return Fill(new RectangleGeometry(new Rect(0, 0, 265, 265)), brush); }

        static Brush Seen(Canvas canvas)
        {
            Rect all = new Rect(0, 0, 265, 265);
            canvas.Measure(all.Size);
            canvas.Arrange(all);
            VisualBrush brush = new VisualBrush(canvas);
            brush.ViewboxUnits = brush.ViewportUnits = BrushMappingMode.Absolute;
            brush.Viewbox = brush.Viewport = all;
            return brush;
        }

        static BlurEffect Blur(double deviation)
        {
            BlurEffect blur = new BlurEffect();
            blur.Radius = deviation * 3;
            return blur;
        }

        static Color Rgb(uint argb) { return Color.FromArgb((byte)(argb >> 24), (byte)(argb >> 16), (byte)(argb >> 8), (byte)argb); }

        static GradientStop Stop(uint argb, double offset) { return new GradientStop(Rgb(argb), offset); }

        static Brush Linear(double x1, double y1, double x2, double y2, params GradientStop[] stops)
        {
            return new LinearGradientBrush(new GradientStopCollection(stops), new Point(x1, y1), new Point(x2, y2));
        }

        static Brush Absolute(Point start, Point end, params GradientStop[] stops)
        {
            LinearGradientBrush brush = new LinearGradientBrush(new GradientStopCollection(stops), start, end);
            brush.MappingMode = BrushMappingMode.Absolute;
            return brush;
        }

        static Brush Radial(double x, double y, params GradientStop[] stops)
        {
            RadialGradientBrush brush = new RadialGradientBrush(new GradientStopCollection(stops));
            brush.Center = brush.GradientOrigin = new Point(x, y);
            brush.RadiusX = brush.RadiusY = 0.8;
            return brush;
        }
    }
}
