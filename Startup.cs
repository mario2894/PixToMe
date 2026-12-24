using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using Microsoft.Win32;

namespace PixToMe;

/// <summary>
/// "Start PixToMe when Windows starts". Uses a per-user scheduled task that runs at sign-in
/// (no admin rights needed). Windows' Run registry list proved unreliable: it silently skipped
/// the app at sign-in. The Run entry is kept only as a fallback if a task can't be created.
/// </summary>
internal static class Startup
{
    public const string AutostartArgument = "--autostart";

    private const string TaskName = "PixToMe";
    private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "PixToMe";
    private const string LegacyRunValueName = "PixRead";   // the app's old name

    public static bool IsEnabled() => TaskCommand() != null || RunCommand(RunValueName) != null;

    public static void SetEnabled(bool enabled)
    {
        if (enabled)
        {
            Enable();
        }
        else
        {
            RunSchtasks("/Delete", "/TN", TaskName, "/F");
            DeleteRunValue(RunValueName);
            DeleteRunValue(LegacyRunValueName);
        }
    }

    /// <summary>
    /// Runs at every start. Turns an old Run entry (PixRead or PixToMe) into the scheduled task,
    /// and points the task at this exe if the exe was moved or renamed.
    /// </summary>
    public static void Migrate()
    {
        try
        {
            if (Environment.ProcessPath == null) return;

            string? task = TaskCommand();
            bool hasRunEntry = RunCommand(RunValueName) != null || RunCommand(LegacyRunValueName) != null;
            // The exe the task starts is gone (moved or renamed). A task pointing at another copy
            // that still exists, for example a debug build, is left alone.
            bool taskStale = task != null && !File.Exists(task);

            if (hasRunEntry || taskStale)
                Enable();
        }
        catch
        {
            // Startup registration is a convenience; never block the app over it.
        }
    }

    private static void Enable()
    {
        string? exe = Environment.ProcessPath;
        if (exe == null) return;

        if (CreateTask(exe))
        {
            // One mechanism only, so Windows doesn't start it twice.
            DeleteRunValue(RunValueName);
            DeleteRunValue(LegacyRunValueName);
        }
        else
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKeyPath);
            key.DeleteValue(LegacyRunValueName, throwOnMissingValue: false);
            key.SetValue(RunValueName, $"\"{exe}\" {AutostartArgument}");
        }
    }

    private static bool CreateTask(string exe)
    {
        string user = WindowsIdentity.GetCurrent().Name;
        // Settings that matter on a laptop: start on battery, don't stop on battery,
        // never kill it after 3 days (the default), normal priority, wait a few seconds
        // after sign-in so the taskbar is ready for the tray icon.
        string xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo>
                <Description>Starts PixToMe (screen text reader) when you sign in.</Description>
              </RegistrationInfo>
              <Triggers>
                <LogonTrigger>
                  <Enabled>true</Enabled>
                  <UserId>{SecurityElement.Escape(user)}</UserId>
                  <Delay>PT10S</Delay>
                </LogonTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{SecurityElement.Escape(user)}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>LeastPrivilege</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowHardTerminate>true</AllowHardTerminate>
                <StartWhenAvailable>false</StartWhenAvailable>
                <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
                <IdleSettings>
                  <StopOnIdleEnd>false</StopOnIdleEnd>
                  <RestartOnIdle>false</RestartOnIdle>
                </IdleSettings>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <Enabled>true</Enabled>
                <Hidden>false</Hidden>
                <RunOnlyIfIdle>false</RunOnlyIfIdle>
                <WakeToRun>false</WakeToRun>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>4</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec>
                  <Command>{SecurityElement.Escape(exe)}</Command>
                  <Arguments>{AutostartArgument}</Arguments>
                  <WorkingDirectory>{SecurityElement.Escape(Path.GetDirectoryName(exe) ?? "")}</WorkingDirectory>
                </Exec>
              </Actions>
            </Task>
            """;

        string file = Path.Combine(Path.GetTempPath(), $"PixToMe-task-{Guid.NewGuid():N}.xml");
        try
        {
            File.WriteAllText(file, xml, System.Text.Encoding.Unicode);
            return RunSchtasks("/Create", "/TN", TaskName, "/XML", file, "/F").ExitCode == 0;
        }
        catch
        {
            return false;
        }
        finally
        {
            try { File.Delete(file); } catch { }
        }
    }

    /// <summary>The exe path the scheduled task starts, or null when there is no task.</summary>
    private static string? TaskCommand()
    {
        var (code, output) = RunSchtasks("/Query", "/TN", TaskName, "/XML");
        if (code != 0) return null;
        int start = output.IndexOf("<Command>", StringComparison.Ordinal);
        int end = output.IndexOf("</Command>", StringComparison.Ordinal);
        if (start < 0 || end <= start) return "";
        string command = output[(start + 9)..end].Trim().Trim('"');
        return System.Net.WebUtility.HtmlDecode(command);
    }

    private static string? RunCommand(string valueName)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath);
        return key?.GetValue(valueName) as string;
    }

    private static void DeleteRunValue(string valueName)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
        key?.DeleteValue(valueName, throwOnMissingValue: false);
    }

    private static (int ExitCode, string Output) RunSchtasks(params string[] args)
    {
        try
        {
            var info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"))
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            };
            foreach (string arg in args) info.ArgumentList.Add(arg);

            using var process = Process.Start(info)!;
            var stderr = process.StandardError.ReadToEndAsync();
            string output = process.StandardOutput.ReadToEnd();
            if (!process.WaitForExit(15000))
            {
                try { process.Kill(); } catch { }
                return (-1, "");
            }
            _ = stderr.Result;
            return (process.ExitCode, output);
        }
        catch
        {
            return (-1, "");
        }
    }
}
