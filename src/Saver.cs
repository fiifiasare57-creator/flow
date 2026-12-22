using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TopBar
{
    // The screensaver and the lock screen picture are drawn from the same cards as the desktop widgets.
    partial class Desk
    {
        // Hides the parts that only make sense when you can click them.
        void ViewOnly()
        {
            LoadLayout();
            ((FrameworkElement)((FrameworkElement)((FrameworkElement)Get<TextBox>("Query").Parent).Parent).Parent).Visibility = Visibility.Hidden;
            foreach (var name in new[] { "Toggle", "Gear" }) Get<Button>(name).Visibility = Visibility.Hidden;
            Get<TextBox>("NewTask").Visibility = Visibility.Hidden;
            Get<TextBlock>("TaskHint").Visibility = Visibility.Hidden;
            foreach (var name in Movable) Frost(Get<ContentControl>(name));
        }

        // Full screen until a key, click or mouse movement. Locking and passwords stay with Windows.
        public static void RunSaver()
        {
            var desk = new Desk();
            desk.ViewOnly();
            var cards = desk.root;
            desk.Content = null;
            cards.IsHitTestVisible = false;
            var back = new Grid { Background = new ImageBrush(desk.backdrop) };
            back.Children.Add(cards);
            var window = new Window
            {
                WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true,
                Left = 0, Top = 0, Width = SystemParameters.PrimaryScreenWidth, Height = SystemParameters.PrimaryScreenHeight,
                Content = back, Cursor = Cursors.None
            };
            var started = DateTime.UtcNow;
            Point? first = null;
            window.KeyDown += (s, e) => window.Close();
            window.MouseDown += (s, e) => window.Close();
            window.MouseMove += (s, e) =>
            {
                var here = e.GetPosition(window);
                if (first == null || DateTime.UtcNow - started < TimeSpan.FromSeconds(1)) { first = here; return; }
                if ((here - first.Value).Length > 12) window.Close();
            };
            window.Loaded += (s, e) =>
            {
                window.Activate();
                desk.StartLive();
            };
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            window.Closed += (s, e) => app.Shutdown();
            window.Show();
            app.Run();
        }

        // Draws a view into a picture file without showing anything. "still" is for the real lock screen,
        // which cannot change, so it leaves out whatever would go out of date within minutes.
        public static void DrawView(string file, bool still)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Startup += async (s, e) =>
            {
                try
                {
                    var desk = new Desk();
                    desk.ViewOnly();
                    if (still)
                    {
                        // Windows puts its own clock at the bottom left, so the cards go on the right.
                        foreach (var name in new[] { "Main", "Weather", "Focus", "System" }) desk.Get<FrameworkElement>(name).Visibility = Visibility.Hidden;
                        var days = desk.Get<System.Windows.Controls.Primitives.UniformGrid>("Days");
                        foreach (var cell in days.Children.OfType<Border>()) cell.Background = null;   // no "today" to go stale
                        desk.Get<TextBlock>("TaskCount").Text = "";
                        desk.Get<TextBlock>("TaskCount").Visibility = Visibility.Hidden;
                        desk.Place("Calendar", desk.Width - 268, desk.Height / 2 - 212);
                        var tasks = desk.Get<FrameworkElement>("Tasks");
                        tasks.Width = 250;
                        desk.Place("Tasks", desk.Width - 268, desk.Height / 2 + 42);
                        foreach (var name in new[] { "Calendar", "Tasks" }) desk.Frost(desk.Get<ContentControl>(name));
                    }
                    else
                    {
                        desk.Tick();
                        desk.RefreshBattery();
                        await desk.RefreshControls();
                        await desk.RefreshMedia();
                        await desk.RefreshWeather();
                        desk.UpdateSystem();
                        await Task.Delay(800);
                        desk.UpdateSystem();
                    }

                    var size = new Size(SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight);
                    var cards = desk.root;
                    desk.Content = null;
                    var back = new Grid { Background = new ImageBrush(desk.backdrop) };
                    back.Children.Add(cards);
                    back.Measure(size);
                    back.Arrange(new Rect(size));
                    back.UpdateLayout();
                    foreach (var name in Movable) desk.Frost(desk.Get<ContentControl>(name));
                    back.UpdateLayout();
                    var bmp = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
                    bmp.Render(back);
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
