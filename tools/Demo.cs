using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Windows.Foundation;
using Windows.Media.Editing;
using Windows.Media.MediaProperties;
using Windows.Storage;
using IOPath = System.IO.Path;

namespace TopBar
{
    // Makes the website's demo video: drives the real widgets and app window with sample data,
    // draws each step off screen, and joins the pictures into an MP4 with Windows' own video tools.
    // It never records the real screen. Not part of the app; see make-demo.ps1.
    partial class Desk
    {
        static readonly List<KeyValuePair<string, double>> frames = new List<KeyValuePair<string, double>>();

        public static void MakeDemo(string work, string poster)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Startup += (s, e) =>
            {
                try { new Desk().Film(work, poster); }
                catch (Exception ex) { File.WriteAllText(IOPath.Combine(work, "error.txt"), ex.ToString()); }
                app.Shutdown();
            };
            app.Run();
        }

        void Film(string work, string poster)
        {
            const double zoom = 0.72;
            var screen = new Size(Width, Height);
            var full = new Size(SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);

            var cards = root;
            Content = null;
            var scene = new Canvas { Width = full.Width, Height = full.Height, Background = new ImageBrush(backdrop) };
            scene.Children.Add(cards);
            cards.Width = screen.Width;
            cards.Height = screen.Height;
            Tick();
            Get<TextBlock>("BatteryText").Text = "80%";
            UpdateSystem();

            var view = BuildStudio();
            view.LayoutTransform = new ScaleTransform(zoom, zoom);
            view.Visibility = Visibility.Hidden;
            Canvas.SetLeft(view, 8);
            Canvas.SetTop(view, 176);
            scene.Children.Add(view);

            var words = new TextBlock { FontSize = 19, Foreground = Brushes.White, FontFamily = new FontFamily("Segoe UI") };
            var caption = new Border { Child = words, Padding = new Thickness(20, 6, 20, 8), CornerRadius = new CornerRadius(19), Background = new SolidColorBrush(Color.FromArgb(210, 8, 14, 40)) };
            Canvas.SetTop(caption, full.Height - 52);
            scene.Children.Add(caption);

            var pointer = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M0,0 L0,21 L5,16 L9,25 L13,23 L9,15 L16,15 Z"),
                Fill = Brushes.White, Stroke = Brushes.Black, StrokeThickness = 1.2
            };
            var ripple = new Ellipse { Width = 34, Height = 34, Stroke = Brushes.White, StrokeThickness = 2.5, Visibility = Visibility.Hidden };
            scene.Children.Add(ripple);
            scene.Children.Add(pointer);
            var at = new Point(full.Width * 0.62, full.Height * 0.45);

