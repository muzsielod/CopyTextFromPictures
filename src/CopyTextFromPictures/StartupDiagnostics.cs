using System;
using System.IO;
using System.Runtime.InteropServices;

namespace CopyTextFromPictures;

internal static class StartupDiagnostics
{
    private static readonly object SyncRoot = new();

    public static string Write(string stage, Exception? exception = null)
    {
        var logDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CopyTextFromPictures",
            "Logs");
        var logPath = Path.Combine(logDirectory, "startup.log");

        try
        {
            lock (SyncRoot)
            {
                Directory.CreateDirectory(logDirectory);
                File.AppendAllText(
                    logPath,
                    $"[{DateTimeOffset.Now:O}] {stage}{Environment.NewLine}" +
                    (exception is null ? string.Empty : exception + Environment.NewLine) +
                    Environment.NewLine);
            }
        }
        catch
        {
            // Diagnostics must never prevent the application from launching.
        }

        return logPath;
    }

    public static void ShowStartupFailure(Exception exception)
    {
        var logPath = Write("Startup failed.", exception);
        var message =
            "Copy Text from Pictures could not start.\n\n" +
            $"{exception.GetType().FullName}\n{exception.Message}\n\n" +
            $"Diagnostic details: {logPath}";
        MessageBoxW(IntPtr.Zero, message, "Copy Text from Pictures", 0x10);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "MessageBoxW")]
    private static extern int MessageBoxW(
        IntPtr window,
        string text,
        string caption,
        uint type);
}
