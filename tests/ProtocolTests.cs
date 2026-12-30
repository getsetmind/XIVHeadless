using System.Buffers.Binary;
using System.IO.Pipes;

namespace XIVHeadless;

internal static class ProtocolTests
{
    internal static async Task Verify(Action<bool, string> check)
    {
        check(RenderCommand.Parse(["pause", "1"], false) == 1, "pause minimum");
        check(RenderCommand.Parse(["blank", "300"], false) == 1300, "blank wire compatibility");
        check(RenderCommand.Parse(["blank", "1", "--visible"], true) == 2001, "CLI visible mode");
        check(RenderCommand.Parse(["blank", "1", "--visible"], false) == null, "chat rejects CLI-only mode");
        check(RenderCommand.Parse(["off"], false) == 0 && RenderCommand.Parse(["status"], false) == -1, "wire opcodes");
        foreach (var invalid in new[] { "-1", "0", "301", "1.1", "2147483648" })
            check(RenderCommand.Parse(["pause", invalid], true) == null, "reject duration " + invalid);
        foreach (int invalid in new[] { -2, 301, 1000, 1301, 2000, 2301, RenderCommand.HoldStart, int.MaxValue })
            check(!RenderCommand.IsValid(invalid), "reject invalid wire opcode " + invalid);
        check(RenderCommand.IsValid(RenderCommand.HoldExtend | 1), "accept hold renewal with owner");
        check(!RenderCommand.IsValid(WorldStatus.Command), "status query never changes render mode");
        check(RenderCommand.BlankDuration(2001) == 1 && RenderCommand.BlankDuration(2300) == 300 &&
            RenderCommand.IsBlank(2001) && RenderCommand.IsBlank(2300) && !RenderCommand.IsBlank(2000) && !RenderCommand.IsBlank(2301), "visible blank bounds");

        await VerifyPipe(check);
    }

    private static async Task VerifyPipe(Action<bool, string> check)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        int seen = 0;
        var serve = Wire.Listen(Environment.ProcessId, (cmd, token) =>
        {
            Interlocked.Increment(ref seen);
            return Task.FromResult(new Reply(true, cmd.ToString(), null));
        }, ex => throw ex, cts.Token, _ => Task.FromResult(WorldStatus.Sample(0x100000003, true, false, 101)));
        using (var pipe = new NamedPipeClientStream(".", Protocol.PipeName(Environment.ProcessId),
            PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly))
        {
            await pipe.ConnectAsync(1200, cts.Token);
            await pipe.WriteAsync("WLD1"u8.ToArray(), cts.Token);
            var bytes = new byte[28];
            await pipe.ReadExactlyAsync(bytes, cts.Token);
            check(BinaryPrimitives.ReadInt32LittleEndian(bytes) == 24 && bytes.AsSpan(4, 4).SequenceEqual("WLD1"u8)
                && BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(8)) == Environment.ProcessId
                && BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(12)) == 0x100000003
                && BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(20)) == 101
                && BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(24)) == 2 && seen == 0,
                "fixed-length world reply, no render control or full snapshot");
        }
        foreach (int v in new[] { -1, 0, 1, 300, 301, -2, int.MaxValue, 999, 1000, 1001, 1300, 1301 })
        {
            var result = await Wire.Query(Environment.ProcessId, v, cts.Token);
            check(v is >= -1 and <= 300 or >= 1001 and <= 1300 ? result.Ok && result.Error == v.ToString() : !result.Ok, "wire limits " + v);
        }
        check(seen == 6, "invalid commands never dispatched");
        foreach (var op in new[] { RenderCommand.HoldStart, RenderCommand.HoldExtend, RenderCommand.HoldEnd })
        {
            check(!(await Wire.Query(Environment.ProcessId, op, cts.Token)).Ok, "zero owner rejected");
            check((await Wire.Query(Environment.ProcessId, op | 42, cts.Token)).Ok, "valid hold operation");
        }
        check(seen == 9, "no empty owner dispatch");
        // Legacy session and gameplay requests must never reach the render handler.
        foreach (int retired in Enumerable.Range(-111, 12).Append(-200).Append(-210))
            check(!(await Wire.Query(Environment.ProcessId, retired, cts.Token)).Ok && seen == 9,
                "gameplay command rejected: " + retired);
        try
        {
            await Wire.QueryWorld(Environment.ProcessId, RenderCommand.Snapshot, cts.Token);
            check(false, "do not accept a successful response without a world");
        }
        catch (InvalidOperationException ex) { check(ex.Message == "-1", "propagate snapshot error"); }
        cts.Cancel();
        await serve.WaitAsync(TimeSpan.FromSeconds(1));
    }
}
