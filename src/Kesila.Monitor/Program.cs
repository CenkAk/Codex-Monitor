namespace Kesila.Monitor;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args is ["--shutdown-for-maintenance"])
            return Maintenance.RequestShutdown();
        if (args is ["--set-startup=on"] or ["--set-startup=off"])
        {
            try
            {
                new SettingsService().ConfigureStartup(args[0] == "--set-startup=on");
                return 0;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                InvalidOperationException or System.Security.SecurityException) { return 2; }
        }

        XamlGeneratedProgram.XamlGeneratedMain();
        return 0;
    }
}
