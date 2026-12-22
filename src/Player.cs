using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Windows.Devices.Radios;
using Windows.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Forms = System.Windows.Forms;

namespace TopBar
{
    partial class Desk
    {
        GlobalSystemMediaTransportControlsSessionManager media;
        string trackKey = "";
        bool refreshing, seeking, settingSliders;

        GlobalSystemMediaTransportControlsSession Session()
        {
            try { return media == null ? null : media.GetCurrentSession(); }
            catch { return null; }
        }

        void OnSession(Action<GlobalSystemMediaTransportControlsSession> action)
        {
            var session = Session();
            try { if (session != null) action(session); } catch { }
        }

        void SetUpPlayer()
        {
            Get<Button>("Prev").Click += (s, e) => OnSession(m => m.TrySkipPreviousAsync());
            Get<Button>("Play").Click += (s, e) => OnSession(m => m.TryTogglePlayPauseAsync());
            Get<Button>("Next").Click += (s, e) => OnSession(m => m.TrySkipNextAsync());
            Get<Button>("Shuffle").Click += (s, e) => OnSession(m => m.TryChangeShuffleActiveAsync(!(m.GetPlaybackInfo().IsShuffleActive ?? false)));
            Get<Button>("Repeat").Click += (s, e) => OnSession(m =>
            {
                var mode = m.GetPlaybackInfo().AutoRepeatMode ?? MediaPlaybackAutoRepeatMode.None;
                m.TryChangeAutoRepeatModeAsync(mode == MediaPlaybackAutoRepeatMode.None ? MediaPlaybackAutoRepeatMode.List
                    : mode == MediaPlaybackAutoRepeatMode.List ? MediaPlaybackAutoRepeatMode.Track : MediaPlaybackAutoRepeatMode.None);
            });
            var seek = Get<Slider>("Seek");
            seek.PreviewMouseLeftButtonDown += (s, e) => seeking = true;
            seek.PreviewMouseLeftButtonUp += (s, e) =>
            {
                long ticks = TimeSpan.FromSeconds(seek.Value).Ticks;
                OnSession(m => m.TryChangePlaybackPositionAsync(ticks));
                seeking = false;
            };
        }

