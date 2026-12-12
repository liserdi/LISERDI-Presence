using System.IO;
using Microsoft.Win32;

namespace Liserdi.Presence.App;

internal sealed record WindowsStartupStatus(bool IsEnabled, string Message, string Details);

internal static class WindowsStartupService
{
    private const string RunRegistryPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RegistryValueName = "LISERDI Presence";
    private const string BackgroundArgument = "--background";
    private const int MaximumRunCommandLength = 260;

    public static void SetEnabled(bool enabled)
    {
        using var runKey = Registry.CurrentUser.CreateSubKey(RunRegistryPath, writable: true)
            ?? throw new InvalidOperationException("Не вдалося відкрити налаштування автозапуску Windows.");

        if (!enabled)
        {
            runKey.DeleteValue(RegistryValueName, throwOnMissingValue: false);
            if (runKey.GetValue(RegistryValueName) is not null)
            {
                throw new InvalidOperationException("Windows не підтвердив вимкнення автозапуску.");
            }

            return;
        }

        var executablePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
        {
            throw new InvalidOperationException("Не вдалося знайти поточний LISERDI-Presence.exe.");
        }

        var command = $"\"{Path.GetFullPath(executablePath)}\" {BackgroundArgument}";
        if (command.Length >= MaximumRunCommandLength)
        {
            throw new InvalidOperationException(
                "Шлях до програми занадто довгий для стандартного запису автозапуску Windows. " +
                "Перемісти LISERDI Presence у коротшу теку та повтори спробу.");
        }

        runKey.SetValue(RegistryValueName, command, RegistryValueKind.String);
        var savedCommand = runKey.GetValue(
            RegistryValueName,
            null,
            RegistryValueOptions.DoNotExpandEnvironmentNames) as string;

        if (!string.Equals(savedCommand, command, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Windows не підтвердив збереження команди автозапуску.");
        }
    }

    public static WindowsStartupStatus GetStatus()
    {
        using var runKey = Registry.CurrentUser.OpenSubKey(RunRegistryPath, writable: false);
        var command = runKey?.GetValue(
            RegistryValueName,
            null,
            RegistryValueOptions.DoNotExpandEnvironmentNames) as string;

        if (string.IsNullOrWhiteSpace(command))
        {
            return new WindowsStartupStatus(
                false,
                "Автозапуск Windows вимкнено.",
                $"Запис HKCU\\{RunRegistryPath}\\{RegistryValueName} відсутній.");
        }

        if (!TryGetExecutablePath(command, out var registeredPath))
        {
            return new WindowsStartupStatus(
                false,
                "Запис автозапуску має некоректний формат.",
                $"Команда Windows: {command}");
        }

        var fileExists = File.Exists(registeredPath);
        var currentPath = Environment.ProcessPath;
        var pointsToCurrentExecutable = !string.IsNullOrWhiteSpace(currentPath) &&
            string.Equals(
                Path.GetFullPath(registeredPath),
                Path.GetFullPath(currentPath),
                StringComparison.OrdinalIgnoreCase);

        var details =
            $"Команда Windows: {command}{Environment.NewLine}" +
            $"Файл існує: {(fileExists ? "так" : "ні")}{Environment.NewLine}" +
            $"Шлях відповідає поточному EXE: {(pointsToCurrentExecutable ? "так" : "ні")}";

        if (!fileExists)
        {
            return new WindowsStartupStatus(false, "Windows має застарілий шлях до EXE.", details);
        }

        if (!pointsToCurrentExecutable)
        {
            return new WindowsStartupStatus(false, "Запис автозапуску веде до іншої копії програми.", details);
        }

        return new WindowsStartupStatus(true, "Автозапуск Windows увімкнено та перевірено.", details);
    }

    private static bool TryGetExecutablePath(string command, out string executablePath)
    {
        executablePath = string.Empty;

        if (!command.StartsWith('"'))
        {
            return false;
        }

        var closingQuote = command.IndexOf('"', 1);
        if (closingQuote <= 1)
        {
            return false;
        }

        var trailingArguments = command[(closingQuote + 1)..].Trim();
        if (!string.Equals(trailingArguments, BackgroundArgument, StringComparison.Ordinal))
        {
            return false;
        }

        executablePath = command[1..closingQuote];
        return Path.IsPathFullyQualified(executablePath);
    }
}