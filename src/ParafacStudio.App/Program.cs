using System.Globalization;
using System.Windows;

namespace ParafacStudio.App;

public static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        // Numbers are always read and shown with a decimal point, on every Windows language.
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
        var app = new Application();
        // WPF sets this only once it runs. With it, an await in the constructor of the window also comes back to the window's own thread.
        SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext(app.Dispatcher));
        Theme.Load();
        app.DispatcherUnhandledException += (_, e) => { MessageBox.Show(e.Exception.Message, "PARAFAC Studio"); e.Handled = true; };
        app.Run(new MainWindow(args.Length > 0 ? args[0] : null));
    }
}
