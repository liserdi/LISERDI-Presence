using System.IO;

namespace Liserdi.Presence.App;

internal static class DotNetRuntimeDetector
{
    public static bool IsInstalled()
    {
        var roots = new[]
        {
            Environment.GetEnvironmentVariable("DOTNET_ROOT_X64"),
            Environment.GetEnvironmentVariable("DOTNET_ROOT"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "dotnet"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "dotnet"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dotnet")
        };

        return HasWindowsDesktopRuntime10(roots);
    }

    internal static bool HasWindowsDesktopRuntime10(IEnumerable<string?> dotnetRoots)
    {
        ArgumentNullException.ThrowIfNull(dotnetRoots);

        foreach (var root in dotnetRoots.Where(static value => !string.IsNullOrWhiteSpace(value)))
        {
            var runtimeDirectory = Path.Combine(root!, "shared", "Microsoft.WindowsDesktop.App");
            if (!Directory.Exists(runtimeDirectory))
            {
                continue;
            }

            try
            {
                foreach (var versionDirectory in Directory.EnumerateDirectories(runtimeDirectory, "10.*"))
                {
                    var versionName = Path.GetFileName(versionDirectory);
                    if (Version.TryParse(versionName, out var version) && version.Major == 10)
                    {
                        return true;
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // An inaccessible optional runtime path is treated as not installed.
            }
        }

        return false;
    }
}
