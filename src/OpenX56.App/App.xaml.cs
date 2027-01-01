using System.Windows;

namespace OpenX56.App;

public partial class App : Application
{
    // The installer looks for this name, so that it can ask for the app to be closed first.
    private readonly Mutex _isRunning = new(false, "OpenX56.App");

    protected override void OnExit(ExitEventArgs e)
    {
        _isRunning.Dispose();
        base.OnExit(e);
    }
}
