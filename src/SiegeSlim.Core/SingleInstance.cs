namespace SiegeSlim.Core;

/// <summary>One running SiegeMaster. A second launch asks the first window to come forward and then exits.</summary>
public sealed class SingleInstance : IDisposable
{
    public const string MutexName = "Local\\SiegeMaster.SingleInstance";
    public const string PipeName = "SiegeMaster.SingleInstance";

    readonly Mutex _mutex;
    readonly FileStream _file;
    readonly CancellationTokenSource _stop = new();
    readonly Task? _listen;
    readonly string _pipe;

    SingleInstance(Mutex mutex, FileStream file, bool listen, string pipe)
    {
        _mutex = mutex;
        _file = file;
        _pipe = pipe;
        if (listen) _listen = Task.Run(ListenAsync);
    }

    public static bool TryAcquire(out SingleInstance? instance, string mutexName = MutexName, bool listen = true, string pipeName = PipeName)
    {
        var mutex = new Mutex(false, mutexName);
        var owned = false;
        try { owned = mutex.WaitOne(0); }
        catch (AbandonedMutexException) { owned = true; }
        FileStream? file = null;
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), "SiegeMaster");
            Directory.CreateDirectory(dir);
            file = new FileStream(Path.Combine(dir, mutexName.Replace('\\', '_') + ".lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            owned = false;
        }
        if (!owned)
        {
            file?.Dispose();
            mutex.Dispose();
            instance = null;
            return false;
        }
        instance = new SingleInstance(mutex, file!, listen, pipeName);
        return true;
    }

    public static void SignalExisting(string pipeName = PipeName)
    {
        try
        {
            using var client = new System.IO.Pipes.NamedPipeClientStream(".", pipeName, System.IO.Pipes.PipeDirection.Out);
            client.Connect(400);
            using var writer = new StreamWriter(client) { AutoFlush = true };
            writer.WriteLine("focus");
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
        {
            // The first window may still be starting. The second launch still exits.
        }
    }

    public event Action? FocusRequested;

    async Task ListenAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                using var server = new System.IO.Pipes.NamedPipeServerStream(_pipe, System.IO.Pipes.PipeDirection.In, 1, System.IO.Pipes.PipeTransmissionMode.Byte, System.IO.Pipes.PipeOptions.Asynchronous);
                await server.WaitForConnectionAsync(_stop.Token).ConfigureAwait(false);
                using var reader = new StreamReader(server);
                var line = await reader.ReadLineAsync(_stop.Token).ConfigureAwait(false);
                if (string.Equals(line, "focus", StringComparison.OrdinalIgnoreCase))
                    FocusRequested?.Invoke();
            }
            catch (OperationCanceledException) { return; }
            catch (IOException) { /* a dropped ping is ignored */ }
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        try { _listen?.Wait(200); } catch (AggregateException) { /* shutting down */ }
        try { _mutex.ReleaseMutex(); } catch (ApplicationException) { /* not owned */ }
        _mutex.Dispose();
        _file.Dispose();
        _stop.Dispose();
    }
}
