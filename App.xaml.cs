using System.Configuration;
using System.Data;
using System.Windows;
using Application = System.Windows.Application;

namespace NetAtlas;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    System.Threading.Mutex? instanceMutex;
    System.Threading.EventWaitHandle? activationEvent;
    System.Threading.RegisteredWaitHandle? activationWait;
    bool ownsMutex;
    public static void Log(string message)
    {
        try
        {
            var path = System.IO.Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.LocalApplicationData), "NetAtlas", "startup.log");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            System.IO.File.AppendAllText(path, System.DateTime.Now.ToString("O") + " " + message + System.Environment.NewLine);
        }
        catch { }
    }
    protected override void OnStartup(System.Windows.StartupEventArgs e)
    {
        instanceMutex = new System.Threading.Mutex(true, "Local\\NetAtlas.DesktopWidget", out var created);
        activationEvent = new System.Threading.EventWaitHandle(false, System.Threading.EventResetMode.AutoReset, "Local\\SeeYa.ShowWidget");
        ownsMutex = created;
        if (!created)
        {
            Log("Existing instance found; requesting activation");
            activationEvent.Set();
            Shutdown();
            return;
        }
        Log("Startup");
        activationWait = System.Threading.ThreadPool.RegisterWaitForSingleObject(activationEvent, (_, _) =>
            Dispatcher.BeginInvoke(new System.Action(() =>
            {
                if (MainWindow is NetAtlas.MainWindow window)
                {
                    Log("Activation received");
                    window.ShowWidget();
                }
            })), null, -1, false);
        DispatcherUnhandledException += (_, args) => Log("Unhandled: " + args.Exception);
        base.OnStartup(e);
    }
    protected override void OnExit(System.Windows.ExitEventArgs e)
    {
        activationWait?.Unregister(null);
        activationEvent?.Dispose();
        if (ownsMutex) instanceMutex?.ReleaseMutex();
        instanceMutex?.Dispose();
        base.OnExit(e);
    }
}

