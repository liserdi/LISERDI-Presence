using Xunit;
using Liserdi.Presence.Core.Models;

namespace Liserdi.Presence.Core.Tests;

public sealed class GameDefinitionTests
{
    [Fact]
    public void Aion2DefinitionUsesKnownWindowsProcessName()
    {
        Assert.Equal("aion2", GameDefinition.Aion2.Id);
        Assert.Equal("AION 2", GameDefinition.Aion2.DisplayName);
        Assert.Contains("AION2", GameDefinition.Aion2.ProcessNames);
    }
}