            Action layout = () =>
            {
                scene.Measure(full);
                scene.Arrange(new Rect(full));
                scene.UpdateLayout();
            };
            Action<double> shot = seconds =>
            {
                Canvas.SetLeft(pointer, at.X);
                Canvas.SetTop(pointer, at.Y);
                Canvas.SetLeft(caption, (full.Width - caption.ActualWidth) / 2);
                layout();
                Canvas.SetLeft(caption, (full.Width - caption.ActualWidth) / 2);
                layout();
                var bmp = new RenderTargetBitmap(1280, 720, 96 * 1280 / full.Width, 96 * 720 / full.Height, PixelFormats.Pbgra32);
                bmp.Render(scene);
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(bmp));
                string file = IOPath.Combine(work, "f" + frames.Count.ToString("000") + ".png");
                using (var f = File.Create(file)) png.Save(f);
                frames.Add(new KeyValuePair<string, double>(file, seconds));
            };
            Func<FrameworkElement, Point> middle = element =>
            {
                layout();
                return element.TranslatePoint(new Point(element.ActualWidth / 2, element.ActualHeight / 2), scene);
            };
            Action<Point> glide = to =>
            {
                var from = at;
                for (int i = 1; i <= 7; i++)
                {
                    double t = i / 7.0, k = t * t * (3 - 2 * t);
                    at = new Point(from.X + (to.X - from.X) * k, from.Y + (to.Y - from.Y) * k);
                    shot(0.08);
                }
            };
            Action click = () =>
            {
                Canvas.SetLeft(ripple, at.X - 17);
                Canvas.SetTop(ripple, at.Y - 17);
                ripple.Visibility = Visibility.Visible;
                shot(0.18);
                ripple.Visibility = Visibility.Hidden;
            };
            Action<ButtonBase> press = button => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Action<TextBox, string> type = (box, text) =>
            {
                for (int i = 1; i <= text.Length; i++) { box.Text = text.Substring(0, i); shot(0.09); }
            };

            // Frost needs the cards measured first.
            words.Text = "Widgets that live on your wallpaper";
            layout();
            foreach (var name in Movable) Frost(Get<ContentControl>(name));

            words.Text = "Widgets that live on your wallpaper";
            shot(2.6);

            words.Text = "Start a focus session";
            var go = Get<Button>("FocusGo");
            glide(middle(go));
            click();
            Get<TextBlock>("FocusGlyph").Text = "\uE769";
            for (int second = 0; second <= 3; second++)
            {
                var time = TimeSpan.FromSeconds(25 * 60 - second);
                Get<TextBlock>("FocusTime").Text = string.Format("{0}:{1:00}", (int)time.TotalMinutes, time.Seconds);
                Arc(Get<System.Windows.Shapes.Path>("FocusArc"), (second + 1) * 0.012, 96, 6);
                shot(0.7);
            }

            words.Text = "Open Flow to set it up";
            view.Visibility = Visibility.Visible;
            for (int i = 1; i <= 5; i++) { view.Opacity = i / 5.0; shot(0.07); }
            shot(1.2);

            words.Text = "Add your city for the weather";
            var city = (TextBox)view.FindName("City");
            glide(middle(city));
            click();
            type(city, "London");
            glide(middle((FrameworkElement)view.FindName("SetCity")));
            click();
            ShowWeather("London", 14, 2, 16, 9);
            ((TextBlock)view.FindName("Status")).Text = "Weather set to London.";
            shot(1.8);

            words.Text = "Note what you need to do";
            var task = (TextBox)view.FindName("Task");
            glide(middle(task));
            click();
            type(task, "Finish my project");
            var add = (Button)view.FindName("AddTask");
            glide(middle(add));
            click();
            press(add);
            shot(1.8);

            words.Text = "Turn widgets on and off";
            var tile = (CheckBox)((WrapPanel)view.FindName("Widgets")).Children[Array.IndexOf(Movable, "Calendar")];
            glide(middle(tile));
            foreach (var on in new[] { false, true })
            {
                click();
                tile.IsChecked = on;
                press(tile);
                shot(1.3);
            }

            words.Text = "Drag to arrange your desktop";
            var map = (Canvas)view.FindName("Map");
            var copy = (FrameworkElement)map.Children[Array.IndexOf(Movable, "System")];
            var meters = Get<FrameworkElement>("System");
            double scale = map.Width / Width, x = Canvas.GetLeft(meters), y = Canvas.GetTop(meters);
            glide(middle(copy));
            var held = at;
            click();
            for (int i = 1; i <= 14; i++)
            {
                double t = i / 14.0, dx = -300 * t, dy = -20 * t;
                Place("System", x + dx, y + dy);
                Frost(Get<ContentControl>("System"));
                Canvas.SetLeft(copy, Canvas.GetLeft(meters) * scale);
                Canvas.SetTop(copy, Canvas.GetTop(meters) * scale);
                at = new Point(held.X + dx * scale * zoom, held.Y + dy * scale * zoom);
                shot(0.09);
            }
            shot(1.2);

            words.Text = "Flow, for Windows 10 and 11";
            var shut = (Button)view.FindName("Shut");
            glide(middle(shut));
            click();
            view.Visibility = Visibility.Hidden;
            pointer.Visibility = Visibility.Hidden;
            shot(3);
            File.Copy(frames[frames.Count - 1].Key, poster, true);
        }

        // Joins the pictures into an MP4.
        public static void Encode(string video)
        {
            Task.Run(async () =>
            {
                var film = new MediaComposition();
                foreach (var frame in frames)
                {
                    var picture = await StorageFile.GetFileFromPathAsync(frame.Key).AsTask();
                    film.Clips.Add(await MediaClip.CreateFromImageFileAsync(picture, TimeSpan.FromSeconds(frame.Value)).AsTask());
                }
                var folder = await StorageFolder.GetFolderFromPathAsync(IOPath.GetDirectoryName(video)).AsTask();
                var file = await folder.CreateFileAsync(IOPath.GetFileName(video), CreationCollisionOption.ReplaceExisting).AsTask();
                // Mostly still pictures with no sound, so a low bit rate is plenty and keeps the page light.
                var profile = MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD720p);
                profile.Video.Bitrate = 1400000;
                profile.Audio = null;
                var job = film.RenderToFileAsync(file, MediaTrimmingPreference.Precise, profile);
                while (job.Status == AsyncStatus.Started) Thread.Sleep(200);
                var result = job.GetResults();
                double length = 0;
                foreach (var frame in frames) length += frame.Value;
                File.WriteAllText(IOPath.Combine(IOPath.GetDirectoryName(frames[0].Key), "result.txt"),
                    result + ", " + frames.Count + " pictures, " + Math.Round(length, 1) + " seconds");
            }).Wait();
        }
    }

    static class DemoMaker
    {
        // Arguments: a folder for the pictures, the MP4 to write, and the poster picture to write.
        [STAThread]
        static void Main(string[] args)
        {
            Desk.MakeDemo(args[0], args[2]);
            try { Desk.Encode(args[1]); }
            catch (Exception ex) { File.WriteAllText(IOPath.Combine(args[0], "error.txt"), ex.ToString()); }
        }
    }
}
