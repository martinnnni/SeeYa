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
    bool ownsMutex;
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern System.IntPtr FindWindow(string? className, string windowName);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool ShowWindow(System.IntPtr window, int command);
    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern bool SetForegroundWindow(System.IntPtr window);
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
        ownsMutex = created;
        if (!created)
        {
            var existing = FindWindow(null, "See Ya");
            if (existing != System.IntPtr.Zero) { ShowWindow(existing, 9); SetForegroundWindow(existing); }
            Shutdown();
            return;
        }
        Log("Startup");
        DispatcherUnhandledException += (_, args) => Log("Unhandled: " + args.Exception);
        base.OnStartup(e);
    }
    protected override void OnExit(System.Windows.ExitEventArgs e)
    {
        if (ownsMutex) instanceMutex?.ReleaseMutex();
        instanceMutex?.Dispose();
        base.OnExit(e);
    }
}

