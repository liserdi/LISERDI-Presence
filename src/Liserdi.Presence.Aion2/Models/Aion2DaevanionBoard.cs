using System.Text.Json;

namespace Liserdi.Presence.Aion2.Models;

public sealed record Aion2DaevanionBoard(
    int Id,
    string Name,
    JsonElement Data);
