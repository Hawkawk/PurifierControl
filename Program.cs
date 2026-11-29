using System;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]

namespace PurifierControl
{
    internal static class Program
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr FindWindow(string className, string windowName);

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("user32.dll")]
        private static extern bool AllowSetForegroundWindow(uint processId);

        [DllImport("kernel32.dll")]
        private static extern bool SetProcessShutdownParameters(uint level, uint flags);

        [STAThread]
        private static void Main(string[] args)
        {
            bool windowsStartup = Array.IndexOf(args, Settings.StartupArgument) >= 0;
            bool trayOnly = windowsStartup || Array.IndexOf(args, "--tray") >= 0;
            using (var openPanel = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\PurifierControl.OpenPanel"))
            using (var mutex = new Mutex(false, @"Local\PurifierControl.Instance"))
            {
                bool owns;
                try { owns = mutex.WaitOne(0); }
                catch (AbandonedMutexException) { owns = true; }
                if (!owns)
                {
                    if (!trayOnly)
                    {
                        uint processId;
                        var window = FindWindow(null, MainWindow.Title);
                        if (window != IntPtr.Zero && GetWindowThreadProcessId(window, out processId) != 0)
                            AllowSetForegroundWindow(processId);
                        openPanel.Set();
                    }
                    return;
                }
                try
                {
                    SetProcessShutdownParameters(0x300, 0); // First application shutdown range.
                    PrepareWinFormsConfiguration();
                    RunPanel(trayOnly, windowsStartup, openPanel);
                }
                catch (Exception ex)
                {
                    string reason = ex is InvalidOperationException ? ex.Message : ex.GetType().Name;
                    MessageBox.Show("无法启动净化器控制。\n" + reason, "净化器控制", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally { mutex.ReleaseMutex(); }
            }
        }

        private static void PrepareWinFormsConfiguration()
        {
            // .NET Framework's WinForms configuration reader needs a file. Store the embedded
            // copy with the user's app data, so no config file is needed alongside the executable.
            string configuration;
            using (var stream = typeof(Program).Assembly.GetManifestResourceStream("PurifierControl.WinForms.config"))
            using (var reader = new StreamReader(stream))
                configuration = reader.ReadToEnd();

            string path = Path.Combine(Settings.DataFolder, "ui-runtime.config");
            Directory.CreateDirectory(Settings.DataFolder);
            if (!File.Exists(path) || File.ReadAllText(path) != configuration)
            {
                string temporary = path + ".tmp";
                File.WriteAllText(temporary, configuration);
                if (File.Exists(path)) File.Replace(temporary, path, null);
                else File.Move(temporary, path);
            }
            AppDomain.CurrentDomain.SetData("APP_CONFIG_FILE", path);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void RunPanel(bool trayOnly, bool windowsStartup, EventWaitHandle openPanel)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var window = new MainWindow())
            using (var ui = new WindowsFormsSynchronizationContext())
            {
                var reopen = ThreadPool.RegisterWaitForSingleObject(openPanel,
                    (state, timedOut) => ui.Post(_ => window.ShowPanel(), null), null, Timeout.Infinite, false);
                try
                {
                    window.Start(trayOnly, windowsStartup);
                    Application.Run();
                }
                finally { reopen.Unregister(null); }
            }
        }
    }
}
