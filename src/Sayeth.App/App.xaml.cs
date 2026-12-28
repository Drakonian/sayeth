using System.Diagnostics;
using System.IO;
using System.Windows;

namespace Sayeth.App;

public partial class App : Application
{
    private static int _crashed;

    internal static string DataFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Sayeth");

    protected override void OnStartup(StartupEventArgs e)
    {
        if (LogFile.TryOpen(LogFile.FolderIn(DataFolder)) is { } log) Trace.Listeners.Add(log);
        Trace.WriteLine($"Sayeth {typeof(App).Assembly.GetName().Version} started on {Environment.OSVersion}");

        DispatcherUnhandledException += (_, args) =>
        {
            args.Handled = true;
            ReportCrash(args.Exception);
            Shutdown(1);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) => ReportCrash((Exception)args.ExceptionObject);
        TaskScheduler.UnobservedTaskException += (_, args) => Trace.WriteLine($"Unobserved: {args.Exception}");

        base.OnStartup(e);
    }

    private static void ReportCrash(Exception ex)
    {
        Trace.WriteLine($"Crash: {ex}");
        // The message box keeps the window alive behind it, where the same error can repeat
        if (Interlocked.Exchange(ref _crashed, 1) == 1) return;
        MessageBox.Show(
            $"Sayeth has to close because of an unexpected error:\n\n{ex.GetBaseException().Message}\n\n" +
            $"The details are in the log, in this folder:\n{LogFile.FolderIn(DataFolder)}",
            "Sayeth", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}

