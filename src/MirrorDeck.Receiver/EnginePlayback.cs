using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text.Json;
using MirrorDeck.Core;

namespace MirrorDeck.App;

internal static class EnginePlayback
{
    internal static async Task<string> PlayAsync(nint window, string path, CancellationToken cancellationToken)
    {
        string pipeName = PlaybackProtocol.PipePrefix + Guid.NewGuid().ToString("N");
        using var pipe = new NamedPipeServerStream(pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly | PipeOptions.FirstPipeInstance);
        using var engine = new Process { StartInfo = StartInfo(pipeName) };

        try
        {
            if (!MirrorDeck.Platform.Windows.ChildJob.Start(engine))
                return "Playback failed. The engine process could not be started.";
        }
        catch (Win32Exception error)
        {
            return $"Playback failed. Could not launch MirrorDeck.Engine.exe. {error.Message}";
        }

        using var finish = new CancellationTokenSource();
        try
        {
            using var startup = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            startup.CancelAfter(TimeSpan.FromSeconds(8));
            var connected = pipe.WaitForConnectionAsync(startup.Token);
            if (await Task.WhenAny(connected, engine.WaitForExitAsync(finish.Token)) != connected)
            {
                await startup.CancelAsync();
                try { await connected; }
                catch (OperationCanceledException) { }
                return $"Playback failed. The engine exited during startup (code {engine.ExitCode}).";
            }
            await connected;
            var request = new PlaybackRequest(PlaybackProtocol.Version, window.ToInt64(), Path.GetFullPath(path));
            await PlaybackProtocol.WriteAsync(pipe, request, startup.Token);

            var response = PlaybackProtocol.ReadAsync<PlaybackResult>(pipe, finish.Token);
            if (await Task.WhenAny(response, Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken)) != response)
            {
                finish.CancelAfter(TimeSpan.FromSeconds(3));
                await pipe.WriteAsync(new byte[] { PlaybackProtocol.Stop }, finish.Token);
            }

            var result = await response;
            if (cancellationToken.IsCancellationRequested)
                return "Playback stopped.";
            return result.ExitCode == 0 ? result.Message : $"Playback failed. {result.Message}";
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return "Playback stopped.";
        }
        catch (OperationCanceledException)
        {
            return "Playback failed. The engine did not connect in time.";
        }
        catch (Exception error) when (error is IOException or JsonException or ArgumentException or UnauthorizedAccessException)
        {
            return cancellationToken.IsCancellationRequested
                ? "Playback stopped."
                : $"Playback failed. The engine connection ended. {error.Message}";
        }
        finally
        {
            await finish.CancelAsync();
            await FinishProcessAsync(engine);
        }
    }

    private static ProcessStartInfo StartInfo(string pipeName)
    {
        var info = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "MirrorDeck.Engine.exe"))
        {
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        info.ArgumentList.Add("--playback-pipe");
        info.ArgumentList.Add(pipeName);

        // Use the same .NET runtime installation as the UI, including a workspace SDK.
        var dotnetRoot = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
        info.Environment["DOTNET_ROOT"] = dotnetRoot;
        info.Environment[$"DOTNET_ROOT_{RuntimeInformation.ProcessArchitecture.ToString().ToUpperInvariant()}"] = dotnetRoot;
        return info;
    }

    private static async Task FinishProcessAsync(Process engine)
    {
        using var grace = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        try
        {
            await engine.WaitForExitAsync(grace.Token);
        }
        catch (OperationCanceledException)
        {
            try { engine.Kill(); }
            catch (InvalidOperationException) when (engine.HasExited) { }
            await engine.WaitForExitAsync();
        }
    }
}
