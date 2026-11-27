using System.Threading;
using System.Windows;
using NetDuck.Native;

namespace NetDuck;

public partial class App : Application
{
    private Mutex? _instanceMutex;
    private bool _ownsInstanceMutex;

    public static int ActivateExistingMessage { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        ActivateExistingMessage = Win32.RegisterWindowMessage("NetDuck.ActivateExisting");
        _instanceMutex = new Mutex(false, @"Local\NetDuck.SingleInstance", out _);
        if (!_instanceMutex.WaitOne(TimeSpan.Zero, false))
        {
            ActivateExistingInstance();
            Shutdown();
            return;
        }

        _ownsInstanceMutex = true;
        base.OnStartup(e);
        var window = new NetDuck.MainWindow();
        MainWindow = window;
        window.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_instanceMutex is not null)
        {
            if (_ownsInstanceMutex)
            {
                _instanceMutex.ReleaseMutex();
            }

            _instanceMutex.Dispose();
            _instanceMutex = null;
            _ownsInstanceMutex = false;
        }

        base.OnExit(e);
    }

    private static void ActivateExistingInstance()
    {
        Win32.EnumWindows((window, _) =>
        {
            if (Win32.GetWindowText(window) == "NetDuck")
            {
                Win32.PostMessage(window, ActivateExistingMessage, IntPtr.Zero, IntPtr.Zero);
            }

            return true;
        }, IntPtr.Zero);
    }
}
