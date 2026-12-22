using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace TopBar
{
    partial class Desk
    {
        static readonly CultureInfo English = CultureInfo.InvariantCulture;

        void SetUpCards()
        {
            DrawClockFace();
            Tick();
            DrawCalendar();
            SetUpFocus();
            SetUpTasks();
            SetUpWeather();
            Get<Button>("Toggle").Click += (s, e) => ShowOthers(hidden);
            Get<Button>("Gear").Click += (s, e) => Menu().Show(System.Windows.Forms.Cursor.Position);
        }

        void StartLive()
        {
            var second = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            int count = 0;
            DateTime day = DateTime.Today;
            second.Tick += async (s, e) =>
            {
                count++;
                Tick();
                UpdateSystem();
                if (day != DateTime.Today) { day = DateTime.Today; DrawCalendar(); }
                await RefreshMedia();
                if (count % 4 == 0) { RefreshBattery(); await RefreshControls(); }
                if (count % 10 == 0) LoadWallpaper();
                if (count % 1800 == 0) await RefreshWeather();
            };
            second.Start();
            RefreshBattery();
            var first = RefreshControls();
            var music = RefreshMedia();
            var weather = RefreshWeather();
        }

        void ShowOthers(bool show)
        {
            hidden = !show;
            foreach (var name in Movable.Skip(1))
                Get<FrameworkElement>(name).Visibility = show && !off.Contains(name) ? Visibility.Visible : Visibility.Collapsed;
            Get<TextBlock>("ToggleGlyph").Text = show ? "\uE70D" : "\uE70E";
        }

        // ---- Clock ----
        readonly Line hourHand = Hand(4, Colors.White), minuteHand = Hand(3, Colors.White), secondHand = Hand(1.2, Color.FromRgb(90, 160, 255));

        static Line Hand(double thickness, Color colour)
        {
            return new Line { X1 = 78, Y1 = 78, StrokeThickness = thickness, Stroke = new SolidColorBrush(colour),
                              StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        }

        static Point At(double turns, double radius, double centre)
        {
            double a = turns * 2 * Math.PI;
            return new Point(centre + radius * Math.Sin(a), centre - radius * Math.Cos(a));
        }

        void DrawClockFace()
        {
            var face = Get<Canvas>("Clock");
            face.Children.Add(new Ellipse { Width = 156, Height = 156, Fill = new SolidColorBrush(Color.FromArgb(20, 255, 255, 255)),
                                            Stroke = new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)) });
            for (int n = 1; n <= 12; n++)
            {
                var number = new TextBlock { Text = n.ToString(), FontSize = 11.5, Width = 20, TextAlignment = TextAlignment.Center };
                var p = At(n / 12.0, 62, 78);
                Canvas.SetLeft(number, p.X - 10);
                Canvas.SetTop(number, p.Y - 8);
                face.Children.Add(number);
            }
            foreach (var hand in new[] { hourHand, minuteHand, secondHand }) face.Children.Add(hand);
            var pin = new Ellipse { Width = 8, Height = 8, Fill = Brushes.White };
            Canvas.SetLeft(pin, 74);
            Canvas.SetTop(pin, 74);
            face.Children.Add(pin);
        }

        static void Point2(Line hand, double turns, double length)
        {
            var p = At(turns, length, 78);
            hand.X2 = p.X;
            hand.Y2 = p.Y;
        }

        void Tick()
        {
            var now = DateTime.Now;
            Point2(hourHand, (now.Hour % 12 + now.Minute / 60.0) / 12, 34);
            Point2(minuteHand, (now.Minute + now.Second / 60.0) / 60, 50);
            Point2(secondHand, now.Second / 60.0, 56);
            Get<TextBlock>("DateText").Text = now.ToString("ddd, MMM d", English);
        }

        // ---- Calendar ----
        void DrawCalendar()
        {
            var today = DateTime.Today;
            Get<TextBlock>("Month").Text = today.ToString("MMMM yyyy", English);
            var days = Get<System.Windows.Controls.Primitives.UniformGrid>("Days");
            days.Children.Clear();
            foreach (var name in new[] { "Mo", "Tu", "We", "Th", "Fr", "Sa", "Su" })
                days.Children.Add(new TextBlock { Text = name, FontSize = 10.5, Opacity = 0.5, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 0, 0, 4) });
            var first = new DateTime(today.Year, today.Month, 1);
            for (int i = 0; i < ((int)first.DayOfWeek + 6) % 7; i++) days.Children.Add(new Border());
            for (int d = 1; d <= DateTime.DaysInMonth(today.Year, today.Month); d++)
            {
                var cell = new Border { Width = 26, Height = 26, CornerRadius = new CornerRadius(13) };
                cell.Child = new TextBlock { Text = d.ToString(), FontSize = 11.5, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                if (d == today.Day) cell.Background = new SolidColorBrush(Color.FromArgb(235, Accent.R, Accent.G, Accent.B));
                days.Children.Add(cell);
            }
        }

        // A ring that is filled clockwise from the top by the given share.
        static void Arc(System.Windows.Shapes.Path path, double share, double size, double thickness)
        {
            share = Math.Max(0, Math.Min(0.999, share));
            double r = (size - thickness) / 2, c = size / 2;
            if (share <= 0.001) { path.Data = null; return; }
            var figure = new PathFigure { StartPoint = At(0, r, c) };
            figure.Segments.Add(new ArcSegment(At(share, r, c), new Size(r, r), 0, share > 0.5, SweepDirection.Clockwise, true));
            path.Data = new PathGeometry(new[] { figure });
        }

        // ---- Focus timer: 25 minutes of work, then 5 of rest ----
        readonly DispatcherTimer focusTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        bool resting, running;
        TimeSpan left = TimeSpan.FromMinutes(25);
        DateTime ends;

        TimeSpan Whole { get { return TimeSpan.FromMinutes(resting ? 5 : 25); } }

        void SetUpFocus()
        {
            Get<Button>("FocusGo").Click += (s, e) =>
            {
                if (running) { left = ends - DateTime.UtcNow; running = false; focusTimer.Stop(); }
                else { ends = DateTime.UtcNow + left; running = true; focusTimer.Start(); }
                ShowFocus();
            };
            Get<Button>("FocusReset").Click += (s, e) => { running = false; resting = false; focusTimer.Stop(); left = Whole; ShowFocus(); };
            focusTimer.Tick += (s, e) =>
            {
                if (ends - DateTime.UtcNow <= TimeSpan.Zero)
                {
                    running = false;
                    focusTimer.Stop();
                    System.Media.SystemSounds.Exclamation.Play();
                    if (tray != null) tray.ShowBalloonTip(5000, "Flow", resting ? "Break is over." : "Focus time done. Take five.", System.Windows.Forms.ToolTipIcon.Info);
                    resting = !resting;
                    left = Whole;
                }
                ShowFocus();
            };
            ShowFocus();
        }

        void ShowFocus()
        {
            var time = running ? ends - DateTime.UtcNow : left;
            var shown = TimeSpan.FromSeconds(Math.Max(0, Math.Ceiling(time.TotalSeconds)));
            Get<TextBlock>("FocusTime").Text = string.Format("{0}:{1:00}", (int)shown.TotalMinutes, shown.Seconds);
            Get<TextBlock>("FocusTitle").Text = resting ? "Break" : "Focus";
            Get<TextBlock>("FocusGlyph").Text = running ? "\uE769" : "\uE768";
            Arc(Get<System.Windows.Shapes.Path>("FocusArc"), 1 - time.TotalSeconds / Whole.TotalSeconds, 96, 6);
        }

        // ---- Tasks, saved in tasks.txt ----
        readonly List<KeyValuePair<bool, string>> tasks = new List<KeyValuePair<bool, string>>();
        string TaskFile { get { return System.IO.Path.Combine(Home, "tasks.txt"); } }

        void SetUpTasks()
        {
            try
            {
                foreach (var line in File.ReadAllLines(TaskFile))
                    if (line.Length > 2) tasks.Add(new KeyValuePair<bool, string>(line[0] == 'x', line.Substring(2)));
            }
            catch { }
            var box = Get<TextBox>("NewTask");
            box.TextChanged += (s, e) => Get<TextBlock>("TaskHint").Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
            box.KeyDown += (s, e) =>
            {
                if (e.Key != Key.Enter || box.Text.Trim().Length == 0) return;
                tasks.Add(new KeyValuePair<bool, string>(false, box.Text.Trim()));
                box.Text = "";
                SaveTasks();
            };
            DrawTasks();
        }

        void SaveTasks()
        {
            try { File.WriteAllLines(TaskFile, tasks.Select(t => (t.Key ? "x " : "- ") + t.Value)); } catch { }
            DrawTasks();
        }

        void DrawTasks()
        {
            var list = Get<StackPanel>("TaskList");
            list.Children.Clear();
            for (int i = 0; i < tasks.Count; i++)
            {
                int index = i;
                var task = tasks[i];
                var row = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.Hand, Margin = new Thickness(0, 0, 0, 5),
                                          ToolTip = "Click to tick off. Right-click to remove." };
                var mark = new Border { Width = 13, Height = 13, CornerRadius = new CornerRadius(7), BorderThickness = new Thickness(1.3),
                                        BorderBrush = new SolidColorBrush(Color.FromArgb(150, 255, 255, 255)), Margin = new Thickness(0, 0, 8, 0),
                                        Background = task.Key ? Brushes.White : Brushes.Transparent };
                row.Children.Add(mark);
                row.Children.Add(new TextBlock { Text = task.Value, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis,
                                                 Opacity = task.Key ? 0.45 : 1, TextDecorations = task.Key ? TextDecorations.Strikethrough : null });
                row.MouseLeftButtonDown += (s, e) => e.Handled = true;
                row.MouseLeftButtonUp += (s, e) => { tasks[index] = new KeyValuePair<bool, string>(!task.Key, task.Value); SaveTasks(); };
                row.MouseRightButtonUp += (s, e) => { tasks.RemoveAt(index); SaveTasks(); };
                list.Children.Add(row);
            }
            if (tasks.Count == 0) list.Children.Add(new TextBlock { Text = "Nothing on the list yet.", FontSize = 12, Opacity = 0.55 });
            Get<TextBlock>("TaskCount").Text = tasks.Count == 0 ? "" : tasks.Count(t => t.Key) + " of " + tasks.Count + " done";
        }

        // ---- Weather (only after you type a city) ----
        string CityFile { get { return System.IO.Path.Combine(Home, "city.txt"); } }

        void SetUpWeather()
        {
            var box = Get<TextBox>("CityBox");
            box.KeyDown += async (s, e) =>
            {
                if (e.Key != Key.Enter && e.Key != Key.Escape) return;
                if (e.Key == Key.Enter && box.Text.Trim().Length > 0)
                {
                    try { File.WriteAllText(CityFile, box.Text.Trim()); } catch { }
                }
                Get<FrameworkElement>("WeatherShow").Visibility = Visibility.Visible;
                Get<FrameworkElement>("WeatherAsk").Visibility = Visibility.Collapsed;
                await RefreshWeather();
            };
        }

        void AskCity()
        {
            if (Get<FrameworkElement>("WeatherAsk").Visibility == Visibility.Visible) return;
            Get<FrameworkElement>("WeatherShow").Visibility = Visibility.Collapsed;
            Get<FrameworkElement>("WeatherAsk").Visibility = Visibility.Visible;
            var box = Get<TextBox>("CityBox");
            Activate();
            // Focus once the box has appeared.
            Dispatcher.BeginInvoke(new Action(() => Keyboard.Focus(box)), DispatcherPriority.Input);
        }

        static double Number(string json, string name)
        {
            var m = Regex.Match(json, "\"" + name + "\"\\s*:\\s*\\[?\\s*(-?[0-9.]+)");
            return double.Parse(m.Groups[1].Value, English);
        }

        public void ShowWeather(string city, double now, int code, double high, double low)
        {
            Get<TextBlock>("City").Text = city;
            Get<TextBlock>("Temp").Text = Math.Round(now) + "\u00B0";
            Get<TextBlock>("Sky").Text = code == 0 ? "\u2600" : code <= 3 ? "\u26C5" : code >= 95 ? "\u26C8" : code >= 51 ? "\u2614" : "\u2601";
            Get<TextBlock>("Summary").Text = Describe(code);
            Get<TextBlock>("Range").Text = "High " + Math.Round(high) + "\u00B0   Low " + Math.Round(low) + "\u00B0";
        }

        public class Forecast { public string City, Summary; public double Now, High, Low; public int Code; }

        static string Describe(int code)
        {
            return code == 0 ? "Clear" : code <= 3 ? "Partly cloudy" : code <= 48 ? "Fog" : code >= 95 ? "Thunderstorm"
                : code >= 71 && code <= 77 ? "Snow" : "Rain";
        }

        public static Forecast FetchWeather(string city)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (var web = new WebClient { Encoding = System.Text.Encoding.UTF8 })
            {
                string place = web.DownloadString("https://geocoding-api.open-meteo.com/v1/search?count=1&name=" + Uri.EscapeDataString(city));
                string json = web.DownloadString(string.Format(English,
                    "https://api.open-meteo.com/v1/forecast?latitude={0}&longitude={1}&current=temperature_2m,weather_code&daily=temperature_2m_max,temperature_2m_min&timezone=auto&forecast_days=1",
                    Number(place, "latitude"), Number(place, "longitude")));
                // The units block repeats the field names, so read from the values block onwards.
                string current = json.Substring(json.IndexOf("\"current\":")), daily = json.Substring(json.IndexOf("\"daily\":"));
                int code = (int)Number(current, "weather_code");
                return new Forecast
                {
                    City = Regex.Match(place, "\"name\"\\s*:\\s*\"([^\"]+)\"").Groups[1].Value,
                    Code = code, Summary = Describe(code), Now = Number(current, "temperature_2m"),
                    High = Number(daily, "temperature_2m_max"), Low = Number(daily, "temperature_2m_min")
                };
            }
        }

        async Task RefreshWeather()
        {
            string city;
            try { city = File.ReadAllText(CityFile).Trim(); } catch { return; }
            if (city.Length == 0) return;
            try
            {
                var w = await Task.Run(() => FetchWeather(city));
                ShowWeather(w.City, w.Now, w.Code, w.High, w.Low);
            }
            catch
            {
                Get<TextBlock>("Summary").Text = "No weather right now. Click to retype the city.";
            }
        }

        // ---- Processor, memory, disk ----
        [StructLayout(LayoutKind.Sequential)] struct MEMORY
        {
            public uint Length, Load;
            public ulong Total, Free, PageTotal, PageFree, VirtualTotal, VirtualFree, ExtendedFree;
        }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MEMORY m);
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        long lastIdle, lastTotal;

        void Ring(string name, double share)
        {
            Arc(Get<System.Windows.Shapes.Path>(name + "Arc"), share, 62, 5);
            Get<TextBlock>(name + "Text").Text = Math.Round(share * 100) + "%";
        }

        public void UpdateSystem()
        {
            try
            {
                long idle, kernel, user;
                GetSystemTimes(out idle, out kernel, out user);
                long total = kernel + user;
                if (total > lastTotal) Ring("Cpu", Math.Max(0, 1 - (double)(idle - lastIdle) / (total - lastTotal)));
                lastIdle = idle;
                lastTotal = total;
                var memory = new MEMORY { Length = (uint)Marshal.SizeOf(typeof(MEMORY)) };
                GlobalMemoryStatusEx(ref memory);
                Ring("Ram", (double)(memory.Total - memory.Free) / memory.Total);
                var disk = new DriveInfo(System.IO.Path.GetPathRoot(Environment.SystemDirectory));
                Ring("Disk", 1 - (double)disk.AvailableFreeSpace / disk.TotalSize);
            }
            catch { }
        }

        // ---- Search ----
        int searchVersion;

        static string Calculate(string q)
        {
            if (!Regex.IsMatch(q, @"^[\d\s.+\-*/()%]+$") || !Regex.IsMatch(q, @"\d\s*[+\-*/%]\s*[\d(\-]")) return null;
            try
            {
                string expression = Regex.Replace(q, @"\d+(\.\d+)?", m => m.Value.Contains(".") ? m.Value : m.Value + ".0");
                return Math.Round(Convert.ToDouble(new DataTable().Compute(expression, null), English), 8).ToString("0.########", English);
            }
            catch { return null; }
        }

        void SetUpSearch()
        {
            var box = Get<TextBox>("Query");
            var results = Get<ListBox>("Results");
            box.TextChanged += async (s, e) =>
            {
                Get<TextBlock>("Hint").Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
                await RunSearch(box.Text.Trim());
            };
            box.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { HideResults(); Keyboard.ClearFocus(); e.Handled = true; }
                else if ((e.Key == Key.Down || e.Key == Key.Up) && results.Items.Count > 0)
                {
                    results.SelectedIndex = Math.Max(0, Math.Min(results.Items.Count - 1, results.SelectedIndex + (e.Key == Key.Down ? 1 : -1)));
                    results.ScrollIntoView(results.SelectedItem);
                    e.Handled = true;
                }
                else if (e.Key == Key.Enter && results.SelectedItem != null) { Run((Result)((ListBoxItem)results.SelectedItem).Tag); e.Handled = true; }
            };
            results.PreviewMouseLeftButtonUp += (s, e) =>
            {
                var item = ItemsControl.ContainerFromElement(results, (DependencyObject)e.OriginalSource) as ListBoxItem;
                if (item != null) Run((Result)item.Tag);
            };
        }

        void Run(Result r)
        {
            HideResults();
            try { r.Run(); } catch { }
        }

        void HideResults()
        {
            Get<TextBox>("Query").Text = "";
            Get<FrameworkElement>("Found").Visibility = Visibility.Collapsed;
        }

        async Task RunSearch(string q)
        {
            int version = ++searchVersion;
            var list = new List<Result>();
            if (q.Length > 0)
            {
                string answer = Calculate(q);
                if (answer != null) list.Add(new Result { Title = "= " + answer, Detail = "Press Enter to copy", Glyph = "\uE8EF", Run = () => Clipboard.SetText(answer) });
                list.AddRange(Search.Apps(q));
            }
            ShowResults(list);
            if (q.Length < 2) return;
            await Task.Delay(180);
            if (version != searchVersion) return;
            var files = await Task.Run(() => Search.Files(q));
            if (version == searchVersion) ShowResults(list.Concat(files).ToList());
        }

        void ShowResults(List<Result> list)
        {
            var results = Get<ListBox>("Results");
            var card = Get<ContentControl>("Found");
            results.Items.Clear();
            foreach (var r in list)
            {
                var row = new DockPanel();
                row.Children.Add(new TextBlock { Text = r.Glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14, Width = 28, VerticalAlignment = VerticalAlignment.Center });
                var text = new StackPanel();
                text.Children.Add(new TextBlock { Text = r.Title, FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis });
                text.Children.Add(new TextBlock { Text = r.Detail, FontSize = 10.5, Opacity = 0.6, TextTrimming = TextTrimming.CharacterEllipsis });
                row.Children.Add(text);
                results.Items.Add(new ListBoxItem { Content = row, Tag = r });
            }
            card.Visibility = list.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (list.Count == 0) return;
            results.SelectedIndex = 0;
            card.Measure(new Size(420, 340));
            var main = Get<FrameworkElement>("Main");
            double x = Canvas.GetLeft(main) + (760 - 420) / 2, height = card.DesiredSize.Height;
            double y = Canvas.GetTop(main) - height - 10;
            Canvas.SetLeft(card, x);
            Canvas.SetTop(card, y >= 0 ? y : Canvas.GetTop(main) + 274);
            card.UpdateLayout();
            Frost(card);
        }

        // ---- "DeskWidgets.exe --check folder": draws the widgets over your wallpaper into a picture ----
        public static void Check(string folder)
        {
            Directory.CreateDirectory(folder);
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.Startup += async (s, e) =>
            {
                var report = System.IO.Path.Combine(folder, "check.txt");
                try
                {
                    var desk = new Desk();
                    desk.ShowTrack("Spotify", "Now playing", "Snooze", "SZA", null);
                    desk.ShowProgress(TimeSpan.FromSeconds(72), TimeSpan.FromSeconds(201));
                    desk.RefreshBattery();
                    await desk.RefreshControls();
                    desk.UpdateSystem();
                    await Task.Delay(1000);
                    desk.UpdateSystem();
                    desk.Picture(System.IO.Path.Combine(folder, "widgets.png"));
                    File.WriteAllText(report, "ok");
                }
                catch (Exception ex) { File.WriteAllText(report, ex.ToString()); }
                app.Shutdown();
            };
            app.Run();
        }

        // Renders off screen: the blurred wallpaper's sharp original is not included, only a dim copy for context.
        void Picture(string file)
        {
            var size = new Size(Width, Height);
            root.Measure(size);
            root.Arrange(new Rect(size));
            root.UpdateLayout();
            foreach (var name in Movable) Frost(Get<ContentControl>(name));
            root.UpdateLayout();
            var visual = new DrawingVisual();
            using (var d = visual.RenderOpen())
            {
                d.DrawImage(backdrop, new Rect(-Left, -Top, SystemParameters.PrimaryScreenWidth, SystemParameters.PrimaryScreenHeight));
                d.DrawRectangle(new SolidColorBrush(Color.FromArgb(60, 0, 0, 0)), null, new Rect(size));
            }
            var bmp = new RenderTargetBitmap((int)Width, (int)Height, 96, 96, PixelFormats.Pbgra32);
            bmp.Render(visual);
            bmp.Render(root);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(bmp));
            using (var f = File.Create(file)) png.Save(f);
        }
    }
}
