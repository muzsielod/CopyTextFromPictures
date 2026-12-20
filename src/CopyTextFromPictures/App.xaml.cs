using Microsoft.UI.Xaml;
using System;
using System.IO;
using System.Runtime.InteropServices;

namespace CopyTextFromPictures;

public partial class App : Application
{
    private Window? _mainWindow;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, args) =>
            StartupDiagnostics.Write("Unhandled WinUI exception.", args.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            StartupDiagnostics.Write("Unhandled .NET exception.", args.ExceptionObject as Exception);
    }

    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        StartupDiagnostics.Write("Application launch started.");

        try
        {
            _mainWindow = new MainWindow();
            StartupDiagnostics.Write("Main window constructed.");
            _mainWindow.Activate();
            StartupDiagnostics.Write("Main window activated.");
        }
        catch (Exception ex)
        {
            StartupDiagnostics.ShowStartupFailure(ex);
        }
    }
}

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
