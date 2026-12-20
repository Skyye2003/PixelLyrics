using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace PixelLyrics.Probe;

internal static class BoundedHidTransport
{
    private static readonly object SendLock = new();
    private static long lastSendTimestamp;
    internal const int MinPacketGapMs = 18;
    internal const int WriteTimeoutMs = 500;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

    internal static void Send(string path, byte[] report)
    {
        lock (SendLock)
        {
            if (lastSendTimestamp != 0)
            {
                double elapsedMs = Stopwatch.GetElapsedTime(lastSendTimestamp).TotalMilliseconds;
                int waitMs = (int)Math.Ceiling(MinPacketGapMs - elapsedMs);
                if (waitMs > 0 && waitMs <= MinPacketGapMs) Thread.Sleep(waitMs);
            }

            using var handle = CreateFileW(path, 0x40000000, 3, IntPtr.Zero, 3, 0x40000000, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                int err = Marshal.GetLastWin32Error();
                throw new IOException($"无法打开 USB 屏幕 (Win32={err})", err);
            }
            using var stream = new FileStream(handle, FileAccess.Write, 64, true);
            using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(WriteTimeoutMs));
            try
            {
                stream.WriteAsync(report.AsMemory(), timeout.Token).AsTask().GetAwaiter().GetResult();
            }
            catch (OperationCanceledException) when (timeout.IsCancellationRequested)
            {
                throw new TimeoutException($"USB 屏幕写入超时 ({WriteTimeoutMs}ms)");
            }
            finally
            {
                lastSendTimestamp = Stopwatch.GetTimestamp();
            }
        }
    }
}
