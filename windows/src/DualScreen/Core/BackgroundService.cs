using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;

namespace DualScreen.Core;

/// <summary>
/// Optional "keep running" protection. Installs a Windows Scheduled Task (not a kernel service, so it can show
/// the UI in the user session and needs admin only once) that launches DualScreen at logon and relaunches it
/// within a minute if it is ever closed or killed — the way remote-access tools survive being shut down.
///
/// It is honest about what it is: the task and the process are named "DualScreen". Nothing is disguised as a
/// Windows system component, and the process stays visible in Task Manager.
/// </summary>
public static class BackgroundService
{
    public const string TaskName = "DualScreen";

    public static bool IsInstalled()
    {
        try
        {
            var psi = new ProcessStartInfo("schtasks.exe", $"/query /tn \"{TaskName}\"")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using var p = Process.Start(psi)!;
            p.WaitForExit(4000);
            return p.ExitCode == 0;
        }
        catch { return false; }
    }

    /// <summary>Runs the elevated helper ("DualScreen.exe --service install|uninstall"). One UAC prompt.</summary>
    public static (bool ok, string message) RunElevated(string action)
    {
        try
        {
            var psi = new ProcessStartInfo(AppPaths.ExePath, $"--service {action}")
            { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
            using var p = Process.Start(psi)!;
            p.WaitForExit();
            string resultFile = Path.Combine(AppPaths.DataDir, "service-result.txt");
            string msg = File.Exists(resultFile) ? File.ReadAllText(resultFile) : "";
            return (p.ExitCode == 0, msg);
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return (false, "Se canceló la solicitud de permisos de administrador.");
        }
        catch (Exception ex) { return (false, ex.Message); }
    }

    public static int ElevatedMain(string action)
    {
        string resultFile = Path.Combine(AppPaths.DataDir, "service-result.txt");
        try
        {
            if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
                throw new InvalidOperationException("Se requieren permisos de administrador.");
            string msg = action switch
            {
                "install" => Install(),
                "uninstall" => Uninstall(),
                _ => throw new ArgumentException("Acción desconocida: " + action),
            };
            File.WriteAllText(resultFile, msg);
            return 0;
        }
        catch (Exception ex)
        {
            Log.Error("Service " + action + " failed", ex);
            File.WriteAllText(resultFile, ex.Message);
            return 1;
        }
        finally { Log.Flush(); }
    }

    private static string Install()
    {
        string user = WindowsIdentity.GetCurrent().Name; // DOMAIN\user
        string xml = BuildTaskXml(user, AppPaths.ExePath);
        string xmlPath = Path.Combine(Path.GetTempPath(), "dualscreen-task.xml");
        // schtasks reads the XML as UTF-16 with a BOM.
        File.WriteAllText(xmlPath, xml, new System.Text.UnicodeEncoding(false, true));
        try
        {
            var (code, output) = Run("schtasks.exe", $"/create /tn \"{TaskName}\" /xml \"{xmlPath}\" /f");
            if (code != 0) throw new InvalidOperationException("schtasks: " + output.Trim());
        }
        finally { try { File.Delete(xmlPath); } catch { } }
        Log.Info("Background service (scheduled task) installed");
        return "Servicio activado. DualScreen seguirá funcionando y, si se cierra, vuelve a abrirse solo en menos de un minuto.";
    }

    private static string Uninstall()
    {
        var (code, output) = Run("schtasks.exe", $"/delete /tn \"{TaskName}\" /f");
        if (code != 0 && !output.Contains("no existe", StringComparison.OrdinalIgnoreCase)
                      && !output.Contains("cannot find", StringComparison.OrdinalIgnoreCase)
                      && !output.Contains("does not exist", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("schtasks: " + output.Trim());
        Log.Info("Background service removed");
        return "Servicio desactivado.";
    }

    /// <summary>
    /// Logon task + 1-minute repetition. MultipleInstancesPolicy=IgnoreNew plus the app's single-instance mutex
    /// mean a repetition never opens a second copy; when the app is killed, the next tick (≤1 min) relaunches it.
    /// Runs in the interactive user session so the window can appear when the user reveals it.
    /// </summary>
    private static string BuildTaskXml(string user, string exe) =>
$@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.2"" xmlns=""http://schemas.microsoft.com/windows/2004/02/mit/task"">
  <RegistrationInfo>
    <Description>Mantiene DualScreen en ejecución para el acceso remoto.</Description>
    <URI>\{TaskName}</URI>
  </RegistrationInfo>
  <Triggers>
    <LogonTrigger>
      <Enabled>true</Enabled>
      <UserId>{System.Security.SecurityElement.Escape(user)}</UserId>
      <Repetition><Interval>PT1M</Interval><StopAtDurationEnd>false</StopAtDurationEnd></Repetition>
    </LogonTrigger>
  </Triggers>
  <Principals>
    <Principal id=""Author"">
      <UserId>{System.Security.SecurityElement.Escape(user)}</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>HighestAvailable</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>false</AllowHardTerminate>
    <StartWhenAvailable>true</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>false</Hidden>
    <RunOnlyIfIdle>false</RunOnlyIfIdle>
    <WakeToRun>false</WakeToRun>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <Priority>5</Priority>
    <RestartOnFailure><Interval>PT1M</Interval><Count>99</Count></RestartOnFailure>
  </Settings>
  <Actions Context=""Author"">
    <Exec>
      <Command>{System.Security.SecurityElement.Escape(exe)}</Command>
      <Arguments>--background</Arguments>
    </Exec>
  </Actions>
</Task>";

    private static (int code, string output) Run(string exe, string args)
    {
        var psi = new ProcessStartInfo(exe, args)
        { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        using var p = Process.Start(psi)!;
        string o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit();
        return (p.ExitCode, o);
    }
}
