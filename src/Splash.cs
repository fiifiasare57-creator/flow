using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace TopBar
{
    // The opening screen: "Flow." on glass, with a line of light flowing in underneath.
    partial class Desk
    {
        static Duration Ms(int ms) { return new Duration(TimeSpan.FromMilliseconds(ms)); }

        // Everything rests at its finished look; the animations only say where each part starts from.
        static void Enter(IAnimatable part, DependencyProperty property, double from, double to, int delay, int length)
        {
            var frames = new DoubleAnimationUsingKeyFrames();
            frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.Zero)));
            frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(from, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay))));
            frames.KeyFrames.Add(new EasingDoubleKeyFrame(to, KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(delay + length)),
                new CubicEase { EasingMode = EasingMode.EaseOut }));
            part.BeginAnimation(property, frames);
        }

        FrameworkElement BuildSplash(double left, double top, bool animate)
        {
            const double width = 480, height = 280;
            double sw = SystemParameters.PrimaryScreenWidth, sh = SystemParameters.PrimaryScreenHeight;
            var light = Color.FromRgb(126, 214, 255);

            var card = new Border
            {
                CornerRadius = new CornerRadius(34), BorderThickness = new Thickness(1.2),
                BorderBrush = new LinearGradientBrush(Color.FromArgb(150, 255, 255, 255), Color.FromArgb(30, 255, 255, 255), 60),
                Background = new ImageBrush(backdrop)
                {
                    ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
                    Viewbox = new Rect(left / sw, top / sh, width / sw, height / sh), Stretch = Stretch.Fill
                }
            };

            var word = new TextBlock
            {
                Text = "Flow", FontFamily = new FontFamily("Segoe UI"), FontWeight = FontWeights.Light, FontSize = 82,
                Foreground = new LinearGradientBrush(Colors.White, Color.FromRgb(170, 226, 255), 90)
            };
            var dot = new Ellipse
            {
                Width = 15, Height = 15, Fill = new SolidColorBrush(light), Margin = new Thickness(6, 0, 0, 21),
                VerticalAlignment = VerticalAlignment.Bottom, RenderTransformOrigin = new Point(0.5, 0.5),
                RenderTransform = new ScaleTransform(1, 1),
                Effect = new DropShadowEffect { Color = light, BlurRadius = 18, ShadowDepth = 0 }
            };
            var name = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, RenderTransform = new TranslateTransform() };
            name.Children.Add(word);
            name.Children.Add(dot);

            // Dash lengths are counted in line widths: one long dash covers the whole wave, so sliding it draws the line.
            const double thickness = 3, dash = 110;
            var wave = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M0,16 C40,-4 80,-4 130,13 C180,30 220,30 260,8"),
                Stroke = new LinearGradientBrush(Color.FromArgb(20, light.R, light.G, light.B), light, 0),
                StrokeThickness = thickness, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round,
                StrokeDashArray = new DoubleCollection { dash, dash }, Width = 260, Height = 30,
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 6, 0, 0)
            };

            var middle = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            middle.Children.Add(name);
            middle.Children.Add(wave);
            card.Child = middle;
            var view = new Grid { Width = width, Height = height };
            view.Children.Add(card);

            if (animate)
            {
                Enter(view, UIElement.OpacityProperty, 0, 1, 0, 300);
                Enter(name, UIElement.OpacityProperty, 0, 1, 150, 500);
                Enter((TranslateTransform)name.RenderTransform, TranslateTransform.YProperty, 22, 0, 150, 650);
                Enter(wave, Shape.StrokeDashOffsetProperty, dash, 0, 450, 1100);
                Enter((ScaleTransform)dot.RenderTransform, ScaleTransform.ScaleXProperty, 0, 1, 750, 350);
                Enter((ScaleTransform)dot.RenderTransform, ScaleTransform.ScaleYProperty, 0, 1, 750, 350);
            }
            return view;
        }

        // Shows the opening screen for about two seconds, then the app window. A click skips it.
        void ShowSplash()
        {
            double left = (SystemParameters.PrimaryScreenWidth - 480) / 2, top = (SystemParameters.PrimaryScreenHeight - 280) / 2;
            var view = BuildSplash(left, top, true);
            var splash = new Window
            {
                Title = "Flow", WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
                ShowInTaskbar = false, Topmost = true, ResizeMode = ResizeMode.NoResize,
                Left = left, Top = top, Width = 480, Height = 280, Content = view
            };
            var wait = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(2200) };
            bool done = false;
            Action finish = () =>
            {
                if (done) return;
                done = true;
                wait.Stop();
                var fade = new DoubleAnimation(0, Ms(280));
                fade.Completed += (s, e) => { splash.Close(); if (!closing) OpenStudio(); };
                view.BeginAnimation(UIElement.OpacityProperty, fade);
            };
            wait.Tick += (s, e) => finish();
            splash.MouseLeftButtonDown += (s, e) => finish();
            splash.Show();
            wait.Start();
        }

        // Draws the finished opening screen into a picture file.
        public static void DrawSplash(string file)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Startup += (s, e) =>
            {
                try
                {
                    var view = new Desk().BuildSplash((SystemParameters.PrimaryScreenWidth - 480) / 2, (SystemParameters.PrimaryScreenHeight - 280) / 2, false);
                    var size = new Size(480, 280);
                    view.Measure(size);
                    view.Arrange(new Rect(size));
                    view.UpdateLayout();
                    var bmp = new RenderTargetBitmap(480, 280, 96, 96, PixelFormats.Pbgra32);
                    bmp.Render(view);
                    var png = new PngBitmapEncoder();
                    png.Frames.Add(BitmapFrame.Create(bmp));
                    using (var f = File.Create(file)) png.Save(f);
                }
                catch (Exception ex) { File.WriteAllText(file + ".error.txt", ex.ToString()); }
                app.Shutdown();
            };
            app.Run();
        }
    }
}
