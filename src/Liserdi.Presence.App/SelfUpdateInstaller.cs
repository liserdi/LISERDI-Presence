using System.Diagnostics;
using System.IO;
using System.Globalization;

namespace Liserdi.Presence.App;

internal static class SelfUpdateInstaller
{
    private const string ApplicationFileName = "LISERDI-Presence.exe";
    private const string ApplyArgument = "--apply-update";
    private const int ReplaceAttempts = 6;

    public static bool IsApplyCommand(string[] arguments) =>
        arguments.Length == 3 &&
        string.Equals(arguments[0], ApplyArgument, StringComparison.Ordinal);

    /// <summary>
    /// Removes installers left by earlier updates. Files still in use stay until a later start.
    /// </summary>
    public static void CleanupStagedFiles()
    {
        var directory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "LISERDI",
            "Presence",
            "Updates");

        try
        {
            if (!Directory.Exists(directory))
            {
                return;
            }

            foreach (var file in Directory.GetFiles(directory, "LISERDI-Presence-*"))
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    // The updater helper may still be running.
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Cleanup must never block startup.
        }
    }

    public static void Launch(string stagedExecutablePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(stagedExecutablePath);

        var stagedPath = Path.GetFullPath(stagedExecutablePath);
        var currentPath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentPath) ||
            !string.Equals(
                Path.GetFileName(currentPath),
                ApplicationFileName,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Оновлення доступне лише для встановленого LISERDI-Presence.exe.");
        }

        if (!File.Exists(stagedPath) ||
            string.Equals(stagedPath, currentPath, StringComparison.OrdinalIgnoreCase))
        {
            throw new FileNotFoundException("Не знайдено окремий завантажений файл оновлення.", stagedPath);
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = stagedPath,
            WorkingDirectory = Path.GetDirectoryName(stagedPath)!,
            UseShellExecute = true
        };

        startInfo.ArgumentList.Add(ApplyArgument);
        startInfo.ArgumentList.Add(Path.GetFullPath(currentPath));
        startInfo.ArgumentList.Add(Environment.ProcessId.ToString(CultureInfo.InvariantCulture));

        _ = Process.Start(startInfo)
            ?? throw new InvalidOperationException("Не вдалося запустити помічник оновлення.");
    }

    public static async Task ApplyAsync(
        string[] arguments,
        CancellationToken cancellationToken = default)
    {
        if (!IsApplyCommand(arguments))
        {
            throw new ArgumentException("Некоректні аргументи помічника оновлення.", nameof(arguments));
        }

        var targetPath = Path.GetFullPath(arguments[1]);
        if (!string.Equals(
            Path.GetFileName(targetPath),
            ApplicationFileName,
            StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Шлях до програми не пройшов перевірку.");
        }

        var updaterPath = Environment.ProcessPath
            ?? throw new InvalidOperationException("Не вдалося визначити файл помічника оновлення.");

        if (string.Equals(updaterPath, targetPath, StringComparison.OrdinalIgnoreCase) ||
            !File.Exists(updaterPath) ||
            !File.Exists(targetPath))
        {
            throw new InvalidOperationException("Не знайдено стару або нову копію програми.");
        }

        if (!int.TryParse(arguments[2], NumberStyles.None, CultureInfo.InvariantCulture, out var parentProcessId) ||
            parentProcessId <= 0 ||
            parentProcessId == Environment.ProcessId)
        {
            throw new InvalidOperationException("Некоректний ідентифікатор попереднього процесу.");
        }

        await WaitForParentExitAsync(parentProcessId, cancellationToken).ConfigureAwait(false);

        var targetDirectory = Path.GetDirectoryName(targetPath)
            ?? throw new InvalidOperationException("Не вдалося визначити теку програми.");
        var replacementPath = targetPath + ".new";
        var backupPath = targetPath + ".previous";

        try
        {
            File.Copy(updaterPath, replacementPath, overwrite: true);
            if (File.Exists(backupPath))
            {
                File.Delete(backupPath);
            }

            // Antivirus scanners often hold a fresh EXE for a moment.
            for (var attempt = 1; ; attempt++)
            {
                try
                {
                    File.Replace(replacementPath, targetPath, backupPath, ignoreMetadataErrors: true);
                    break;
                }
                catch (Exception exception) when (
                    (exception is IOException or UnauthorizedAccessException) && attempt < ReplaceAttempts)
                {
                    await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken).ConfigureAwait(false);
                }
            }

            using var restarted = Process.Start(new ProcessStartInfo
            {
                FileName = targetPath,
                WorkingDirectory = targetDirectory,
                UseShellExecute = true
            });

            if (restarted is null)
            {
                throw new InvalidOperationException("Windows не зміг повторно запустити LISERDI Presence.");
            }

            await Task.Delay(TimeSpan.FromSeconds(6), cancellationToken).ConfigureAwait(false);
            restarted.Refresh();
            if (restarted.HasExited)
            {
                throw new InvalidOperationException(
                    $"Оновлена програма завершилася під час запуску (код {restarted.ExitCode}).");
            }

            try
            {
                File.Delete(backupPath);
            }
            catch (IOException)
            {
                // The new app is running; retaining the backup is safer than rolling back.
            }
            catch (UnauthorizedAccessException)
            {
                // The new app is running; retaining the backup is safer than rolling back.
            }
        }
        catch
        {
            if (File.Exists(backupPath))
            {
                File.Move(backupPath, targetPath, overwrite: true);
            }

            // Bring the old version back up so the user is not left without the app.
            try
            {
                using var previous = Process.Start(new ProcessStartInfo
                {
                    FileName = targetPath,
                    WorkingDirectory = targetDirectory,
                    UseShellExecute = true
                });
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // The original error below is the one to report.
            }

            throw;
        }
        finally
        {
            if (File.Exists(replacementPath))
            {
                try
                {
                    File.Delete(replacementPath);
                }
                catch (IOException)
                {
                    // A leftover .new file is safe and can be overwritten on the next update.
                }
                catch (UnauthorizedAccessException)
                {
                    // A leftover .new file is safe and can be overwritten on the next update.
                }
            }
        }
    }

    private static async Task WaitForParentExitAsync(
        int processId,
        CancellationToken cancellationToken)
    {
        try
        {
            using var parent = Process.GetProcessById(processId);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeout.CancelAfter(TimeSpan.FromMinutes(2));

            try
            {
                await parent.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                throw new TimeoutException("Попередня копія LISERDI Presence не завершилася.");
            }
        }
        catch (ArgumentException)
        {
            // The previous process already exited before the helper started.
        }
    }
}
