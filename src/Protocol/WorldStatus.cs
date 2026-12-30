using System.Buffers.Binary;

namespace XIVHeadless;

internal enum WorldPhase : uint { Title, Loading, World }

// Fixed-length read-only reply to the Wine helper. Do not collect player
// identity, coordinates, inventory, chat, map markers or other snapshots.
internal readonly record struct WorldStatus(long Frame, uint Territory, WorldPhase Phase)
{
    public const int Command = 0x31444c57; // WLD1, little endian
    public const int Bytes = 24;

    public string PhaseName => Phase switch
    {
        WorldPhase.Title => "title",
        WorldPhase.World => "world",
        _ => "loading"
    };

    // A missing player has no territory. Zero is also transitional.
    public static WorldStatus Sample(long frame, bool loggedIn, bool loading, uint? playerTerritory)
    {
        if (!loading && !loggedIn) return new(frame, 0, WorldPhase.Title);
        if (loading || playerTerritory is null or 0) return new(frame, 0, WorldPhase.Loading);
        return new(frame, playerTerritory.Value, WorldPhase.World);
    }

    public byte[] Encode(int pid)
    {
        var data = new byte[Bytes];
        BinaryPrimitives.WriteInt32LittleEndian(data, Command);
        BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(4), pid);
        BinaryPrimitives.WriteInt64LittleEndian(data.AsSpan(8), Frame);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(16), Territory);
        BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(20), (uint)Phase);
        return data;
    }
}
