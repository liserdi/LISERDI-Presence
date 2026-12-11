using Liserdi.Presence.Core.Models;

namespace Liserdi.Presence.Core.Services;

public interface IGameProcessDetector
{
    GameSessionSnapshot GetSnapshot(GameDefinition game, DateTimeOffset now);
}
