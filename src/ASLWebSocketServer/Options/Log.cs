using System;
using System.Diagnostics;

namespace LiveSplit.Options
{
    public static class Log
    {
        public static void Error(Exception ex)
        {
            try
            {
                string msg = $"[ERROR] {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}";
                if (ex.InnerException != null)
                    msg += $"\n  ---> {ex.InnerException.GetType().Name}: {ex.InnerException.Message}\n{ex.InnerException.StackTrace}";
                Trace.TraceError(msg);
                Console.Error.WriteLine(msg);
            }
            catch { }
        }

        public static void Error(string message)
        {
            try
            {
                string msg = $"[ERROR] {message}";
                Trace.TraceError(msg);
                Console.Error.WriteLine(msg);
            }
            catch { }
        }

        public static void Info(string message)
        {
            try
            {
                Trace.TraceInformation(message);
                Console.WriteLine(message);
            }
            catch { }
        }

        public static void Warning(string message)
        {
            try
            {
                string msg = $"[WARN] {message}";
                Trace.TraceWarning(msg);
                Console.Error.WriteLine(msg);
            }
            catch { }
        }
    }
}
