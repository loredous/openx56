using System.Diagnostics;

namespace OpenX56.Core.Windows;

public static class LogitechProfiler
{
    public const string CloseItFirst = "Nothing sent. Close the Logitech X56 profiler first, including its icon near the clock.";

    public static bool IsRunning
    {
        get
        {
            var processes = Process.GetProcessesByName("X56_Profiler");
            foreach (var process in processes) process.Dispose();
            return processes.Length > 0;
        }
    }
}
