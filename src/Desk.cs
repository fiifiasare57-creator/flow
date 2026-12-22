using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace TopBar
{
    // One see-through window over the work area holds every widget. Clicks on the empty parts fall
    // through to the desktop, and the window stays behind other apps like part of the wallpaper.
    partial class Desk : Window
    {
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr FindWindow(string cls, string name);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr")] static extern IntPtr SetWindowLongPtr(IntPtr h, int index, IntPtr value);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern bool SystemParametersInfo(int action, int size, StringBuilder value, int flags);
        [DllImport("user32.dll")] internal static extern bool AllowSetForegroundWindow(int process);
        [StructLayout(LayoutKind.Sequential)] struct WINDOWPOS { public IntPtr h, after; public int x, y, cx, cy; public uint flags; }

        static readonly string[] Movable = { "Main", "Weather", "Focus", "Tasks", "Calendar", "System" };

        readonly Canvas root;
        IntPtr handle;
        bool raised, onTop, locked, hidden, closing;
        internal bool quiet;
        Forms.NotifyIcon tray;
        BitmapSource backdrop;   // the wallpaper, blurred and darkened, the size of the screen
        string wallpaperStamp = "";
        public Color Accent = Color.FromRgb(70, 130, 255);

        static string Home { get { return Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location); } }
        T Get<T>(string name) where T : class { return root.FindName(name) as T; }

        public Desk()
        {
            Title = "Flow";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;

            var area = SystemParameters.WorkArea;
            Left = area.Left;
            Top = area.Top;
            Width = area.Width;
            Height = area.Height;

            using (var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("Widgets.xaml"))
                root = (Canvas)XamlReader.Load(s);
            Content = root;

            DefaultLayout();
            LoadWallpaper();
            SetUpPlayer();
            SetUpControls();
            SetUpSearch();
            SetUpCards();
            SetUpDragging();
            LoadOff();
            Closing += (s, e) => { closing = true; if (studio != null) studio.Close(); };
        }

        // ---- Where the widgets sit ----
        void DefaultLayout()
        {
            double w = Width, h = Height;
            // Leave room for the taskbar even when Windows reports the whole screen (auto-hide).
            double bottom = h >= SystemParameters.PrimaryScreenHeight ? 48 : 0;
            Place("Main", (w - 760) / 2, h - 264 - 14 - bottom);
            // Kept to the right, clear of the desktop icons on the left.
            double right = w - 250 - 18;
            double row = Math.Max(20, Math.Min(384, right - 3 * 218 - 2 * 14 - 20));
            Place("Weather", row, 18);
            Place("Focus", row + 232, 18);
            Place("Tasks", row + 464, 18);
            Place("Calendar", right, 18);
            Place("System", right, 272);
        }

        void Place(string name, double x, double y)
        {
            var card = Get<FrameworkElement>(name);
            Canvas.SetLeft(card, Math.Max(0, Math.Min(Width - card.Width, x)));
            Canvas.SetTop(card, Math.Max(0, Math.Min(Height - (double.IsNaN(card.Height) ? 100 : card.Height), y)));
        }

        string LayoutFile { get { return Path.Combine(Home, "layout.txt"); } }

        void LoadLayout()
        {
            try
            {
                foreach (var line in File.ReadAllLines(LayoutFile))
                {
                    var p = line.Split(' ');
                    if (p.Length == 3 && Movable.Contains(p[0]))
                        Place(p[0], double.Parse(p[1], CultureInfo.InvariantCulture), double.Parse(p[2], CultureInfo.InvariantCulture));
                }
            }
            catch { }
        }

        void SaveLayout()
        {
            try
            {
                File.WriteAllLines(LayoutFile, Movable.Select(n => string.Format(CultureInfo.InvariantCulture, "{0} {1:0} {2:0}",
                    n, Canvas.GetLeft(Get<FrameworkElement>(n)), Canvas.GetTop(Get<FrameworkElement>(n)))));
            }
            catch { }
        }

        void SetUpDragging()
        {
            foreach (var name in Movable)
            {
                var card = Get<ContentControl>(name);
                Point from = new Point();
                double x = 0, y = 0;
                card.MouseLeftButtonDown += (s, e) =>
                {
                    Keyboard.ClearFocus();
                    if (locked)
                    {
                        if (card.Name == "Weather") AskCity();
                        return;
                    }
                    from = e.GetPosition(root);
                    x = Canvas.GetLeft(card);
                    y = Canvas.GetTop(card);
                    card.CaptureMouse();
                };
                card.MouseMove += (s, e) =>
                {
                    if (!card.IsMouseCaptured) return;
                    var now = e.GetPosition(root);
                    Place(card.Name, x + now.X - from.X, y + now.Y - from.Y);
                    Frost(card);
                };
                card.MouseLeftButtonUp += (s, e) =>
                {
                    if (!card.IsMouseCaptured) return;
                    card.ReleaseMouseCapture();
                    bool moved = Math.Abs(Canvas.GetLeft(card) - x) > 3 || Math.Abs(Canvas.GetTop(card) - y) > 3;
                    if (moved) SaveLayout();
                    else if (card.Name == "Weather") AskCity();
                };
            }
        }

        // ---- Frosted glass from the wallpaper ----
        public void LoadWallpaper()
        {
            var path = new StringBuilder(500);
            SystemParametersInfo(0x73, path.Capacity, path, 0);
            string file = path.ToString();
            string stamp = file + (File.Exists(file) ? File.GetLastWriteTimeUtc(file).Ticks.ToString() : "");
            if (stamp == wallpaperStamp && backdrop != null) return;
            wallpaperStamp = stamp;

            double sw = SystemParameters.PrimaryScreenWidth, sh = SystemParameters.PrimaryScreenHeight;
            BitmapSource picture = null;
            try
            {
                if (File.Exists(file))
                {
                    var image = new BitmapImage();
                    image.BeginInit();
                    image.CacheOption = BitmapCacheOption.OnLoad;
                    image.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                    image.UriSource = new Uri(file);
                    image.EndInit();
                    picture = image;
                }
            }
            catch { picture = null; }

            // Blur at a quarter of the screen size: quicker, and softer.
            int w = (int)(sw / 4), h = (int)(sh / 4);
            var canvas = new Grid { Width = w, Height = h, ClipToBounds = true };
            var layer = new System.Windows.Shapes.Rectangle
            {
                Width = w + 40, Height = h + 40, Margin = new Thickness(-20),
                Effect = new BlurEffect { Radius = 14, KernelType = KernelType.Gaussian }
            };
            layer.Fill = picture != null
                ? (Brush)new ImageBrush(picture) { Stretch = Stretch.UniformToFill }
                : new LinearGradientBrush(Color.FromRgb(20, 30, 70), Color.FromRgb(8, 10, 24), 45);
            var holder = new Canvas();
            holder.Children.Add(layer);
            canvas.Children.Add(holder);
            // A deep blue shade keeps white text readable, even on a bright wallpaper.
            canvas.Children.Add(new System.Windows.Shapes.Rectangle { Fill = new SolidColorBrush(Color.FromArgb(115, 8, 12, 34)) });
            canvas.Measure(new Size(w, h));
            canvas.Arrange(new Rect(0, 0, w, h));
            var shot = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            shot.Render(canvas);
            backdrop = shot;

            if (picture != null) Accent = Vivid(picture);
            foreach (var name in Movable.Concat(new[] { "Found" })) Frost(Get<ContentControl>(name));
        }

        // Each card shows the piece of blurred wallpaper that lies directly behind it.
        void Frost(ContentControl card)
        {
            if (backdrop == null) return;
            double x = Canvas.GetLeft(card), y = Canvas.GetTop(card);
            if (double.IsNaN(x)) return;
            double w = card.ActualWidth > 0 ? card.ActualWidth : card.Width, h = card.ActualHeight > 0 ? card.ActualHeight : card.Height;
            if (double.IsNaN(w) || double.IsNaN(h)) return;
            double sw = SystemParameters.PrimaryScreenWidth, sh = SystemParameters.PrimaryScreenHeight;
            var brush = new ImageBrush(backdrop)
            {
                ViewboxUnits = BrushMappingMode.RelativeToBoundingBox,
                Viewbox = new Rect((x + Left) / sw, (y + Top) / sh, w / sw, h / sh),
                Stretch = Stretch.Fill
            };
            card.Background = brush;
        }

        // The strongest colour in the wallpaper, made bright enough to use as the accent.
        static Color Vivid(BitmapSource picture)
        {
            var small = new FormatConvertedBitmap(new TransformedBitmap(picture,
                new ScaleTransform(32.0 / picture.PixelWidth, 32.0 / picture.PixelHeight)), PixelFormats.Bgra32, null, 0);
            int w = small.PixelWidth, h = small.PixelHeight;
            var px = new byte[w * h * 4];
            small.CopyPixels(px, w * 4, 0);
            Color best = Color.FromRgb(70, 130, 255);
            int score = 35;
            for (int i = 0; i < px.Length; i += 4)
            {
                int b = px[i], g = px[i + 1], r = px[i + 2];
                int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
                int s = (max - min) * max / 255;
                if (s <= score) continue;
                score = s;
                double k = 235.0 / max;
                best = Color.FromRgb((byte)(r * k), (byte)(g * k), (byte)(b * k));
            }
            return best;
        }

        // ---- Living on the desktop ----
        public void Start()
        {
            handle = new WindowInteropHelper(this).Handle;
            // Owned by the desktop, so "Show desktop" does not hide the widgets.
            SetWindowLongPtr(handle, -8, FindWindow("Progman", null));
            HwndSource.FromHwnd(handle).AddHook(Hook);
            SendToDesktop();
            string hotkey = RegisterHotKey(handle, 1, 0x0001, 0x20) ? "Alt+Space"
                          : RegisterHotKey(handle, 1, 0x0003, 0x20) ? "Ctrl+Alt+Space" : "no shortcut";

            tray = new Forms.NotifyIcon { Icon = System.Drawing.Icon.ExtractAssociatedIcon(System.Reflection.Assembly.GetExecutingAssembly().Location), Visible = true, Text = "Flow (" + hotkey + ")" };
            tray.ContextMenuStrip = Menu();
            tray.DoubleClick += (s, e) => OpenStudio();
            Closed += (s, e) => tray.Dispose();
            Deactivated += (s, e) => { if (raised) { raised = false; HideResults(); SendToDesktop(); } };

            Search.LoadApps();
            LoadLayout();
            foreach (var name in Movable) Frost(Get<ContentControl>(name));
            StartLive();
            if (!quiet) Dispatcher.BeginInvoke(new Action(ShowSplash), DispatcherPriority.ApplicationIdle);
        }

        IntPtr Hook(IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled)
        {
            if (msg == 0x0312) { Raise(); handled = true; }
            else if (msg == 0x0046 && !raised && !onTop)   // about to change order: stay at the bottom
            {
                var pos = (WINDOWPOS)Marshal.PtrToStructure(l, typeof(WINDOWPOS));
                pos.after = new IntPtr(1);
                pos.flags &= ~0x0004u;
                Marshal.StructureToPtr(pos, l, false);
            }
            return IntPtr.Zero;
        }

        void SendToDesktop()
        {
            Topmost = onTop;
            if (!onTop) SetWindowPos(handle, new IntPtr(1), 0, 0, 0, 0, 0x0013);
        }

        // Alt+Space brings the widgets over your apps with the search ready.
        void Raise()
        {
            raised = true;
            Topmost = true;
            Activate();
            SetForegroundWindow(handle);
            Get<TextBox>("Query").Focus();
        }

        Forms.ContextMenuStrip Menu()
        {
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Open Flow", null, (s, e) => OpenStudio());
            var top = new Forms.ToolStripMenuItem("Keep above other apps") { CheckOnClick = true };
            top.Click += (s, e) => { onTop = top.Checked; SendToDesktop(); };
            var fix = new Forms.ToolStripMenuItem("Lock widget positions") { CheckOnClick = true };
            fix.Click += (s, e) => locked = fix.Checked;
            var startup = new Forms.ToolStripMenuItem("Start with Windows") { CheckOnClick = true };
            startup.Click += (s, e) => StartsWithWindows = startup.Checked;
            // The same settings can be changed in the app window, so read them each time the menu opens.
            menu.Opening += (s, e) => { top.Checked = onTop; fix.Checked = locked; startup.Checked = StartsWithWindows; };
            menu.Items.Add(top);
            menu.Items.Add(fix);
            menu.Items.Add(startup);
            menu.Items.Add("Put widgets back", null, (s, e) => PutBack());
            menu.Items.Add("Quit", null, (s, e) => Close());
            return menu;
        }
    }

    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            // Windows starts a screensaver with /s (run), /p (small preview) or /c (settings).
            string option = args.Length > 0 ? args[0].ToLowerInvariant() : "";
            bool isSaver = System.Reflection.Assembly.GetExecutingAssembly().Location.EndsWith(".scr", StringComparison.OrdinalIgnoreCase);
            if (option.StartsWith("/s") || (isSaver && option.Length == 0)) { Desk.RunSaver(); return; }
            if (option.StartsWith("/p")) return;
            if (option.StartsWith("/c")) { MessageBox.Show("Set your city and tasks on the desktop widgets. The screensaver shows the same ones.", "Flow"); return; }
            if (args.Length == 2 && args[0] == "--saver-picture") { Desk.DrawView(args[1], false); return; }
            if (args.Length == 2 && args[0] == "--lock-picture") { Desk.DrawView(args[1], true); return; }
            if (args.Length == 2 && args[0] == "--studio-picture") { Desk.DrawStudio(args[1]); return; }
            if (args.Length == 2 && args[0] == "--splash-picture") { Desk.DrawSplash(args[1]); return; }
            if (args.Length == 2 && args[0] == "--check") { Desk.Check(args[1]); return; }
            bool first;
            using (var mutex = new Mutex(true, "DeskWidgets.SingleInstance", out first))
            using (var again = new EventWaitHandle(false, EventResetMode.AutoReset, "DeskWidgets.ShowAgain"))
            {
                // Opened while already running: ask that copy to show itself.
                if (!first) { Desk.AllowSetForegroundWindow(-1); again.Set(); return; }
                var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
                var desk = new Desk();
                desk.quiet = option == "--startup";
                desk.SourceInitialized += (s, e) => desk.Start();
                ThreadPool.RegisterWaitForSingleObject(again, (state, timedOut) => desk.Dispatcher.BeginInvoke(new Action(desk.OpenStudio)), null, -1, false);
                app.Run(desk);
            }
        }
    }
}
