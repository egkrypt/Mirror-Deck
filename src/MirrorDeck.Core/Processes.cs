using System.Diagnostics;
using System.Text;

namespace MirrorDeck.Core;

public sealed record Tools(string Adb, string Scrcpy);
public interface IToolLocator
{
    Tools? Find(AppSettings preferences);
    Task InstallAsync(CancellationToken cancellation);
}

public record Output(int Exit, string Text);
public interface IProcessRunner
{
    Task<Output> Run(string path, IReadOnlyList<string> args, CancellationToken token,
        string? input = null, Action<string>? line = null, string? adb = null);

    Task<Output> Run(string path, IReadOnlyList<string> args, CancellationToken token,
        string? input, Action<string>? line, string? adb, Action<Process>? onStarted) =>
        Run(path, args, token, input, line, adb);

    Task<Output> RunWithTimeout(string path, IReadOnlyList<string> args, TimeSpan timeout, CancellationToken token) =>
        Run(path, args, token);
}

public sealed class ProcessRunner(Action<Process> requestStop, Func<Process, bool>? launch = null) : IProcessRunner
{
    public Action<Process>? ViewerStarted { get; set; }

    public static ProcessStartInfo Command(string path, IReadOnlyList<string> args)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException(nameof(path));
        var start = new ProcessStartInfo(path)
        {
            CreateNoWindow = true, UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(path)!,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        foreach (string arg in args) start.ArgumentList.Add(arg);
        return start;
    }

    public Task<Output> Run(string path, IReadOnlyList<string> args, CancellationToken token,
        string? input = null, Action<string>? line = null, string? adb = null) =>
        RunCoreAsync(path, args, token, input, line, adb, null, TimeSpan.FromSeconds(9));

    public Task<Output> Run(string path, IReadOnlyList<string> args, CancellationToken token,
        string? input, Action<string>? line, string? adb, Action<Process>? onStarted) =>
        RunCoreAsync(path, args, token, input, line, adb, onStarted, TimeSpan.FromSeconds(9));

    public Task<Output> RunWithTimeout(string path, IReadOnlyList<string> args, TimeSpan timeout, CancellationToken token) =>
        RunCoreAsync(path, args, token, null, null, null, null, timeout);

    private async Task<Output> RunCoreAsync(string path, IReadOnlyList<string> args, CancellationToken token,
        string? input, Action<string>? line, string? adb, Action<Process>? onStarted, TimeSpan commandTimeout)
    {
        token.ThrowIfCancellationRequested();
        var start = Command(path, args);
        if (adb != null)
        {
            start.Environment["ADB"] = adb;
            var server = Path.Combine(start.WorkingDirectory, "scrcpy-server");
            if (File.Exists(server)) start.Environment["SCRCPY_SERVER_PATH"] = server;
        }
        start.RedirectStandardInput = input != null;
        using var process = new Process { StartInfo = start };
        var text = new StringBuilder();
        void Handle(object sender, DataReceivedEventArgs e)
        {
            if (e.Data == null) return;
            lock (text)
            {
                if (text.Length > 128 * 1024) text.Remove(0, text.Length / 2);
                text.AppendLine(e.Data);
                line?.Invoke(e.Data);
            }
        }
        process.OutputDataReceived += Handle;
        process.ErrorDataReceived += Handle;
        if (!(launch?.Invoke(process) ?? process.Start())) throw new IOException();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        if (line == null) timeout.CancelAfter(commandTimeout);
        try
        {
            if (line != null) (onStarted ?? ViewerStarted)?.Invoke(process);
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            if (input != null)
            {
                await process.StandardInput.WriteLineAsync(input);
                process.StandardInput.Close();
            }
            await process.WaitForExitAsync(timeout.Token);
            return new(process.ExitCode, text.ToString());
        }
        catch
        {
            if (!process.HasExited && line != null)
            {
                try { requestStop(process); await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(3)); }
                catch { /* force termination below if the viewer cannot close */ }
            }
            if (!process.HasExited) process.Kill();
            throw;
        }
    }

    public async Task Screenshot(string adb, string serial, string path, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(12));
        using var proc = new Process { StartInfo = Command(adb, ["-s", serial, "exec-out", "screencap", "-p"]) };
        if (!(launch?.Invoke(proc) ?? proc.Start())) throw new IOException();
        try
        {
            var error = proc.StandardError.ReadToEndAsync(timeout.Token);
            using var image = new MemoryStream();
            byte[] data = new byte[65536];
            int count;
            while ((count = await proc.StandardOutput.BaseStream.ReadAsync(data, timeout.Token)) > 0)
            {
                if (image.Length + count > 48 * 1024 * 1024) throw new InvalidDataException();
                image.Write(data, 0, count);
            }
            await proc.WaitForExitAsync(timeout.Token);
            await error;
            if (proc.ExitCode != 0 || !image.GetBuffer().AsSpan(0, (int)image.Length).StartsWith(new byte[] {137,80,78,71,13,10,26,10}))
                throw new InvalidDataException();
            await using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            image.Position = 0;
            await image.CopyToAsync(file, timeout.Token);
        }
        finally { if (!proc.HasExited) proc.Kill(); }
    }
}
