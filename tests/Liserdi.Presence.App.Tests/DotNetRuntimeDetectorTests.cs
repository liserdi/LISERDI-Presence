using System.IO;
using Liserdi.Presence.App;
using Xunit;

namespace Liserdi.Presence.App.Tests;

public sealed class DotNetRuntimeDetectorTests
{
    [Fact]
    public void DetectsWindowsDesktopRuntimeTenOnly()
    {
        var root = Path.Combine(Path.GetTempPath(), $"liserdi-dotnet-{Guid.NewGuid():N}");
        var runtimePath = Path.Combine(root, "shared", "Microsoft.WindowsDesktop.App");
        Directory.CreateDirectory(Path.Combine(runtimePath, "10.0.16"));
        Directory.CreateDirectory(Path.Combine(runtimePath, "9.0.14"));

        try
        {
            Assert.True(DotNetRuntimeDetector.HasWindowsDesktopRuntime10([root]));
            Assert.False(DotNetRuntimeDetector.HasWindowsDesktopRuntime10([Path.Combine(root, "missing")]));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
