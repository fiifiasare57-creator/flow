using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace TopBar
{
    // The app window: a small live copy of the desktop to arrange, plus the widget settings.
    partial class Desk
    {
        static readonly Dictionary<string, string> Titles = new Dictionary<string, string>
        {
            { "Main", "Music and controls" }, { "Weather", "Weather" }, { "Focus", "Focus timer" },
            { "Tasks", "Tasks" }, { "Calendar", "Calendar" }, { "System", "System meters" }
        };

        // Short names and icons for the tiles.
        static readonly Dictionary<string, string[]> Tiles = new Dictionary<string, string[]>
        {
            { "Main", new[] { "Music", "\uE8D6" } }, { "Weather", new[] { "Weather", "\uE753" } }, { "Focus", new[] { "Focus", "\uE916" } },
            { "Tasks", new[] { "Tasks", "\uE9D5" } }, { "Calendar", new[] { "Calendar", "\uE787" } }, { "System", new[] { "System", "\uE950" } }
        };

        // The window shows the blurred wallpaper that lies behind it, so it reads as glass.
        void PaintGlass(FrameworkElement view, double left, double top)
        {
            double sw = SystemParameters.PrimaryScreenWidth, sh = SystemParameters.PrimaryScreenHeight;
            ((Border)view.FindName("Glass")).Background = new ImageBrush(backdrop)
            {
                ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
                Viewbox = new Rect((left + 18) / sw, (top + 18) / sh, (view.Width - 36) / sw, (view.Height - 36) / sh),
                Stretch = Stretch.Fill
            };
        }

        readonly HashSet<string> off = new HashSet<string>();
        string OffFile { get { return Path.Combine(Home, "off.txt"); } }
        Window studio;

        void LoadOff()
        {
            try { foreach (var name in File.ReadAllLines(OffFile)) if (Movable.Contains(name)) off.Add(name); }
            catch { }
            foreach (var name in off) Get<FrameworkElement>(name).Visibility = Visibility.Collapsed;
        }

        void SetWidget(string name, bool on)
        {
            if (on) off.Remove(name); else off.Add(name);
            Get<FrameworkElement>(name).Visibility = on && (name == "Main" || !hidden) ? Visibility.Visible : Visibility.Collapsed;
            try { File.WriteAllLines(OffFile, off); } catch { }
        }

        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        static bool StartsWithWindows
        {
            get { using (var key = Registry.CurrentUser.OpenSubKey(RunKey)) return key != null && key.GetValue("Flow") != null; }
            set
            {
                using (var key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    // --startup keeps this window closed when Windows starts the widgets.
                    if (value) key.SetValue("Flow", "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\" --startup");
                    else key.DeleteValue("Flow", false);
                }
            }
        }

        void PutBack()
        {
            DefaultLayout();
            foreach (var name in Movable) Frost(Get<ContentControl>(name));
            SaveLayout();
        }

        public void OpenStudio()
        {
            if (studio == null)
            {
                var view = BuildStudio();
                studio = new Window
                {
                    Title = "Flow", SizeToContent = SizeToContent.WidthAndHeight, ResizeMode = ResizeMode.CanMinimize,
                    WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent,
                    WindowStartupLocation = WindowStartupLocation.CenterScreen, Content = view
                };
                var window = studio;
                window.LocationChanged += (s, e) => PaintGlass(view, window.Left, window.Top);
                window.Loaded += (s, e) => PaintGlass(view, window.Left, window.Top);
                ((FrameworkElement)view.FindName("Bar")).MouseLeftButtonDown += (s, e) => window.DragMove();
                ((Button)view.FindName("Minimise")).Click += (s, e) => window.WindowState = WindowState.Minimized;
                ((Button)view.FindName("Shut")).Click += (s, e) => window.Close();
                studio.Closed += (s, e) =>
                {
                    studio = null;
                    if (tray != null && !closing) tray.ShowBalloonTip(4000, "Flow is still running", "Your widgets stay on the desktop. Use this icon to open the app again.", System.Windows.Forms.ToolTipIcon.Info);
                };
                studio.Show();
            }
            studio.WindowState = WindowState.Normal;
            studio.Activate();
        }

        FrameworkElement BuildStudio()
        {
            FrameworkElement view;
            using (var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("Studio.xaml"))
                view = (FrameworkElement)XamlReader.Load(s);
            Func<string, object> find = view.FindName;
            var map = (Canvas)find("Map");
            var status = (TextBlock)find("Status");

            view.Resources["Accent"] = new SolidColorBrush(Accent);
            double scale = map.Width / Width;
            map.Height = Height * scale;
            map.Background = new ImageBrush(backdrop);
            map.Clip = new RectangleGeometry(new Rect(0, 0, map.Width, map.Height), 17, 17);

            var copies = new Dictionary<string, Border>();
            Action place = () =>
            {
                foreach (var name in Movable)
                {
                    var card = Get<FrameworkElement>(name);
                    Canvas.SetLeft(copies[name], Canvas.GetLeft(card) * scale);
                    Canvas.SetTop(copies[name], Canvas.GetTop(card) * scale);
                }
            };

            foreach (var each in Movable)
            {
                string name = each;
                var card = Get<FrameworkElement>(name);
                var copy = new Border
                {
                    Width = card.Width * scale, Height = card.Height * scale, CornerRadius = new CornerRadius(8), Cursor = Cursors.SizeAll,
                    BorderThickness = new Thickness(1), ToolTip = Titles[name]
                };
                copies[name] = copy;
                map.Children.Add(copy);

                // The copy shows the real widget, so it stays live. A widget that is off shows as an outline.
                Action paint = () =>
                {
                    bool on = !off.Contains(name);
                    copy.Background = on ? (Brush)new VisualBrush(card) { Stretch = Stretch.Fill } : Brushes.Transparent;
                    copy.BorderBrush = new SolidColorBrush(Color.FromArgb((byte)(on ? 0 : 110), 255, 255, 255));
                    copy.Child = on ? null : new TextBlock { Text = Titles[name] + " (off)", FontSize = 10, Opacity = 0.7,
                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                };
                paint();

                var toggle = new CheckBox { Style = (Style)view.FindResource("Tile"), Content = Tiles[name][0], Tag = Tiles[name][1],
                    ToolTip = Titles[name], IsChecked = !off.Contains(name) };
                toggle.Click += (s, e) => { SetWidget(name, toggle.IsChecked == true); paint(); };
                ((WrapPanel)find("Widgets")).Children.Add(toggle);

                Point from = new Point();
                double x = 0, y = 0;
                copy.MouseLeftButtonDown += (s, e) =>
                {
                    from = e.GetPosition(map);
                    x = Canvas.GetLeft(card);
                    y = Canvas.GetTop(card);
                    copy.CaptureMouse();
                };
                copy.MouseMove += (s, e) =>
                {
                    if (!copy.IsMouseCaptured) return;
                    var now = e.GetPosition(map);
                    Place(name, x + (now.X - from.X) / scale, y + (now.Y - from.Y) / scale);
                    Frost(Get<ContentControl>(name));
                    place();
                };
                copy.MouseLeftButtonUp += (s, e) =>
                {
                    if (!copy.IsMouseCaptured) return;
                    copy.ReleaseMouseCapture();
                    SaveLayout();
                };
            }
            place();

            ((Button)find("Reset")).Click += (s, e) => { PutBack(); place(); };
            ((Button)find("Saver")).Click += (s, e) => Process.Start(System.Reflection.Assembly.GetExecutingAssembly().Location, "/s");
            var picture = (Button)find("Picture");
            picture.Click += async (s, e) =>
            {
                string file = Path.Combine(Home, "lockscreen.png");
                picture.IsEnabled = false;
                status.Text = "Making the picture...";
                try
                {
                    var made = Process.Start(System.Reflection.Assembly.GetExecutingAssembly().Location, "--lock-picture \"" + file + "\"");
                    bool done = await Task.Run(() => made.WaitForExit(60000));
                    if (done && File.Exists(file))
                    {
                        status.Text = "Saved as lockscreen.png. Choose it in Settings, Personalisation, Lock screen.";
                        Process.Start("explorer.exe", "/select,\"" + file + "\"");
                    }
                    else status.Text = "The picture could not be made.";
                }
                catch (Exception ex) { status.Text = "The picture could not be made. " + ex.Message; }
                picture.IsEnabled = true;
            };

            var city = (TextBox)find("City");
            var cityHint = (TextBlock)find("CityHint");
            city.TextChanged += (s, e) => cityHint.Visibility = city.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            try { city.Text = File.ReadAllText(CityFile).Trim(); } catch { }
            Func<Task> setCity = async () =>
            {
                string wanted = city.Text.Trim();
                if (wanted.Length == 0) return;
                status.Text = "Getting the weather...";
                try
                {
                    var w = await Task.Run(() => FetchWeather(wanted));
                    File.WriteAllText(CityFile, wanted);
                    ShowWeather(w.City, w.Now, w.Code, w.High, w.Low);
                    status.Text = "Weather set to " + w.City + ".";
                }
                catch { status.Text = "No weather for that city. Check the spelling and your internet."; }
            };
            ((Button)find("SetCity")).Click += async (s, e) => await setCity();
            city.KeyDown += async (s, e) => { if (e.Key == Key.Enter) await setCity(); };

            var task = (TextBox)find("Task");
            var note = (TextBlock)find("TaskNote");
            task.TextChanged += (s, e) => note.Visibility = task.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            Action addTask = () =>
            {
                if (task.Text.Trim().Length == 0) return;
                tasks.Add(new KeyValuePair<bool, string>(false, task.Text.Trim()));
                status.Text = "Added to your tasks.";
                task.Text = "";
                SaveTasks();
            };
            ((Button)find("AddTask")).Click += (s, e) => addTask();
            task.KeyDown += (s, e) => { if (e.Key == Key.Enter) addTask(); };

            var startup = (CheckBox)find("Startup");
            startup.IsChecked = StartsWithWindows;
            startup.Click += (s, e) => StartsWithWindows = startup.IsChecked == true;
            var above = (CheckBox)find("OnTop");
            above.IsChecked = onTop;
            above.Click += (s, e) => { onTop = above.IsChecked == true; if (handle != IntPtr.Zero) SendToDesktop(); };
            var fix = (CheckBox)find("Lock");
            fix.IsChecked = locked;
            fix.Click += (s, e) => locked = fix.IsChecked == true;
            ((Button)find("Quit")).Click += (s, e) => Close();
            return view;
        }

        // Draws the app window into a picture file without showing anything.
        public static void DrawStudio(string file)
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Startup += (s, e) =>
            {
                try
                {
                    var desk = new Desk();
                    desk.LoadLayout();
                    var screen = new Size(desk.Width, desk.Height);
                    desk.root.Measure(screen);
                    desk.root.Arrange(new Rect(screen));
                    foreach (var name in Movable) desk.Frost(desk.Get<ContentControl>(name));
                    desk.root.UpdateLayout();
                    var view = desk.BuildStudio();
                    var size = new Size(view.Width, view.Height);
                    view.Measure(size);
                    view.Arrange(new Rect(size));
                    desk.PaintGlass(view, (desk.Width - view.Width) / 2, (desk.Height - view.Height) / 2);
                    view.UpdateLayout();
                    var bmp = new RenderTargetBitmap((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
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
