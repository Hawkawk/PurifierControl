using System;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Security;
using System.Text;

namespace PurifierControl
{
    internal static class ShutdownRequest
    {
        private const uint LogoffOrCloseApp = 0x80000001;

        internal static bool IsSystemShutdown(uint flags, DateTime requestedAt)
        {
            if ((flags & LogoffOrCloseApp) == 0) return true;
            // Hybrid shutdown can end the user session first. Corroborate ambiguous flags
            // with the User32 system-shutdown event before acting on an ordinary sign-out.
            try
            {
                var latest = new EventLogQuery("System", PathType.LogName,
                    "*[System[Provider[@Name='User32'] and (EventID=1074)]]") { ReverseDirection = true };
                using (var reader = new EventLogReader(latest))
                {
                    using (var entry = reader.ReadEvent(TimeSpan.FromMilliseconds(250)))
                    {
                        if (entry == null || !entry.TimeCreated.HasValue || entry.Properties.Count < 5) return false;
                        return IsMatchingEvent(requestedAt, entry.TimeCreated.Value.ToUniversalTime(),
                            Convert.ToString(entry.Properties[4].Value, CultureInfo.InvariantCulture));
                    }
                }
            }
            catch (EventLogException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
            catch (SecurityException) { return false; }
        }

        internal static bool IsMatchingEvent(DateTime requestUtc, DateTime eventUtc, string action)
        {
            if (Math.Abs((requestUtc - eventUtc).TotalSeconds) > 8 || String.IsNullOrWhiteSpace(action)) return false;
            switch (action.Trim().ToLowerInvariant())
            {
                case "power off":
                case "shutdown":
                case "shut down":
                case "restart":
                case "reboot":
                case "关闭电源":
                case "关机":
                case "重新启动":
                case "重启":
                    return true;
                default:
                    return false;
            }
        }

        internal static void Record(string result)
        {
            if (result == null) return;
            try
            {
                string path = Path.Combine(Settings.DataFolder, "shutdown-status.txt");
                var line = DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss zzz", CultureInfo.InvariantCulture) + " " + result;
                AppFiles.Write(path, Encoding.UTF8.GetBytes(line + Environment.NewLine));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SecurityException) { }
        }
    }
}
