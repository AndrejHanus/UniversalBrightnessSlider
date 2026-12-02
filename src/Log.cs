using System;
using System.IO;
using System.Text;

namespace UniversalBrightnessSlider
{
    /// <summary>Small diagnostic log in the settings folder. Only detection results and errors are written.</summary>
    internal static class Log
    {
        private static readonly object Sync = new object();
        private static string path;

        public static string PathName
        {
            get { return path; }
        }

        public static void Init(string dir)
        {
            try
            {
                Directory.CreateDirectory(dir);
                path = Path.Combine(dir, "log.txt");
                FileInfo fi = new FileInfo(path);
                if (fi.Exists && fi.Length > 256 * 1024)
                {
                    fi.Delete();
                }
            }
            catch (Exception)
            {
                path = null;
            }
        }

        public static void Write(string message)
        {
            if (path == null)
            {
                return;
            }
            string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff") + "  " + message + Environment.NewLine;
            lock (Sync)
            {
                try
                {
                    File.AppendAllText(path, line, Encoding.UTF8);
                }
                catch (Exception)
                {
                }
            }
        }

        public static void Error(string where, Exception ex)
        {
            Write("ERROR " + where + ": " + ex.GetType().Name + ": " + ex.Message);
        }
    }
}
