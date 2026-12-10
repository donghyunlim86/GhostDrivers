// 시작 화면의 움직이는 유령 아이콘. 눈동자와 운전대가 마우스를 따라감.
// 유리 효과(흐림·빛 번짐)는 비싸므로 부품마다 한 번만 그려 두고(Bake), 그 뒤로는 옮기고 돌리기만 함.
// 그림은 assets\icon-glass.svg 와 같은 도형을 벡터로 그린 것 (좌표도 SVG 와 같음).
using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace GhostDrivers
{
    // 운전 중(평소), 커피 한 잔 구걸 중, 커피를 받아 고마운 중
    enum GhostMood { Driving, Begging, Thankful }

    partial class GhostIcon : Viewbox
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

        readonly TranslateTransform bodyMove = new TranslateTransform();   // 몸통만 둥둥 (운전대와 손은 제자리)

        readonly Vector[] gaze = { RestGaze, RestGaze };
        double turn;
        readonly DispatcherTimer watch;
        bool moving;

        public GhostIcon()
        {
            IsHitTestVisible = false;
            Pose(gaze[0], gaze[1], turn);
            Loaded += (s, e) => Build(VisualTreeHelper.GetDpi(this).DpiScaleX);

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

        public static readonly DependencyProperty MoodProperty =
            DependencyProperty.Register("Mood", typeof(GhostMood), typeof(GhostIcon),
                new PropertyMetadata(GhostMood.Driving, (icon, e) => ((GhostIcon)icon).ChangeMood()));

        public GhostMood Mood
        {
            get { return (GhostMood)GetValue(MoodProperty); }
            set { SetValue(MoodProperty, value); }
        }

        public bool HasTile = true;   // 뒤의 남색 타일을 그릴지

        void ChangeMood()
        {
            Pose(Rest, Rest, 0);
            if (IsLoaded) Build(VisualTreeHelper.GetDpi(this).DpiScaleX);
        }

        Vector Rest { get { return Mood == GhostMood.Driving ? RestGaze : new Vector(); } }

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
            left = right = Rest;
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
            if (Scanning || IsAwake()) return true;
            Vector left, right;
            double angle;
            FindTarget(out left, out right, out angle);
            return Far(left, right, angle);
        }

        // 앱 창을 쓰고 있을 때만 둥둥 뜸
        bool IsAwake()
        {
            Window window = Window.GetWindow(this);
            return window != null && window.IsActive;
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
        double awake, busy;   // 0~1: 둥둥 뜨는 정도, 검사 중인 정도 (서서히 바뀜)

        void Move(object sender, EventArgs e)
        {
            TimeSpan now = ((RenderingEventArgs)e).RenderingTime;
            if (now == lastFrame) return;   // 한 프레임에 여러 번 불릴 수 있음

            Vector left, right;
            double angle;
            FindTarget(out left, out right, out angle);
            bool far = Far(left, right, angle);
            bool wantsAwake = Scanning || IsAwake();
            if (!wantsAwake && !far && awake < 0.01 && busy < 0.01)
            {
                StopMoving();
                return;
            }
            // 살살 뜨기만 할 때는 초당 30장이면 충분
            if (!Scanning && !far && busy < 0.01 && lastFrame != TimeSpan.MinValue && (now - lastFrame).TotalMilliseconds < 30) return;

            double frames = lastFrame == TimeSpan.MinValue ? 1 : Math.Min(6, (now - lastFrame).TotalSeconds * 60);   // 주사율과 상관없이 같은 빠르기
            lastFrame = now;
            double circle = now.TotalSeconds * 2 * Math.PI;

            if (Scanning)
            {
                left = right = new Vector(Math.Cos(circle / 0.93) * GazeX, Math.Sin(circle / 0.93) * GazeY);
                angle = Math.Sin(circle / 1.4) * 42 + Math.Sin(circle / 1.4 * 3 + 0.6) * 7;
                Follow(left, right, angle, Ease(0.65, frames), Ease(0.65, frames));
            }
            else Follow(left, right, angle, Ease(0.82, frames), Ease(0.88, frames));

            awake += ((wantsAwake ? 1 : 0) - awake) * Ease(0.94, frames);
            busy += ((Scanning ? 1 : 0) - busy) * Ease(0.9, frames);
            double gentle = Math.Sin(circle / 2.8) * 2;
            double wildX = Math.Sin(circle / 0.53) * 1.6;
            double wildY = Math.Sin(circle / 0.7) * 3.2 + Math.Sin(circle / 0.31) * 0.9;
            Float(wildX * busy * awake, (gentle * (1 - busy) + wildY * busy) * awake);
            if (Mood == GhostMood.Begging) ShakeCup(now.TotalSeconds, awake);
        }

        static double Ease(double keep, double frames) { return 1 - Math.Pow(keep, frames); }

        void Follow(Vector left, Vector right, double angle, double look, double steer)
        {
            Pose(gaze[0] + (left - gaze[0]) * look, gaze[1] + (right - gaze[1]) * look, turn + (angle - turn) * steer);
        }

        public void Float(double x, double y)
        {
            bodyMove.X = x;
            bodyMove.Y = y;
            cupMove.X = x;
            cupMove.Y = y * 0.4;
        }

        public void Pose(Vector left, Vector right, double angle)
        {
            gaze[0] = left;
            gaze[1] = right;
            turn = angle;
            wheelTurn.Angle = angle;
            double look = Mood == GhostMood.Driving ? 1 : 0.4;   // 큰 눈동자는 조금만 움직여야 흰자 안에 남음
            Matrix rotation = Matrix.Identity;
            rotation.Rotate(angle);
            for (int i = 0; i < 2; i++)
            {
                pupilMoves[i].X = EyeCenters[i].X + gaze[i].X * look;
                pupilMoves[i].Y = EyeCenters[i].Y + gaze[i].Y * look;
                Point hand = WheelCenter + HandOffsets[i] * rotation;
                handShapes[i].Center = hand;
                handMoves[i].X = hand.X;
                handMoves[i].Y = hand.Y;
            }
        }

        // ── 그리기 ───────────────────────────────────────

        // 배율이 다른 모니터로 옮기면 다시 그림 (Window.DpiChanged 는 안쪽 Image 들의 것까지 올라와서 쓰면 안 됨)
        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            Dispatcher.BeginInvoke(new Action(() => Build(newDpi.DpiScaleX)), DispatcherPriority.Loaded);
        }

        public void Build(double dpi)
        {
            double size = double.IsNaN(Width) ? 200 : Width;
            double wanted = size / 256 * dpi;
            if (Child != null && Mood == drawn && Math.Abs(wanted - scale) < 0.001) return;
            scale = wanted;
            drawn = Mood;
            try { Child = Draw(); }
            catch (Exception) { }   // 그림 하나 때문에 앱이 멈추면 안 됨
        }

        double scale;   // 그림 1칸이 화면에서 몇 픽셀인지
        GhostMood drawn;

        FrameworkElement Draw()
        {
            Geometry tile = Geometry.Parse(TileShape), ghost = Geometry.Parse(GhostShape), wheel = Wheel();
            Brush red = Linear(0.3, 0, 0.7, 1, Stop(0xFFFF6E72, 0), Stop(0xFFE83A55, 1));

            Canvas root = new Canvas();
            root.Width = root.Height = 256;

            // ① 배경 타일
            Rect tileLight = new Rect(0, 0, 256, 256);
            if (HasTile) root.Children.Add(Bake(tileLight, scale,
                Fill(tile, Linear(0.15, 0, 0.85, 1, Stop(0xFF4B5FCB, 0), Stop(0xFF2B2D7A, 0.45), Stop(0xFF171340, 1))),
                Lit(tileLight, Rim(tile, 7, 6, 0.45)),
                Lit(tileLight, Rim(tile, 1.6, 1.1, 0.95 * 0.7))));

            Canvas figure = new Canvas();
            figure.RenderTransform = new MatrixTransform(Zoom, 0, 0, Zoom, 128 - 132.5 * Zoom, 128 - 132.5 * Zoom);
            root.Children.Add(figure);

            // ② 유령
            Canvas body = new Canvas();
            body.RenderTransform = bodyMove;
            figure.Children.Add(body);
            Rect ghostLight = new Rect(72, 48, 128, 170);
            body.Children.Add(Bake(new Rect(62, 38, 148, 192), scale * Zoom,
                Shadow(ghost, 2),
                Fill(ghost, red),
                Lit(ghostLight, Rim(ghost, 1.5, 0.8, 0.35)),
                Lit(ghostLight, Rim(ghost, 1.6, 1.1, 0.95))));

            // 눈: 흰자 밖으로는 눈동자가 안 나감
            for (int i = 0; i < 2 && Mood != GhostMood.Thankful; i++)
            {
                EllipseGeometry white = new EllipseGeometry(EyeCenters[i], 17, 22);
                Canvas eye = new Canvas();
                eye.Clip = white;
                eye.Children.Add(Fill(white, Radial(0.42, 0.3, Stop(0xFFFFFFFF, 0), Stop(0xFFF6F5FF, 0.7), Stop(0xFFDCDAF4, 1))));
                FrameworkElement pupil = Mood == GhostMood.Begging ? BigPupil() : Pupil();
                pupil.RenderTransform = pupilMoves[i];
                eye.Children.Add(pupil);
                Path edge = new Path();
                edge.Data = new EllipseGeometry(EyeCenters[i], 16.5, 21.5);
                edge.Stroke = Brushes.White;
                edge.StrokeThickness = 1.5;
                eye.Children.Add(edge);
                body.Children.Add(eye);
            }

            if (Mood != GhostMood.Driving)
            {
                AddFace(body);
                AddCup(figure, ghost, red);
                return root;
            }

            // ③ 운전대 (서리 유리): 뒤의 유령이 뿌옇게 비침
            Rect wheelArea = new Rect(62, 114, 100, 100);
            FrameworkElement wheelShadow = Bake(wheelArea, scale * Zoom, Shadow(wheel, 0));
            Spin(wheelShadow, wheelArea);
            Canvas below = new Canvas();   // 그림자는 돌아도 늘 아래로
            below.RenderTransform = new TranslateTransform(0, 2);
            below.Children.Add(wheelShadow);
            figure.Children.Add(below);

            Path largeGhost = Fill(ghost, red);
            largeGhost.RenderTransform = new ScaleTransform(1.08, 1.08, WheelCenter.X, WheelCenter.Y);
            Geometry turning = wheel.Clone();
            turning.Transform = wheelTurn;
            figure.Children.Add(Fill(turning, Seen(
                Behind(largeGhost),
                Frost())));

            // 빛은 늘 왼쪽 위에서: 테두리는 돌지만 밝은 방향은 그대로
            FrameworkElement wheelRim = Bake(wheelArea, scale * Zoom, Rim(wheel, 1.5, 0.8, 0.35), Rim(wheel, 1.6, 1.1, 0.95));
            Spin(wheelRim, wheelArea);
            figure.Children.Add(Lit(new Rect(71, 123, 82, 82), wheelRim));

            // ④ 손 (빨간 유리): 뒤의 유령과 운전대가 비침
            Path paleWheel = Fill(wheel, Brushes.White);
            paleWheel.Opacity = 0.55;
            Brush handFill = Seen(
                Behind(Fill(ghost, red), paleWheel),
                RedTint());
            for (int i = 0; i < 2; i++) AddHand(figure, handShapes[i], handMoves[i], handFill);
            return root;
        }

        void AddHand(Canvas parent, Geometry shape, Transform place, Brush fill)
        {
            Rect area = new Rect(-24, -24, 48, 48), light = new Rect(-HandRadius, -HandRadius, HandRadius * 2, HandRadius * 2);
            Geometry circle = NewHand();
            FrameworkElement shadow = Bake(area, scale * Zoom, Shadow(circle, 2));
            shadow.RenderTransform = place;
            parent.Children.Add(shadow);
            parent.Children.Add(Fill(shape, fill));
            FrameworkElement rim = Bake(area, scale * Zoom, Lit(light, Rim(circle, 1.5, 0.8, 0.35)), Lit(light, Rim(circle, 1.6, 1.1, 0.95)));
            rim.RenderTransform = place;
            parent.Children.Add(rim);
        }

        // 유리 색: 하얀 서리 유리(운전대·컵), 빨간 유리(손)
        static Path Frost()
        {
            return Cover(Absolute(new Point(62, -40), new Point(198, 300), Stop(0xB8FFFFFF, 0), Stop(0x73F4EEFF, 0.6), Stop(0x66E2DAFF, 1)));
        }

        static Path RedTint()
        {
            return Cover(Absolute(new Point(62, -40), new Point(198, 300), Stop(0xD1FF8E86, 0), Stop(0xE6E02A4A, 1)));
        }

        const double Zoom = 1.18;

        // 운전대 중심으로 돌림
        void Spin(FrameworkElement part, Rect area)
        {
            RotateTransform spin = new RotateTransform();
            spin.CenterX = WheelCenter.X - area.X;
            spin.CenterY = WheelCenter.Y - area.Y;
            System.Windows.Data.BindingOperations.SetBinding(spin, RotateTransform.AngleProperty,
                new System.Windows.Data.Binding("Angle") { Source = wheelTurn });
            part.RenderTransform = spin;
        }

        // 도형들을 그림 한 장으로 구워 둠 (area: 잘라 낼 자리, density: 1칸의 픽셀 수)
        static BitmapSource Shoot(Rect area, double density, params UIElement[] parts)
        {
            Canvas canvas = new Canvas();
            canvas.Width = area.Width;
            canvas.Height = area.Height;
            foreach (UIElement part in parts)
            {
                Canvas.SetLeft(part, -area.X);
                Canvas.SetTop(part, -area.Y);
                canvas.Children.Add(part);
            }
            canvas.Measure(area.Size);
            canvas.Arrange(new Rect(area.Size));
            RenderTargetBitmap bitmap = new RenderTargetBitmap((int)Math.Ceiling(area.Width * density), (int)Math.Ceiling(area.Height * density),
                96 * density, 96 * density, PixelFormats.Pbgra32);
            bitmap.Render(canvas);
            bitmap.Freeze();
            return bitmap;
        }

        static Image Bake(Rect area, double density, params UIElement[] parts)
        {
            Image image = new Image();
            image.Source = Shoot(area, density, parts);
            image.Width = area.Width;
            image.Height = area.Height;
            image.Stretch = Stretch.Fill;
            Canvas.SetLeft(image, area.X);
            Canvas.SetTop(image, area.Y);
            return image;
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

        FrameworkElement Pupil()
        {
            Canvas pupil = new Canvas();
            pupil.Children.Add(Fill(new EllipseGeometry(new Point(), 10, 12),
                Radial(0.45, 0.68, Stop(0xFF4F92F0, 0), Stop(0xFF2459BC, 0.5), Stop(0xFF112C66, 1))));
            pupil.Children.Add(Fill(new EllipseGeometry(new Point(-1, -7), 5.5, 3.2), Linear(0, 0, 0, 1, Stop(0x99FFFFFF, 0), Stop(0x00FFFFFF, 1))));
            Path gleam = Fill(Geometry.Parse("M-6,5 Q0,11 6,5 Q0,8.5 -6,5 Z"), new SolidColorBrush(Rgb(0xFF9CCBFF)));
            gleam.Opacity = 0.3;
            pupil.Children.Add(gleam);
            pupil.Children.Add(Fill(new EllipseGeometry(new Point(-4, -6), 3, 3), Brushes.White));
            return Bake(new Rect(-11, -13, 22, 26), scale * Zoom, pupil);
        }

        static Path Fill(Geometry shape, Brush brush)
        {
            Path path = new Path();
            path.Data = shape;
            path.Fill = brush;
            return path;
        }

        static Path Shadow(Geometry shape, double down)
        {
            Path path = Fill(shape, Brushes.Black);
            path.Opacity = 0.25;
            path.Effect = Blur(2);
            path.RenderTransform = new TranslateTransform(0, down);
            return path;
        }

        // 가장자리 안쪽으로 번지는 빛 띠
        static Canvas Rim(Geometry shape, double width, double blur, double opacity)
        {
            Path band = new Path();
            band.Data = shape;
            band.Stroke = Brushes.White;
            band.StrokeThickness = width * 2;
            band.Opacity = opacity;
            band.Effect = Blur(blur);
            Canvas rim = new Canvas();
            rim.Clip = shape;
            rim.Children.Add(band);
            return rim;
        }

        // 왼쪽 위와 오른쪽 아래가 밝은 빛
        static Canvas Lit(Rect light, UIElement part)
        {
            Canvas lit = new Canvas();
            lit.OpacityMask = Absolute(light.TopLeft, light.BottomRight,
                Stop(0xFFFFFFFF, 0), Stop(0x73FFFFFF, 0.4), Stop(0x40FFFFFF, 0.6), Stop(0xE6FFFFFF, 1));
            lit.Children.Add(part);
            return lit;
        }

        // 유리 뒤로 흐리게 비치는 그림
        static Canvas Behind(params UIElement[] parts)
        {
            Canvas blurred = new Canvas();
            blurred.Effect = Blur(3.2);
            blurred.Children.Add(Cover(new SolidColorBrush(Rgb(0xFF2A2C78))));
            foreach (UIElement part in parts) blurred.Children.Add(part);
            return blurred;
        }

        static Path Cover(Brush brush) { return Fill(new RectangleGeometry(new Rect(0, 0, 265, 265)), brush); }

        Brush Seen(params UIElement[] parts)
        {
            Rect all = new Rect(0, 0, 265, 265);
            ImageBrush brush = new ImageBrush(Shoot(all, scale * Zoom, parts));
            brush.ViewportUnits = BrushMappingMode.Absolute;
            brush.Viewport = all;
            brush.Transform = bodyMove;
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
