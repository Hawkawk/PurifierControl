using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace PurifierControl
{
    public sealed class Preset
    {
        public string Name { get; set; }
        public string Emoji { get; set; }
        public int Level { get; set; }
        internal string Title { get { return Name.Contains(Emoji) ? Name : Emoji + " " + Name; } }
    }

    public sealed class Shortcut
    {
        public uint Modifiers { get; set; }
        public int Key { get; set; }

        public override string ToString()
        {
            var parts = new List<string>();
            if ((Modifiers & 2) != 0) parts.Add("Ctrl");
            if ((Modifiers & 1) != 0) parts.Add("Alt");
            if ((Modifiers & 4) != 0) parts.Add("Shift");
            var key = (Keys)Key;
            parts.Add(key >= Keys.D0 && key <= Keys.D9 ? (Key - (int)Keys.D0).ToString() : key.ToString());
            return string.Join("+", parts);
        }

        internal bool Valid()
        {
            return Modifiers >= 1 && Modifiers <= 7 && Key > 0 && Key <= 254
                && !new[] { Keys.ControlKey, Keys.Menu, Keys.ShiftKey, Keys.LWin, Keys.RWin, Keys.F12 }.Contains((Keys)Key);
        }
    }

    public sealed class Settings
    {
        private const string StartupKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string StartupValue = "PurifierControl";
        internal const string StartupArgument = "--windows-startup";
        internal static readonly string DataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            "AppData", "Local", "PurifierControl");
        private static readonly string PathName = Path.Combine(DataFolder, "settings.json");
        private static readonly string PanelSizePath = Path.Combine(DataFolder, "panel-size.txt");
        public Shortcut Power { get; set; }
        public Shortcut Cycle { get; set; }
        public bool PowerOffAtShutdown { get; set; }
        public bool PowerOnAtStartup { get; set; }
        public int? StartupPresetLevel { get; set; }
        public string PresetDeviceKey { get; set; }
        public List<Preset> Presets { get; set; }

        internal bool AppliesTo(DeviceProfile device)
        {
            return device != null && (PresetDeviceKey == device.Key
                || String.IsNullOrEmpty(PresetDeviceKey) && device.Model == DeviceProfile.LegacyModel);
        }

        internal List<Preset> PresetsFor(DeviceProfile device)
        {
            if (AppliesTo(device) && Presets != null)
            {
                try { ValidatePresets(device, Presets); return Presets; }
                catch (InvalidOperationException) { }
            }
            int count = device == null ? 0 : device.LevelCount;
            if (count == 0) return new List<Preset>();
            var defaults = new[] { new Preset { Name = "静音", Emoji = "🍃", Level = 0 },
                new Preset { Name = "性能", Emoji = "⚡", Level = count == 15 ? 6 : (count - 1) / 2 },
                new Preset { Name = "增强", Emoji = "🔥", Level = count - 1 } };
            return defaults.GroupBy(p => p.Level).Select(p => p.First()).ToList();
        }

        internal static Size LoadPanelSize()
        {
            try
            {
                var values = File.ReadAllText(PanelSizePath).Split(',');
                int width, height;
                if (values.Length == 2 && int.TryParse(values[0], out width) && int.TryParse(values[1], out height)
                    && width > 0 && width <= 20000 && height > 0 && height <= 20000)
                    return new Size(width, height);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return Size.Empty;
        }

        internal static void SavePanelSize(Size size)
        {
            try
            {
                Directory.CreateDirectory(DataFolder);
                string temp = PanelSizePath + ".tmp";
                File.WriteAllText(temp, string.Format(CultureInfo.InvariantCulture, "{0},{1}", size.Width, size.Height));
                if (File.Exists(PanelSizePath)) File.Replace(temp, PanelSizePath, null);
                else File.Move(temp, PanelSizePath);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        internal static Settings Defaults()
        {
            return new Settings {
                Power = new Shortcut { Modifiers = 2, Key = (int)Keys.D5 },
                Cycle = new Shortcut { Modifiers = 2, Key = (int)Keys.D6 }
            };
        }

        internal static Settings Load(out string error)
        {
            error = null;
            try
            {
                var settings = AppFiles.Read<Settings>(PathName);
                if (settings == null && !File.Exists(PathName)) return Defaults();
                if (settings == null) throw new InvalidOperationException();
                settings.Validate();
                return settings;
            }
            catch (Exception)
            {
                error = "设置文件无法读取，已使用默认预设。";
                return Defaults();
            }
        }

        internal void Validate()
        {
            if (Power == null || Cycle == null || !Power.Valid() || !Cycle.Valid())
                throw new InvalidOperationException("请给两个动作设置带 Ctrl、Alt 或 Shift 的组合键（F12 为系统保留键）。");
            if (Power.Key == Cycle.Key && Power.Modifiers == Cycle.Modifiers)
                throw new InvalidOperationException("电源键与循环键需要使用不同的组合键。");
        }

        internal static void ValidatePresets(DeviceProfile device, List<Preset> presets)
        {
            int minimum = Math.Min(3, device.LevelCount), maximum = Math.Min(15, device.LevelCount);
            if (presets == null || presets.Count < minimum || presets.Count > maximum)
                throw new InvalidOperationException(device.Name + "需保留 " + (minimum == maximum ? minimum.ToString() : minimum + " 到 " + maximum) + " 个预设。");
            foreach (var preset in presets)
            {
                if (preset == null || string.IsNullOrWhiteSpace(preset.Name) || preset.Name.Length > 32
                    || string.IsNullOrWhiteSpace(preset.Emoji) || preset.Emoji.Length > 24 || preset.Level < 0 || preset.Level >= device.LevelCount)
                    throw new InvalidOperationException("每个预设需要名称、一个托盘 emoji 和一个有效档位。");
            }
            if (presets.Select(p => p.Level).Distinct().Count() != presets.Count)
                throw new InvalidOperationException("请为各预设选择不同档位，以便按设备实际档位定位循环位置。");
        }

        internal static bool StartsAtLogin()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(StartupKey))
                    return key != null && key.GetValue(StartupValue) != null;
            }
            catch (System.Security.SecurityException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        internal void Save(bool? startAtLogin)
        {
            if (!startAtLogin.HasValue)
            {
                AppFiles.WriteJson(PathName, this);
                return;
            }
            Directory.CreateDirectory(Path.GetDirectoryName(PathName));
            string temp = PathName + ".tmp";
            File.WriteAllText(temp, new JavaScriptSerializer().Serialize(this));
            string command = startAtLogin.Value ? "\"" + Application.ExecutablePath + "\" " + StartupArgument : null;
            using (var key = startAtLogin.Value
                ? Registry.CurrentUser.CreateSubKey(StartupKey)
                : Registry.CurrentUser.OpenSubKey(StartupKey, true))
            {
                object previous = key == null ? null : key.GetValue(StartupValue, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
                bool changed = !Equals(previous, command);
                RegistryValueKind previousKind = previous == null ? RegistryValueKind.String : key.GetValueKind(StartupValue);
                if (changed) SetStartup(key, command, RegistryValueKind.String);
                try
                {
                    if (File.Exists(PathName)) File.Replace(temp, PathName, null);
                    else File.Move(temp, PathName);
                }
                catch
                {
                    if (changed) SetStartup(key, previous, previousKind);
                    throw;
                }
            }
        }

        private static void SetStartup(RegistryKey key, object value, RegistryValueKind kind)
        {
            if (value == null) key.DeleteValue(StartupValue, false);
            else key.SetValue(StartupValue, value, kind);
        }

        internal static Preset Active(List<Preset> presets, DeviceState state)
        {
            if (state == null || !state.On || !state.IsLevelMode) return null;
            return presets.FirstOrDefault(p => p.Level == state.Level);
        }

        internal static Preset Next(List<Preset> presets, DeviceState state)
        {
            return presets[(presets.IndexOf(Active(presets, state)) + 1) % presets.Count];
        }
    }

    internal sealed class Hotkeys : NativeWindow, IDisposable
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr window, int id);
        internal event Action<int> Pressed;

        public Hotkeys(IntPtr owner) { AssignHandle(owner); }

        public void Bind(Settings settings)
        {
            Clear();
            var shortcuts = new[] { settings.Power, settings.Cycle };
            for (int i = 0; i < shortcuts.Length; i++)
            {
                var key = shortcuts[i];
                if (!RegisterHotKey(Handle, i + 1, key.Modifiers | 0x4000, (uint)key.Key))
                {
                    int error = Marshal.GetLastWin32Error();
                    Clear();
                    throw new InvalidOperationException("Windows 无法注册 " + key + "（错误 " + error + "）。");
                }
            }
        }

        private void Clear()
        {
            UnregisterHotKey(Handle, 1);
            UnregisterHotKey(Handle, 2);
        }

        internal void Suspend() { Clear(); }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x0312 && Pressed != null) Pressed(message.WParam.ToInt32());
            base.WndProc(ref message);
        }

        public void Dispose() { Clear(); ReleaseHandle(); }
    }
}
