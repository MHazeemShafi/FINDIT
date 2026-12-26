using System.IO;
using System.IO.Pipes;
using System.Security.Principal;
using FindIt.Core.Logging;

namespace FindIt.Windows;

public sealed class SingleInstanceManager : IDisposable
{
    private readonly Mutex _mutex;
    private readonly string _pipeName;
    private readonly IAppLogger _logger;
    private readonly CancellationTokenSource _cts = new();

    public bool IsPrimaryInstance { get; }
    public event Action<string>? CommandReceived;

    public SingleInstanceManager(IAppLogger logger)
    {
        _logger = logger;
        string userSid = WindowsIdentity.GetCurrent().User?.Value ?? "DefaultUser";
        string mutexName = $@"Local\FindIt_SingleInstance_{userSid}";
        _pipeName = $"FindIt_IPC_{userSid}";

        _mutex = new Mutex(initiallyOwned: true, mutexName, out bool createdNew);
        IsPrimaryInstance = createdNew;
    }

    public void StartListening()
    {
        if (!IsPrimaryInstance) return;

        _ = Task.Run(async () =>
        {
            while (!_cts.IsCancellationRequested)
            {
                try
                {
                    using var server = new NamedPipeServerStream(
                        _pipeName,
                        PipeDirection.In,
                        1,
                        PipeTransmissionMode.Message,
                        PipeOptions.Asynchronous);

                    await server.WaitForConnectionAsync(_cts.Token);
                    using var reader = new StreamReader(server);
                    string? cmd = await reader.ReadLineAsync(_cts.Token);
                    if (!string.IsNullOrWhiteSpace(cmd))
                    {
                        CommandReceived?.Invoke(cmd.Trim());
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.Warn("SingleInstance", $"IPC listener error: {ex.Message}");
                    await Task.Delay(250, _cts.Token);
                }
            }
        }, _cts.Token);
    }

    public void SignalPrimaryInstance(string command)
    {
        try
        {
            using var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.Out);
            client.Connect(1500);
            using var writer = new StreamWriter(client) { AutoFlush = true };
            writer.WriteLine(command);
        }
        catch (Exception ex)
        {
            _logger.Warn("SingleInstance", $"Failed to signal primary instance: {ex.Message}");
        }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _cts.Dispose();
        if (IsPrimaryInstance)
        {
            try { _mutex.ReleaseMutex(); } catch { /* ignore */ }
        }
        _mutex.Dispose();
    }
}
