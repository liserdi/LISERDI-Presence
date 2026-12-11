using System.Buffers.Binary;
using System.Text;
using Liserdi.Presence.Aion2.Models;

namespace Liserdi.Presence.Aion2.Protocol;

/// <summary>
/// Validates the Global self-character identity record observed in server-to-client
/// AION 2 frames. It reads only the name, server id and class required to identify
/// the active character; unrelated packet fields are discarded.
/// </summary>
public static class Aion2IdentityParser
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static bool TryParseSelfInfo(
        ReadOnlySpan<byte> body,
        DateTimeOffset detectedAtUtc,
        out Aion2CharacterIdentity? identity)
    {
        identity = null;

        var offset = 0;
        if (!TryReadVarUInt(body, ref offset, out var actorId) ||
            actorId is 0 or > 0x7FFF_FFFF)
        {
            return false;
        }

        // Four-byte flags followed by a one-byte name-presence mask and name length.
        if (offset + 6 > body.Length)
        {
            return false;
        }

        offset += 4;
        var nameMask = body[offset];
        var nameLength = body[offset + 1];
        offset += 2;

        if ((nameMask & 0x01) == 0 ||
            nameLength is 0 or > 36 ||
            offset + nameLength + 6 > body.Length)
        {
            return false;
        }

        string name;
        try
        {
            name = StrictUtf8.GetString(body.Slice(offset, nameLength)).Trim();
        }
        catch (DecoderFallbackException)
        {
            return false;
        }

        if (name.Length is 0 or > 36 || name.Any(char.IsControl))
        {
            return false;
        }

        offset += nameLength;
        var serverId = BinaryPrimitives.ReadUInt16LittleEndian(body.Slice(offset, 2)).ToString();
        offset += 2;
        var classCode = BinaryPrimitives.ReadUInt32LittleEndian(body.Slice(offset, 4));

        if (!Aion2CharacterIdentity.RegionFromServerId(serverId).Equals("eu", StringComparison.Ordinal) &&
            Aion2CharacterIdentity.RegionFromServerId(serverId) is null)
        {
            return false;
        }

        var gameClass = ClassFromWire(classCode);
        if (gameClass == Aion2Class.Unknown)
        {
            return false;
        }

        var region = Aion2CharacterIdentity.RegionFromServerId(serverId);
        if (region is null)
        {
            return false;
        }

        identity = new Aion2CharacterIdentity(name, serverId, region, gameClass, detectedAtUtc);
        return true;
    }

    public static Aion2Class ClassFromWire(uint classCode) => classCode switch
    {
        >= 5 and <= 8 => Aion2Class.Gladiator,
        >= 9 and <= 12 => Aion2Class.Templar,
        >= 13 and <= 16 => Aion2Class.Ranger,
        >= 17 and <= 20 => Aion2Class.Assassin,
        >= 21 and <= 24 => Aion2Class.Elementalist,
        >= 25 and <= 28 => Aion2Class.Sorcerer,
        >= 29 and <= 32 => Aion2Class.Cleric,
        >= 33 and <= 36 => Aion2Class.Chanter,
        >= 45 and <= 48 => Aion2Class.Brawler,
        _ => Aion2Class.Unknown
    };

    internal static bool TryReadVarUInt(ReadOnlySpan<byte> data, ref int offset, out uint value)
    {
        value = 0;
        var shift = 0;

        for (var index = 0; index < 5; index++)
        {
            if (offset >= data.Length)
            {
                return false;
            }

            var current = data[offset++];
            value |= (uint)(current & 0x7F) << shift;

            if ((current & 0x80) == 0)
            {
                return true;
            }

            shift += 7;
        }

        return false;
    }
}
