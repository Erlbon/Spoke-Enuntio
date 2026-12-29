using System.Windows;

namespace Enuntio;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.FirstOrDefault() != "serve")
        {
            MessageBox.Show("This is Roda's speech program. Roda starts it: hold Win+H and speak, or use the microphone on the menu bar.", "Enuntio");
            return 1;
        }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += (_, _) => new Server().Start(keys: args.Contains("--keys"));
        return app.Run();
    }
}
