using System.Diagnostics;
using System.IO.Pipes;
using System.Security;

namespace Kesila.Monitor;

internal static class Maintenance
{
    public const string InstanceMutex = @"Local\Kesila.CodexMonitor.v2";
    private const byte Shutdown = 1;
    private static readonly string PipeName = $"Kesila.CodexMonitor.Maintenance.v1.{GetSessionId()}";
    private static readonly PipeOptions Options = PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly;

    public static int RequestShutdown()
    {
        try
        {
            if (!Mutex.TryOpenExisting(InstanceMutex, out var existing)) return 0;
            using (existing)
            {
                if (WaitForExit(existing, TimeSpan.Zero)) return 0;
                using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut, Options);
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
                RequestAsync(pipe, timeout.Token).GetAwaiter().GetResult();
                return WaitForExit(existing, TimeSpan.FromSeconds(20)) ? 0 : 3;
            }
        }
        catch (Exception error) when (error is IOException or TimeoutException or OperationCanceledException
            or UnauthorizedAccessException or SecurityException) { return 2; }
    }

    private static async Task RequestAsync(NamedPipeClientStream pipe, CancellationToken stop)
    {
        await pipe.ConnectAsync(stop).ConfigureAwait(false);
        await pipe.WriteAsync(new byte[] { Shutdown }, stop).ConfigureAwait(false);
        var reply = new byte[1];
        await pipe.ReadExactlyAsync(reply, stop).ConfigureAwait(false);
        if (reply[0] != Shutdown) throw new IOException("The monitor declined the maintenance request.");
    }

    public static async Task ListenAsync(Func<Task<bool>> approve, Action quit, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                using var pipe = new NamedPipeServerStream(PipeName, PipeDirection.InOut, 1,
                    PipeTransmissionMode.Byte, Options);
                await pipe.WaitForConnectionAsync(stop).ConfigureAwait(false);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
                timeout.CancelAfter(TimeSpan.FromSeconds(3));
                var command = new byte[1];
                await pipe.ReadExactlyAsync(command, timeout.Token).ConfigureAwait(false);
                var accepted = command[0] == Shutdown && await approve().WaitAsync(timeout.Token).ConfigureAwait(false);
                await pipe.WriteAsync(new byte[] { accepted ? Shutdown : (byte)0 }, timeout.Token).ConfigureAwait(false);
                if (accepted) { quit(); return; }
            }
            catch (OperationCanceledException) when (!stop.IsCancellationRequested) { }
            catch (IOException) { if (!stop.IsCancellationRequested) await Task.Delay(250, stop).ConfigureAwait(false); }
        }
    }

    private static bool WaitForExit(Mutex existing, TimeSpan timeout)
    {
        try { if (!existing.WaitOne(timeout)) return false; }
        catch (AbandonedMutexException) { }
        existing.ReleaseMutex();
        return true;
    }

    private static int GetSessionId()
    {
        using var process = Process.GetCurrentProcess();
        return process.SessionId;
    }
}
