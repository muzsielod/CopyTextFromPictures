using Microsoft.UI.Xaml;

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
