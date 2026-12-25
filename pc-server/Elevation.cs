using System.ComponentModel;
using System.Diagnostics;
using System.Security.Principal;
using Microsoft.Win32;

namespace PcDeck;

/// <summary>Yönetici yetkisi ve donanım sürücüsü (PawnIO) durumu.</summary>
public static class Elevation
{
    public const string WaitPreviousArg = "--wait-previous";

    public static bool IsElevated { get; } =
        new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    /// <summary>LibreHardwareMonitor, CPU sensörlerine PawnIO sürücüsü üzerinden erişir.</summary>
    public static bool PawnIoInstalled()
    {
        try
        {
            using var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\PawnIO");
            return k != null;
        }
        catch { return false; }
    }

    /// <summary>UAC ile yönetici olarak yeni bir kopya başlatır. Kullanıcı iptal ederse false.</summary>
    public static bool RestartAsAdmin()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!)
            {
                UseShellExecute = true,
                Verb = "runas",
                Arguments = WaitPreviousArg,
            });
            return true;
        }
        catch (Win32Exception) // UAC penceresinde "Hayır"
        {
            return false;
        }
    }
}
