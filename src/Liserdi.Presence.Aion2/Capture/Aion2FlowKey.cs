using System.Net;

namespace Liserdi.Presence.Aion2.Capture;

public readonly record struct Aion2FlowKey(
    IPAddress SourceAddress,
    ushort SourcePort,
    IPAddress DestinationAddress,
    ushort DestinationPort)
{
    public override string ToString() =>
        $"{SourceAddress}:{SourcePort} → {DestinationAddress}:{DestinationPort}";
}