        static string Clock(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            return t.TotalHours >= 1 ? string.Format("{0}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds)
                                     : string.Format("{0}:{1:00}", (int)t.TotalMinutes, t.Seconds);
        }

        static string SourceName(string id)
        {
            string s = (id ?? "").ToLowerInvariant();
            var known = new[] { "Spotify", "YouTube", "Chrome", "Edge", "Firefox", "VLC", "ZuneMusic", "Netflix" };
            var hit = known.FirstOrDefault(k => s.Contains(k.ToLowerInvariant()));
            return hit == "ZuneMusic" ? "Media Player" : hit ?? "Music";
        }

        public void ShowTrack(string source, string state, string title, string artist, BitmapSource art)
        {
            Get<TextBlock>("Source").Text = source;
            Get<TextBlock>("State").Text = state;
            Get<TextBlock>("Title").Text = title;
            Get<TextBlock>("Artist").Text = artist;
            Get<FrameworkElement>("ArtIcon").Visibility = art == null ? Visibility.Visible : Visibility.Collapsed;
            Get<Border>("Art").Background = art == null ? (Brush)root.Resources["Soft"] : new ImageBrush(art) { Stretch = Stretch.UniformToFill };
            Get<Ellipse>("SourceDot").Fill = new SolidColorBrush(source == "Spotify" ? Color.FromRgb(30, 215, 96)
                : source == "YouTube" ? Color.FromRgb(255, 50, 70) : Accent);
        }

        public void ShowProgress(TimeSpan position, TimeSpan length)
        {
            var seek = Get<Slider>("Seek");
            seek.IsEnabled = length.TotalSeconds >= 1;
            Get<TextBlock>("Length").Text = Clock(length);
            if (seeking) return;
            if (position > length) position = length;
            seek.Maximum = Math.Max(1, length.TotalSeconds);
            seek.Value = Math.Max(0, position.TotalSeconds);
            Get<TextBlock>("Position").Text = Clock(position);
        }

        async Task RefreshMedia()
        {
            if (refreshing) return;
            refreshing = true;
            try
            {
                if (media == null) media = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask();
                var session = Session();
                foreach (var name in new[] { "Prev", "Play", "Next" }) Get<Button>(name).IsEnabled = session != null;
                if (session == null)
                {
                    ShowTrack("Music", "Nothing playing", "Play something", "Your music shows up here", null);
                    ShowProgress(TimeSpan.Zero, TimeSpan.Zero);
                    Get<Button>("Shuffle").IsEnabled = Get<Button>("Repeat").IsEnabled = false;
                    trackKey = "";
                    return;
                }

                var info = session.GetPlaybackInfo();
                bool playing = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                Get<System.Windows.Shapes.Path>("PlayGlyph").Data = Geometry.Parse(playing ? "M1,0 H5 V16 H1 Z M10,0 H14 V16 H10 Z" : "M2,0 L15,8 L2,16 Z");
                Get<Button>("Shuffle").IsEnabled = info.Controls.IsShuffleEnabled;
                Get<Button>("Repeat").IsEnabled = info.Controls.IsRepeatEnabled;
                Get<Button>("Shuffle").Background = info.IsShuffleActive == true ? (Brush)root.Resources["Soft"] : Brushes.Transparent;
                var mode = info.AutoRepeatMode ?? MediaPlaybackAutoRepeatMode.None;
                Get<Button>("Repeat").Background = mode != MediaPlaybackAutoRepeatMode.None ? (Brush)root.Resources["Soft"] : Brushes.Transparent;
                Get<TextBlock>("RepeatGlyph").Text = mode == MediaPlaybackAutoRepeatMode.Track ? "\uE8ED" : "\uE8EE";

                var t = session.GetTimelineProperties();
                TimeSpan length = t.EndTime - t.StartTime, position = t.Position - t.StartTime;
                var since = DateTimeOffset.Now - t.LastUpdatedTime;
                if (playing && since > TimeSpan.Zero && since < length) position += since;
                ShowProgress(position, length);
                Get<TextBlock>("State").Text = playing ? "Now playing" : "Paused";

                var props = await session.TryGetMediaPropertiesAsync().AsTask();
                string key = props.Title + "|" + props.Artist + "|" + (props.Thumbnail != null);
                if (key == trackKey) return;
                BitmapImage art = null;
                if (props.Thumbnail != null)
                {
                    try
                    {
                        using (var stream = await props.Thumbnail.OpenReadAsync().AsTask())
                        using (var reader = new DataReader(stream))
                        {
                            var bytes = new byte[stream.Size];
                            await reader.LoadAsync((uint)bytes.Length).AsTask();
                            reader.ReadBytes(bytes);
                            art = new BitmapImage();
                            art.BeginInit();
                            art.CacheOption = BitmapCacheOption.OnLoad;
                            art.DecodePixelWidth = 184;
                            art.StreamSource = new MemoryStream(bytes);
                            art.EndInit();
                        }
                    }
                    catch { art = null; }
                }
                ShowTrack(SourceName(session.SourceAppUserModelId), playing ? "Now playing" : "Paused",
                    string.IsNullOrEmpty(props.Title) ? "Unknown title" : props.Title, props.Artist, art);
                trackKey = key;
            }
            catch { trackKey = ""; }
            finally { refreshing = false; }
        }

        // ---- Wi-Fi, Bluetooth, sound, screen ----
        static async Task<Radio> FindRadio(RadioKind kind)
        {
            var radios = await Radio.GetRadiosAsync().AsTask();
            return radios.FirstOrDefault(r => r.Kind == kind);
        }

        async Task ShowRadio(string button, RadioKind kind)
        {
            bool on = false;
            try { var r = await FindRadio(kind); on = r != null && r.State == RadioState.On; } catch { }
            var glow = Color.FromRgb(28, 108, 255);
            var b = Get<Button>(button);
            b.Background = on ? new SolidColorBrush(glow) : (Brush)root.Resources["Soft"];
            b.ToolTip = button + (on ? " is on" : " is off");
        }

        async void ToggleRadio(string button, RadioKind kind, string settings)
        {
            try
            {
                var r = await FindRadio(kind);
                if (r == null || await r.SetStateAsync(r.State == RadioState.On ? RadioState.Off : RadioState.On).AsTask() != RadioAccessStatus.Allowed)
                    Open(settings);
            }
            catch { Open(settings); }
            await ShowRadio(button, kind);
        }

        static void Open(string target)
        {
            try { System.Diagnostics.Process.Start(target); } catch { }
        }

        void SetUpControls()
        {
            Get<Button>("Wifi").Click += (s, e) => ToggleRadio("Wifi", RadioKind.WiFi, "ms-settings:network-wifi");
            Get<Button>("Bluetooth").Click += (s, e) => ToggleRadio("Bluetooth", RadioKind.Bluetooth, "ms-settings:bluetooth");
            Get<Button>("Quiet").Click += (s, e) => Open("ms-settings:quiethours");
            Get<Button>("Shot").Click += (s, e) => Open("ms-screenclip:");
            Get<Button>("Mute").Click += (s, e) => Volume.ToggleMute();
            Get<Slider>("Vol").ValueChanged += (s, e) => { if (!settingSliders) Volume.Set((int)e.NewValue); };

            var apply = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            apply.Tick += async (s, e) =>
            {
                apply.Stop();
                int v = (int)Get<Slider>("Bright").Value;
                await Task.Run(() => Brightness.Set(v));
            };
            Get<Slider>("Bright").ValueChanged += (s, e) => { if (!settingSliders) { apply.Stop(); apply.Start(); } };
        }

        async Task RefreshControls()
        {
            int? volume = Volume.Get();
            int? bright = await Task.Run(() => Brightness.Get());
            settingSliders = true;
            if (volume != null && !Get<Slider>("Vol").IsMouseCaptureWithin) Get<Slider>("Vol").Value = volume.Value;
            if (bright != null && !Get<Slider>("Bright").IsMouseCaptureWithin) Get<Slider>("Bright").Value = bright.Value;
            settingSliders = false;
            Get<FrameworkElement>("BrightRow").Visibility = bright == null ? Visibility.Collapsed : Visibility.Visible;
            await ShowRadio("Wifi", RadioKind.WiFi);
            await ShowRadio("Bluetooth", RadioKind.Bluetooth);
        }

        public void RefreshBattery()
        {
            var p = Forms.SystemInformation.PowerStatus;
            float level = p.BatteryLifePercent;
            bool has = level >= 0 && level <= 1;
            bool charging = p.PowerLineStatus == Forms.PowerLineStatus.Online;
            Get<TextBlock>("BatteryText").Text = has ? (int)Math.Round(level * 100) + "%" + (charging ? ", charging" : "") : "Plugged in";
            var fill = Get<Rectangle>("BatteryFill");
            fill.Width = 18 * (has ? level : 1);
            fill.Fill = new SolidColorBrush(!has || charging || level > 0.2 ? Color.FromRgb(130, 235, 160)
                : level > 0.1 ? Color.FromRgb(255, 184, 64) : Color.FromRgb(255, 80, 80));
        }
    }
}
