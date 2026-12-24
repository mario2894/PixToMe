namespace PixToMe;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        bool autostart = args.Contains(Startup.AutostartArgument, StringComparer.OrdinalIgnoreCase);

        using var mutex = new Mutex(true, "PixToMe.SingleInstance.7c1f2b", out bool isFirstInstance);
        if (!isFirstInstance)
        {
            if (autostart) return;   // started at sign-in but already running: nothing to say

            MessageBox.Show("PixToMe is already running. Look for its icon in the system tray.",
                "PixToMe", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        // The app used to be called PixRead. An old copy still running would hold the hotkey.
        if (Mutex.TryOpenExisting("PixRead.SingleInstance.7c1f2b", out var legacy))
        {
            legacy.Dispose();
            MessageBox.Show("The old PixRead app is still running. Right-click its tray icon, choose Exit, " +
                "then start PixToMe again.", "PixToMe", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        // A bug should show a message, never make the tray icon silently vanish.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => ReportError(e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            if (e.ExceptionObject is Exception ex) ReportError(ex);
        };

        ApplicationConfiguration.Initialize();
        Startup.Migrate();
        Application.Run(new TrayContext());
    }

    private static void ReportError(Exception ex)
    {
        try
        {
            MessageBox.Show("Something went wrong:\n\n" + ex.Message, "PixToMe",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch
        {
            // Nothing more we can do.
        }
    }
}
