using System;
using System.Collections.Generic;
using System.Data.OleDb;
using System.IO;
using System.Linq;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Devices.Radios;

namespace TopBar
{
    // ---- Master volume (Core Audio) ----
    [Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioEndpointVolume
    {
        int RegisterControlChangeNotify(IntPtr p);
        int UnregisterControlChangeNotify(IntPtr p);
        int GetChannelCount(out int count);
        int SetMasterVolumeLevel(float db, Guid ctx);
        int SetMasterVolumeLevelScalar(float level, Guid ctx);
        int GetMasterVolumeLevel(out float db);
        int GetMasterVolumeLevelScalar(out float level);
        int SetChannelVolumeLevel(uint channel, float db, Guid ctx);
        int SetChannelVolumeLevelScalar(uint channel, float level, Guid ctx);
        int GetChannelVolumeLevel(uint channel, out float db);
        int GetChannelVolumeLevelScalar(uint channel, out float level);
        int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, Guid ctx);
        int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }

    [Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDevice
    {
        int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object obj);
    }

    [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMMDeviceEnumerator
    {
        int EnumAudioEndpoints(int dataFlow, int stateMask, IntPtr devices);
        int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);
    }

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    class MMDeviceEnumeratorClass { }

    static class Volume
    {
        static IAudioEndpointVolume Endpoint()
        {
            // Fetched each time so it follows a change of speakers or headphones.
            IMMDevice device;
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorClass();
            Marshal.ThrowExceptionForHR(enumerator.GetDefaultAudioEndpoint(0, 1, out device));
            Guid iid = typeof(IAudioEndpointVolume).GUID;
            object obj;
            Marshal.ThrowExceptionForHR(device.Activate(ref iid, 23, IntPtr.Zero, out obj));
            return (IAudioEndpointVolume)obj;
        }

        public static int? Get()
        {
            try
            {
                float level;
                Endpoint().GetMasterVolumeLevelScalar(out level);
                return (int)Math.Round(level * 100);
            }
            catch { return null; }
        }

        public static void Set(int percent)
        {
            try
            {
                var e = Endpoint();
                e.SetMasterVolumeLevelScalar(Math.Max(0, Math.Min(100, percent)) / 100f, Guid.Empty);
                if (percent > 0) e.SetMute(false, Guid.Empty);
            }
            catch { }
        }

        public static void ToggleMute()
        {
            try
            {
                var e = Endpoint();
                bool muted;
                e.GetMute(out muted);
                e.SetMute(!muted, Guid.Empty);
            }
            catch { }
        }
    }

    // ---- Laptop screen brightness (WMI) ----
    static class Brightness
    {
        public static int? Get()
        {
            try
            {
                using (var s = new ManagementObjectSearcher("root\\wmi", "SELECT CurrentBrightness FROM WmiMonitorBrightness"))
                    foreach (ManagementObject o in s.Get())
                        return Convert.ToInt32(o["CurrentBrightness"]);
            }
            catch { }
            return null;
        }

        public static void Set(int percent)
        {
            try
            {
                using (var s = new ManagementObjectSearcher("root\\wmi", "SELECT * FROM WmiMonitorBrightnessMethods"))
                    foreach (ManagementObject o in s.Get())
                        o.InvokeMethod("WmiSetBrightness", new object[] { (uint)1, (byte)Math.Max(0, Math.Min(100, percent)) });
            }
            catch { }
        }
    }

    static class Wifi
    {
        static async Task<Radio> Find()
        {
            var radios = await Radio.GetRadiosAsync().AsTask();
            return radios.FirstOrDefault(r => r.Kind == RadioKind.WiFi);
        }

        public static async Task<bool?> IsOn()
        {
            try
            {
                var r = await Find();
                if (r == null) return null;
                return r.State == RadioState.On;
            }
            catch { return null; }
        }

        public static async Task<bool> Set(bool on)
        {
            try
            {
                var r = await Find();
                if (r == null) return false;
                var result = await r.SetStateAsync(on ? RadioState.On : RadioState.Off).AsTask();
                return result == RadioAccessStatus.Allowed;
            }
            catch { return false; }
        }
    }

    // ---- Search ----
    class Result
    {
        public string Title;
        public string Detail;
        public string Glyph;
        public Action Run;
        public bool KeepOpen;   // stays open to show what happens next
    }

    static class Search
    {
        static List<KeyValuePair<string, string>> apps = new List<KeyValuePair<string, string>>();

        public static int AppCount { get { return apps.Count; } }

        // Must run on an STA thread (the UI thread): the shell object needs it.
        public static void LoadApps()
        {
            try
            {
                var found = new List<KeyValuePair<string, string>>();
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                dynamic folder = shell.NameSpace("shell:AppsFolder");
                foreach (dynamic item in folder.Items())
                    found.Add(new KeyValuePair<string, string>((string)item.Name, (string)item.Path));
                apps = found;
            }
            catch { }
        }

        public static List<Result> Apps(string query)
        {
            return apps
                .Where(a => a.Key.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderByDescending(a => a.Key.StartsWith(query, StringComparison.OrdinalIgnoreCase))
                .ThenBy(a => a.Key.Length)
                .Take(4)
                .Select(a => new Result
                {
                    Title = a.Key,
                    Detail = "App",
                    Glyph = "\uE71D",
                    Run = () => System.Diagnostics.Process.Start("explorer.exe", "\"shell:AppsFolder\\" + a.Value + "\"")
                })
                .ToList();
        }

        // Uses the index Windows already keeps, limited to the user's own folder.
        public static List<Result> Files(string query)
        {
            var list = new List<Result>();
            if (query.Length < 2) return list;
            string like = query.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]").Replace("'", "''");
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).Replace('\\', '/').Replace("'", "''");
            string sql = "SELECT TOP 5 System.ItemPathDisplay FROM SystemIndex WHERE SCOPE='file:" + home +
                         "' AND System.FileName LIKE '%" + like + "%' ORDER BY System.DateModified DESC";
            try
            {
                using (var con = new OleDbConnection("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';"))
                {
                    con.Open();
                    using (var reader = new OleDbCommand(sql, con).ExecuteReader())
                        while (reader.Read())
                        {
                            string path = reader[0] as string;
                            if (path == null) continue;
                            list.Add(new Result
                            {
                                Title = Path.GetFileName(path),
                                Detail = Path.GetDirectoryName(path),
                                Glyph = "\uE8A5",
                                // Show in Explorer rather than run it, so a search result never executes a script by accident.
                                Run = () => System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + path + "\"")
                            });
                        }
                }
            }
            catch { }
            return list;
        }
    }
}
