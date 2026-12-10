// 커피를 구걸하는 유령: 운전대 대신 컵을 듦.
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace GhostDrivers
{
    partial class GhostIcon
    {
        const string CupShape = "M109,146 L163,146 L156,202 C155.5,206.5 147,209.5 136,209.5 C125,209.5 116.5,206.5 116,202 Z";
        static readonly Point CupCenter = new Point(136, 178);

        readonly TranslateTransform cupMove = new TranslateTransform();
        readonly RotateTransform cupTurn = new RotateTransform(0, CupCenter.X, CupCenter.Y);

        // 4초마다 한 번씩 빈 컵을 짤랑짤랑 흔듦
        void ShakeCup(double seconds, double strength)
        {
            const double period = 4, length = 0.8;
            double time = seconds % period;
            cupTurn.Angle = time > length ? 0 : Math.Sin(time * 2 * Math.PI * 5) * Math.Sin(time / length * Math.PI) * 7 * strength;
        }

        // 구걸: 처진 눈썹, 고마움: 웃는 눈
        void AddFace(Canvas body)
        {
            if (Mood == GhostMood.Begging)
                body.Children.Add(Line("M93,73 Q101,65 113,63 M173,73 Q165,65 153,63", Rgb(0xFFB91F3F), 5));
            else
                body.Children.Add(Line("M100,95 A13.46,13.46 0 0 1 126,95 M146,95 A13.46,13.46 0 0 1 172,95", Colors.White, 7));
        }

        FrameworkElement BigPupil()
        {
            Canvas pupil = new Canvas();
            pupil.Children.Add(Fill(new EllipseGeometry(new Point(), 13, 15.5),
                Radial(0.45, 0.68, Stop(0xFF4F92F0, 0), Stop(0xFF2459BC, 0.5), Stop(0xFF112C66, 1))));
            pupil.Children.Add(Fill(new EllipseGeometry(new Point(-5, -7), 4.6, 4.6), Brushes.White));
            pupil.Children.Add(Fill(new EllipseGeometry(new Point(5, 7), 2.4, 2.4), Brushes.White));
            return Bake(new Rect(-14, -17, 28, 34), scale * Zoom, pupil);
        }

        void AddCup(Canvas figure, Geometry ghost, Brush red)
        {
            Geometry cup = Geometry.Combine(Geometry.Parse(CupShape), new EllipseGeometry(new Point(136, 145), 31, 10.5),
                GeometryCombineMode.Union, null, 0.02, ToleranceType.Absolute);
            cupTurn.Angle = 0;
            Canvas held = new Canvas();   // 컵과 손은 함께 움직임
            TransformGroup move = new TransformGroup();
            move.Children.Add(cupTurn);
            move.Children.Add(cupMove);
            held.RenderTransform = move;
            figure.Children.Add(held);

            Rect area = new Rect(94, 98, 84, 124), light = new Rect(104, 134, 64, 77);
            held.Children.Add(Bake(area, scale * Zoom, Shadow(cup, 2)));
            held.Children.Add(Fill(cup, Seen(Behind(Fill(ghost, red)), Frost())));
            held.Children.Add(Bake(area, scale * Zoom,
                Lit(light, Rim(cup, 1.5, 0.8, 0.35)), Lit(light, Rim(cup, 1.6, 1.1, 0.95)), Coffee(), Bean()));

            Path paleCup = Fill(cup, Brushes.White);
            paleCup.Opacity = 0.55;
            Brush handFill = Seen(Behind(Fill(ghost, red), paleCup), RedTint());
            foreach (double side in new[] { -33.0, 33.0 })
            {
                Point place = new Point(CupCenter.X + side, CupCenter.Y);
                AddHand(held, new EllipseGeometry(place, HandRadius, HandRadius), new TranslateTransform(place.X, place.Y), handFill);
            }
        }

        // 컵 속: 구걸할 땐 비어 있고, 고마울 땐 김이 나는 커피
        Canvas Coffee()
        {
            Canvas inside = new Canvas();
            inside.Children.Add(Fill(new EllipseGeometry(new Point(136, 145), 25, 7), new SolidColorBrush(Rgb(0xD96B1B36))));
            if (Mood == GhostMood.Begging) return inside;
            inside.Children.Add(Fill(new EllipseGeometry(new Point(136, 144), 24, 6.2), new SolidColorBrush(Rgb(0xFF7A4A35))));
            Path steam = Line("M122,146 q-4.5,-4 0,-8 t0,-8 t0,-8 M136,147 q-4.5,-5.25 0,-10.5 t0,-10.5 t0,-10.5 M150,146 q-4.5,-4 0,-8 t0,-8 t0,-8", Colors.White, 3);
            steam.Stroke = Linear(0, 0, 0, 1, Stop(0x33FFFFFF, 0), Stop(0xE6FFFFFF, 0.6), Stop(0xE6FFFFFF, 1));   // 위로 갈수록 옅어짐
            inside.Children.Add(steam);
            return inside;
        }

        static Canvas Bean()
        {
            Canvas bean = new Canvas();
            bean.Children.Add(Fill(new EllipseGeometry(new Point(), 8, 11), new SolidColorBrush(Rgb(0xFF7A4A35))));
            bean.Children.Add(Line("M0,-10 Q-5,-3 0,0 Q5,3 0,10", Rgb(0xFFF6DCCB), 2));
            TransformGroup place = new TransformGroup();
            place.Children.Add(new RotateTransform(30));
            place.Children.Add(new TranslateTransform(CupCenter.X, CupCenter.Y));
            bean.RenderTransform = place;
            return bean;
        }

        static Path Line(string shape, Color color, double width)
        {
            Path line = new Path();
            line.Data = Geometry.Parse(shape);
            line.Stroke = new SolidColorBrush(color);
            line.StrokeThickness = width;
            line.StrokeStartLineCap = line.StrokeEndLineCap = PenLineCap.Round;
            return line;
        }
    }
}
