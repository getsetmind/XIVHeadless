using System.Buffers.Binary;
using System.IO.Pipes;
using System.Text.Json;

namespace XIVHeadless;

internal static class Wire
{
    public static async Task<World> QueryWorld(int pid, int command, CancellationToken token)
    {
        var reply = await Query(pid, command, token).ConfigureAwait(false);
        return reply is { Ok: true, World: { } world } ? world
            : throw new InvalidOperationException(reply.Error ?? "No data");
    }

    public static async Task<Reply> Query(int pid, int request, CancellationToken cancel)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        timeout.CancelAfter(8000);
        var token = timeout.Token;
        using var pipe = new NamedPipeClientStream(".", Protocol.PipeName(pid), PipeDirection.InOut,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly, System.Security.Principal.TokenImpersonationLevel.Identification);
        await pipe.ConnectAsync(1200, token).ConfigureAwait(false);
        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, request);
        await pipe.WriteAsync(header, token).ConfigureAwait(false);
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
        Action<Exception> report, CancellationToken stop,
        Func<CancellationToken, Task<WorldStatus>>? worldStatus = null)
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
                byte[] payload;
                if (command == WorldStatus.Command && worldStatus != null)
                {
                    var status = await worldStatus(token).WaitAsync(token).ConfigureAwait(false);
                    payload = status.Encode(pid);
                }
                else
                {
                    Reply value = new(false, "invalid command", null);
                    if (RenderCommand.IsValid(command))
                    {
                        // Allow a software-rendered frame to complete after receiving a full request.
                        timeout.CancelAfter(6000);
                        value = await read(command, token).WaitAsync(token).ConfigureAwait(false);
                    }
                    payload = JsonSerializer.SerializeToUtf8Bytes(value, Protocol.Json);
                    if (payload.Length > Protocol.MaxBytes)
                        payload = JsonSerializer.SerializeToUtf8Bytes(new Reply(false, "reply too large", null), Protocol.Json);
                }
                BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);
                await server.WriteAsync(header, token).ConfigureAwait(false);
                await server.WriteAsync(payload, token).ConfigureAwait(false);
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
