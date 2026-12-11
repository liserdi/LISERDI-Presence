using System.IO;
using Microsoft.Win32;

namespace Liserdi.Presence.App;

internal static class WindowsStartupService
{
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RegistryValueName = "LISERDI Presence";
    private const string BackgroundArgument = "--background";

    public static void SetEnabled(bool enabled)
    {
        using var runKey = Registry.CurrentUser.CreateSubKey(RunRegistryPath, writable: true)
            ?? throw new InvalidOperationException("Не вдалося відкрити налаштування автозапуску Windows.");

        if (!enabled)
        {
            runKey.DeleteValue(RegistryValueName, throwOnMissingValue: false);
            return;
        }

        var executablePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
        {
            throw new InvalidOperationException("Не вдалося визначити шлях до LISERDI Presence.");
        }

        var command = $"\"{executablePath}\" {BackgroundArgument}";
        runKey.SetValue(RegistryValueName, command, RegistryValueKind.String);
    }
}
