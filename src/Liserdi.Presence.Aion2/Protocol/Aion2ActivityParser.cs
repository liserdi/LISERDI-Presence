using System.Buffers.Binary;
using Liserdi.Presence.Aion2.Models;

namespace Liserdi.Presence.Aion2.Protocol;

/// <summary>
/// Parses documented server-to-client activity records for the local character.
/// It retains only the activity category and an expiry, not item or recipe data.
/// </summary>
public static class Aion2ActivityParser
{
    private static readonly TimeSpan InProgressTimeout = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan GatheringResultDuration = TimeSpan.FromMinutes(5);

    public static bool TryParse(
        ushort opcode,
        ReadOnlySpan<byte> body,
        DateTimeOffset observedAtUtc,
        out Aion2SessionDataUpdate update,
        out int bytesConsumed)
    {
        update = null!;
        bytesConsumed = 0;

        switch (opcode)
        {
            case 0x318D when TryParseGatheringStarted(body, observedAtUtc, out update, out var gatheringStartBytes):
                bytesConsumed = gatheringStartBytes + 2;
                return true;
            case 0x338D when TryParseGatheringEnded(body, observedAtUtc, out update, out var gatheringEndBytes):
                bytesConsumed = gatheringEndBytes + 2;
                return true;
            case 0x6F8D when TryParseCraftingStarted(body, observedAtUtc, out update, out var craftingStartBytes):
                bytesConsumed = craftingStartBytes + 2;
                return true;
            case 0x718D when TryParseCraftingEnded(body, observedAtUtc, out update, out var craftingEndBytes):
                bytesConsumed = craftingEndBytes + 2;
                return true;
            default:
                return false;
        }
    }

    private static bool TryParseGatheringStarted(ReadOnlySpan<byte> body, DateTimeOffset observedAtUtc, out Aion2SessionDataUpdate update, out int bytesConsumed)
    {
        update = null!;
        bytesConsumed = 0;
        if (body.Length < 14 || body[0] != 0 || body[1] != 0)
        {
            return false;
        }

        var offset = 2;
        if (!Aion2IdentityParser.TryReadVarUInt(body, ref offset, out var nodeId) ||
            nodeId is 0 or > 0x7FFF_FFFF || offset + 12 > body.Length)
        {
            return false;
        }

        var attempt = BinaryPrimitives.ReadUInt32LittleEndian(body[offset..]);
        offset += 4;
        var outcome = body[offset++];
        if (attempt is 0 or > 100_000 || outcome is not (0 or 1 or 6 or 7))
        {
            return false;
        }

        if (body[offset++] != 0 || body[offset++] != 0)
        {
            return false;
        }

        var grade = body[offset++];
        if (grade is not (1 or 2) ||
            body[offset++] != 0 || body[offset++] != 0 || body[offset++] != 0)
        {
            return false;
        }

        var steps = body[offset++];
        if (steps is 0 or > 20 || body.Length - offset < steps * 27)
        {
            return false;
        }

        for (var index = 0; index < steps; index++)
        {
            if (body[offset + (index * 27) + 1] != 1)
            {
                return false;
            }
        }

        bytesConsumed = offset + (steps * 27);
        update = new Aion2SessionDataUpdate(
            null, null, null, observedAtUtc,
            new Aion2PlayerActivity(Aion2PlayerActivityKind.Gathering, observedAtUtc + InProgressTimeout));
        return true;
    }

    private static bool TryParseGatheringEnded(ReadOnlySpan<byte> body, DateTimeOffset observedAtUtc, out Aion2SessionDataUpdate update, out int bytesConsumed)
    {
        update = null!;
        bytesConsumed = 0;
        if (body.Length < 10 || body[0] > 2)
        {
            return false;
        }

        var offset = 2;
        if (!Aion2IdentityParser.TryReadVarUInt(body, ref offset, out var nodeId) ||
            nodeId is 0 or > 0x7FFF_FFFF || offset + 8 > body.Length)
        {
            return false;
        }

        var itemId = BinaryPrimitives.ReadUInt32LittleEndian(body[offset..]);
        offset += 4;
        var itemCount = BinaryPrimitives.ReadUInt32LittleEndian(body[offset..]);
        offset += 4;
        if (itemId > 1_000_000_000 || itemCount > 1_000_000)
        {
            return false;
        }

        bytesConsumed = offset;
        update = new Aion2SessionDataUpdate(
            null, null, null, observedAtUtc,
            new Aion2PlayerActivity(Aion2PlayerActivityKind.Gathering, observedAtUtc + GatheringResultDuration));
        return true;
    }

    private static bool TryParseCraftingStarted(ReadOnlySpan<byte> body, DateTimeOffset observedAtUtc, out Aion2SessionDataUpdate update, out int bytesConsumed)
    {
        update = null!;
        bytesConsumed = 0;
        if (body.Length < 12 || body[0] != 0)
        {
            return false;
        }

        var offset = 2;
        if (!Aion2IdentityParser.TryReadVarUInt(body, ref offset, out var stationId) ||
            stationId is 0 or > 0x7FFF_FFFF || offset + 6 > body.Length)
        {
            return false;
        }

        var recipeId = BinaryPrimitives.ReadUInt32LittleEndian(body[offset..]);
        offset += 4;
        var outcome = body[offset++];
        if (recipeId is 0 or > 1_000_000_000 ||
            outcome is not (0 or 1 or 5 or 13) || body[offset++] != 0)
        {
            return false;
        }

        if (!TrySkipCraftingRace(body, ref offset) ||
            ((outcome & 0x04) != 0 && !TrySkipCraftingRace(body, ref offset)))
        {
            return false;
        }

        bytesConsumed = offset;
        update = new Aion2SessionDataUpdate(
            null, null, null, observedAtUtc,
            new Aion2PlayerActivity(Aion2PlayerActivityKind.Crafting, observedAtUtc + InProgressTimeout));
        return true;
    }

    private static bool TryParseCraftingEnded(ReadOnlySpan<byte> body, DateTimeOffset observedAtUtc, out Aion2SessionDataUpdate update, out int bytesConsumed)
    {
        update = null!;
        bytesConsumed = 0;
        if (body.Length < 4 || body[0] > 2)
        {
            return false;
        }

        var offset = 2;
        if (!Aion2IdentityParser.TryReadVarUInt(body, ref offset, out var stationId) ||
            stationId is 0 or > 0x7FFF_FFFF || offset >= body.Length || body[offset] is < 3 or > 5)
        {
            return false;
        }

        bytesConsumed = offset + 1;
        update = new Aion2SessionDataUpdate(null, null, null, observedAtUtc, ClearPlayerActivity: true);
        return true;
    }

    private static bool TrySkipCraftingRace(ReadOnlySpan<byte> body, ref int offset)
    {
        if (offset >= body.Length)
        {
            return false;
        }

        var steps = body[offset++];
        if (steps is 0 or > 20 || body.Length - offset < (steps * 10) + 1)
        {
            return false;
        }

        for (var index = 0; index < steps; index++)
        {
            var stepOffset = offset + (index * 10);
            if (body[stepOffset + 1] != 0)
            {
                return false;
            }

            var firstTiming = BinaryPrimitives.ReadUInt32LittleEndian(body[(stepOffset + 2)..]);
            var secondTiming = BinaryPrimitives.ReadUInt32LittleEndian(body[(stepOffset + 6)..]);
            if (firstTiming != secondTiming)
            {
                return false;
            }
        }

        offset += steps * 10;
        if (body[offset] != 0)
        {
            return false;
        }

        offset++;
        return true;
    }
}
