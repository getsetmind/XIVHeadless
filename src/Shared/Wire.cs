using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text.Json;

namespace XIVHeadless;

// Foreground 'join' sends an exact stage to guard against a changing game
// screen between the snapshot and dispatch. Manual 'enter' requests one step.
internal enum LobbyRequest
{
    Single = -100, Start = -101, Select = -102, Choose = -103, Confirm = -104, Verify = -105, ExitWarp = -106,
    InnWalk = -107, InnStop = -108, InnInteract = -109, InnTalk = -110, InnEnter = -111
}

internal static class Wire
{
    // Four-byte command whitelist. Only dedicated character commands
    // accept data: a single, strictly bounded character display name.
    public const int Enter = (int)LobbyRequest.Single;
    public const int ExitWindowless = -200;
    internal static bool IsInn(int value) => value is >= (int)LobbyRequest.InnEnter and <= (int)LobbyRequest.InnWalk;
    private static bool IsLobby(int value) => value is >= (int)LobbyRequest.InnEnter and <= Enter;
    public static bool IsCharacterName(string? name)
    {
        if (name == null || name.Length is < 5 or > 21) return false;
        var parts = name.Split(' ');
        return parts.Length == 2 && parts.All(part => part.Length is >= 2 and <= 15 &&
            char.IsAsciiLetter(part[0]) && char.IsAsciiLetter(part[^1]) &&
            part.All(c => char.IsAsciiLetter(c) || c is '\'' or '-'));
    }
    public const int Snapshot = -1, Restore = 0, BlankBase = 1000, VisibleBlankBase = 2000;
    public static bool IsVisibleBlank(int command) => command is > VisibleBlankBase and <= VisibleBlankBase + RenderLease.MaxSeconds;
    public static bool IsBlank(int command) => command is > BlankBase and <= BlankBase + RenderLease.MaxSeconds || IsVisibleBlank(command);
    public static int BlankDuration(int command) => command - (IsVisibleBlank(command) ? VisibleBlankBase : BlankBase);

    // Lower bits identify the foreground controller so a late renewal or release
    // cannot override a later command. The current-user pipe controls access.
    public const int HoldStart = 1 << 24, HoldExtend = 2 << 24, HoldEnd = 3 << 24;
    public const int OwnerMask = (1 << 24) - 1;
    public const int HoldSeconds = 8;
    public static int HoldOperation(int command)
    {
        var op = command & ~OwnerMask;
        return (command & OwnerMask) != 0 && op is HoldStart or HoldExtend or HoldEnd ? op : 0;
    }

    public static async Task<Reply> Query(int pid, int request, CancellationToken cancel, string? character = null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(8000);
        var token = timeout.Token;
        using var pipe = new NamedPipeClientStream(".", Protocol.PipeName(pid), PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, System.Security.Principal.TokenImpersonationLevel.Identification);
        await pipe.ConnectAsync(1200, token).ConfigureAwait(false);
        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, request);
        if (IsLobby(request))
        {
            if (!IsCharacterName(character)) throw new ArgumentException("Expected a character name");
            var bytes = System.Text.Encoding.ASCII.GetBytes(character!);
            var packet = new byte[5 + bytes.Length];
            header.CopyTo(packet, 0);
            packet[4] = (byte)bytes.Length;
            bytes.CopyTo(packet, 5);
            await pipe.WriteAsync(packet, token).ConfigureAwait(false);
        }
        else await pipe.WriteAsync(header, token).ConfigureAwait(false);
        await pipe.ReadExactlyAsync(header, token).ConfigureAwait(false);
        int count = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (count is <= 0 or > Protocol.MaxBytes) throw new InvalidDataException("Invalid reply length");
        byte[] data = new byte[count];
        await pipe.ReadExactlyAsync(data, token).ConfigureAwait(false);
        var value = JsonSerializer.Deserialize<Reply>(data, Protocol.Json) ?? throw new InvalidDataException("Empty reply");
        if (value.World != null && (value.World.Version != Protocol.Version || value.World.Pid != pid))
            throw new InvalidDataException("Session mismatch");
        return value;
    }

    public static async Task Listen(int pid, Func<int, CancellationToken, Task<Reply>> read,
        Action<Exception> report, CancellationToken stop, Func<LobbyRequest, string, CancellationToken, Task<Reply>>? lobby = null)
    {
        long nextLog = 0;
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var server = new NamedPipeServerStream(Protocol.PipeName(pid), PipeDirection.InOut,
                    1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(stop).ConfigureAwait(false);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
                timeout.CancelAfter(2200);
                var token = timeout.Token;
                byte[] header = new byte[4];
                await server.ReadExactlyAsync(header, token).ConfigureAwait(false);
                int command = BinaryPrimitives.ReadInt32LittleEndian(header);
                // Very slow software-rendered frames can stall framework callbacks.
                // Keep the shorter deadline for lobby actions and incomplete packets.
                if (IsInn(command) || command is Snapshot or Restore or ExitWindowless or (int)LobbyRequest.ExitWarp or (int)LobbyRequest.Verify || IsBlank(command) ||
                    command is > 0 and <= RenderLease.MaxSeconds || HoldOperation(command) != 0)
                    timeout.CancelAfter(6000);
                Reply value = new(false, "invalid command", null);
                if (IsLobby(command))
                {
                    await server.ReadExactlyAsync(header.AsMemory(0, 1), token).ConfigureAwait(false);
                    if (header[0] is >= 5 and <= 21)
                    {
                        byte[] bytes = new byte[header[0]];
                        await server.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
                        var name = System.Text.Encoding.ASCII.GetString(bytes);
                        if (lobby != null && IsCharacterName(name))
                            value = await lobby((LobbyRequest)command, name, token).WaitAsync(token).ConfigureAwait(false);
                    }
                }
                else if (command == ExitWindowless || command is >= Snapshot and <= RenderLease.MaxSeconds || IsBlank(command) || HoldOperation(command) != 0)
                    value = await read(command, token).WaitAsync(token).ConfigureAwait(false);
                byte[] json = JsonSerializer.SerializeToUtf8Bytes(value, Protocol.Json);
                if (json.Length > Protocol.MaxBytes)
                    json = JsonSerializer.SerializeToUtf8Bytes(new Reply(false, "reply too large", null), Protocol.Json);
                BinaryPrimitives.WriteInt32LittleEndian(header, json.Length);
                await server.WriteAsync(header, token).ConfigureAwait(false);
                await server.WriteAsync(json, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) { }
            catch (EndOfStreamException) { }
            catch (Exception ex)
            {
                if (Environment.TickCount64 >= nextLog && !stop.IsCancellationRequested)
                {
                    nextLog = Environment.TickCount64 + 60000;
                    report(ex);
                }
                if (!stop.IsCancellationRequested) await Task.Delay(100).ConfigureAwait(false);
            }
        }
    }
}
