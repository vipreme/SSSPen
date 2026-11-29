using System;
using System.Diagnostics;
using System.IO;
using System.Security.Principal;

namespace SSSPen;

/// <summary>Запуск от имени администратора (UAC).</summary>
internal static class Elevation
{
    public static bool IsElevated()
    {
        try
        {
            using var id = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Запускает новый экземпляр с правами администратора. false — если пользователь отказал в UAC или запуск невозможен.</summary>
    public static bool RelaunchAsAdmin()
    {
        try
        {
            string? exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe)) return false;

            // при запуске через "dotnet run" путь указывает на dotnet.exe — перезапускать так нельзя
            if (string.Equals(Path.GetFileNameWithoutExtension(exe), "dotnet", StringComparison.OrdinalIgnoreCase))
                return false;

            Process.Start(new ProcessStartInfo
            {
                FileName = exe,
                Arguments = "--elevated",
                UseShellExecute = true,
                Verb = "runas",
            });
            return true;
        }
        catch
        {
            return false;   // UAC отклонён
        }
    }
}
