using System;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("Universal Brightness Slider")]
[assembly: AssemblyProduct("Universal Brightness Slider")]
[assembly: AssemblyDescription("Monitor brightness from the notification area")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace UniversalBrightnessSlider
{
    internal sealed class Options
    {
        /// <summary>Three simulated monitors instead of real hardware.</summary>
        public bool Demo;
        /// <summary>Adds a simulated display without DDC/CI.</summary>
        public bool DemoMixed;
        /// <summary>Open the flyout right after start.</summary>
        public bool Show;
        /// <summary>Show the flyout as the indicator right after start.</summary>
        public bool ShowPassive;
        /// <summary>Keep the flyout open when it loses focus (for screenshots).</summary>
        public bool Pin;
        public bool OpenSettings;
        public bool Linked;
        public string DataDir;
    }

    internal static class Program
    {
        /// <summary>The name shown to the user.</summary>
        public const string AppName = "Universal Brightness Slider";
        /// <summary>The same name without spaces: settings folder, startup entry, program file.</summary>
        public const string AppId = "UniversalBrightnessSlider";
        public const string Version = "1.0.0";

        [STAThread]
        private static void Main(string[] args)
        {
            Options opt = new Options();
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].ToLowerInvariant();
                if (a == "--demo") opt.Demo = true;
                else if (a == "--demo-mixed") { opt.Demo = true; opt.DemoMixed = true; }
                else if (a == "--show") opt.Show = true;
                else if (a == "--show-passive") opt.ShowPassive = true;
                else if (a == "--pin") opt.Pin = true;
                else if (a == "--settings") opt.OpenSettings = true;
                else if (a == "--linked") opt.Linked = true;
                else if (a == "--datadir" && i + 1 < args.Length) opt.DataDir = args[++i];
            }
            if (opt.DataDir == null)
            {
                opt.DataDir = opt.Demo
                    ? Path.Combine(Path.GetTempPath(), AppId + "-demo")
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), AppId);
                if (!opt.Demo)
                {
                    Legacy.Migrate(opt.DataDir);
                }
            }

            try
            {
                Native.SetProcessDPIAware();
            }
            catch (Exception)
            {
            }

            bool first;
            using (Mutex mutex = new Mutex(true, AppId + "-single-instance-5d0c7e52", out first))
            {
                if (!first && !opt.Demo)
                {
                    return;     // already running
                }

                Log.Init(opt.DataDir);
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
                Application.ThreadException += delegate(object sender, ThreadExceptionEventArgs e)
                {
                    Log.Write("UNHANDLED (interface): " + e.Exception);
                };
                AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e)
                {
                    Log.Write("UNHANDLED: " + e.ExceptionObject);
                };

                using (TrayApp app = new TrayApp(opt))
                {
                    Application.Run(app);
                }
                GC.KeepAlive(mutex);
            }
        }
    }
}
