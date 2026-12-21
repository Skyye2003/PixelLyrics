using System;
using System.Threading;

namespace PixelLyrics.Probe;

internal static class DesktopHost
{
    internal const string InstanceMutexName = "Local\\PixelLyrics.Desktop";
    internal const string WakeEventName = "Local\\PixelLyrics.Desktop.Wake";

    internal static bool TrySignalExistingInstance(string eventName = WakeEventName)
    {
        try
        {
            if (EventWaitHandle.TryOpenExisting(eventName, out var existing))
            {
                using (existing) return existing.Set();
            }
        }
        catch { }
        return false;
    }

    public static int Run(bool startInTray = false)
    {
        using var instance = new Mutex(true, InstanceMutexName, out bool ownsInstance);
        if (!ownsInstance)
        {
            if (startInTray) return 0;
            if (TrySignalExistingInstance()) return 0;
            System.Windows.MessageBox.Show("设置窗口已经在运行，请检查系统托盘。", "PixelLyrics");
            return 2;
        }
        using var wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeEventName);
        int result = 1;
        var thread = new Thread(() =>
        {
            try
            {
                var application = new System.Windows.Application
                {
                    ShutdownMode = System.Windows.ShutdownMode.OnExplicitShutdown
                };
                using var window = new WebViewDesktopWindow(startInTray, wakeEvent);
                result = application.Run(window);
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine($"桌面界面启动或运行失败：{exception.GetType().Name}；未输出异常正文。");
                result = 1;
            }
        }) { Name = "PixelLyrics Desktop", IsBackground = false };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        return result;
    }
}
