using System.Windows;

namespace Corral;

public partial class App : System.Windows.Application
{
    private AppController? _controller;
    private Mutex? _mutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        var created = false;
        try
        {
            _mutex = new Mutex(true, @"Local\Corral.SingleInstance", out created);
        }
        catch (AbandonedMutexException)
        {
            created = true;
            _mutex = Mutex.OpenExisting(@"Local\Corral.SingleInstance");
        }

        if (!created)
        {
            Shutdown();
            return;
        }

        _controller = new AppController
        {
            ShowSettings = ShowSettings,
            RequestExit = () => Shutdown()
        };
        try
        {
            _controller.Start(e.Args);
        }
        catch (Exception exception)
        {
            MessageBox.Show(Corral.Ui.Phrases.Get("startup.failed") + exception.Message, "Corral", MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown();
            return;
        }

        if (_controller.Exited)
            Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _controller?.Shutdown();
        if (_mutex != null)
        {
            try { _mutex.ReleaseMutex(); } catch { /* The mutex is already released when startup lost the race. */ }
            _mutex.Dispose();
        }

        base.OnExit(e);
    }

    private void ShowSettings()
    {
        if (_controller == null) return;
        var window = new SettingsWindow(_controller);
        window.ShowDialog();
    }
}
