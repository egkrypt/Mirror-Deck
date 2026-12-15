using System.IO.Pipes;
using Avalonia.Threading;

namespace MirrorDeck.Desktop;

internal sealed class InstanceChannel : IDisposable
{
    private readonly CancellationTokenSource shutdown = new();
    private static readonly string Pipe = "MirrorDeck.Desktop." + System.Diagnostics.Process.GetCurrentProcess().SessionId + (Shell.loopbackTest ? ".Test" : "");
    private static readonly string[] Commands = ["--show", "--toggle-airplay", "--fix-connection", "--settings", "--recordings"];

    public static int Forward(string[] args)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", Pipe, PipeDirection.InOut, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
            using var timeout = new CancellationTokenSource(3500);
            client.ConnectAsync(timeout.Token).GetAwaiter().GetResult();
            int code = args.Length == 1 ? Array.IndexOf(Commands, args[0]) : 0;
            client.WriteByte((byte)Math.Max(0, code));
            var ack = new byte[1];
            client.ReadExactlyAsync(ack, timeout.Token).AsTask().GetAwaiter().GetResult();
            return ack[0] == 1 ? 0 : 1;
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or UnauthorizedAccessException)
        { return 1; }
    }

    public async Task Listen(Action<string> dispatch)
    {
        var token = shutdown.Token;
        using var server = new NamedPipeServerStream(Pipe, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance);
        while (!token.IsCancellationRequested)
        {
            try
            {
                await server.WaitForConnectionAsync(token).ConfigureAwait(false);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(1500);
                var buffer = new byte[1];
                await server.ReadExactlyAsync(buffer, timeout.Token).ConfigureAwait(false);
                if (buffer[0] >= Commands.Length) continue;
                Dispatcher.UIThread.Post(() => dispatch(Commands[buffer[0]]));
                await server.WriteAsync(new byte[] { 1 }, timeout.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException) { }
            finally { try { server.Disconnect(); } catch (InvalidOperationException) { } }
        }
    }

    public void Dispose()
    {
        shutdown.Cancel();
        shutdown.Dispose();
    }
}
