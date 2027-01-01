using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace CleanerMate.Core
{
    /// <summary>
    /// Enforces single-instance execution via a named Mutex ("Local\CleanerMate_SingleInstance_Mutex")
    /// and hosts an asynchronous NamedPipeServerStream ("CleanerMate_Activate_Pipe") so secondary
    /// launches cleanly forward an "ACTIVATE" signal to bring the existing window to the foreground.
    /// </summary>
    public sealed class SingleInstanceManager : IDisposable
    {
        public const string DefaultMutexName = @"Local\CleanerMate_SingleInstance_Mutex";
        public const string DefaultPipeName = "CleanerMate_Activate_Pipe";
        public const string ActivateCommand = "ACTIVATE";

        private readonly string _mutexName;
        private readonly string _pipeName;
        private Mutex? _mutex;
        private bool _ownsMutex;
        private CancellationTokenSource? _pipeCts;
        private Task? _pipeServerTask;
        private bool _disposed;

        public SingleInstanceManager(
            string mutexName = DefaultMutexName,
            string pipeName = DefaultPipeName)
        {
            _mutexName = string.IsNullOrWhiteSpace(mutexName) ? DefaultMutexName : mutexName;
            _pipeName = string.IsNullOrWhiteSpace(pipeName) ? DefaultPipeName : pipeName;
        }

        public bool IsPrimaryInstance => _ownsMutex;

        public event EventHandler? ActivationRequested;

        public bool TryAcquire(bool waitBriefly = false)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (_ownsMutex)
            {
                return true;
            }

            _mutex = new Mutex(initiallyOwned: true, _mutexName, out bool createdNew);
            if (createdNew)
            {
                _ownsMutex = true;
                return true;
            }

            if (!waitBriefly)
            {
                _mutex.Dispose();
                _mutex = null;
                return false;
            }

            try
            {
                bool acquired = _mutex.WaitOne(TimeSpan.FromSeconds(5));
                if (acquired)
                {
                    _ownsMutex = true;
                    return true;
                }
            }
            catch (AbandonedMutexException)
            {
                _ownsMutex = true;
                return true;
            }

            _mutex.Dispose();
            _mutex = null;
            return false;
        }

        public void StartActivationPipeServer()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (_pipeServerTask != null)
            {
                return;
            }

            _pipeCts = new CancellationTokenSource();
            CancellationToken token = _pipeCts.Token;
            _pipeServerTask = Task.Run(() => RunPipeLoopAsync(token), token);
        }

        public static bool TrySignalExistingInstance(string pipeName = DefaultPipeName, int timeoutMs = 900)
        {
            try
            {
                using NamedPipeClientStream client = new NamedPipeClientStream(
                    serverName: ".",
                    pipeName: string.IsNullOrWhiteSpace(pipeName) ? DefaultPipeName : pipeName,
                    direction: PipeDirection.Out,
                    options: PipeOptions.Asynchronous);

                client.Connect(Math.Clamp(timeoutMs, 100, 5000));

                byte[] payload = Encoding.UTF8.GetBytes(ActivateCommand + "\n");
                client.Write(payload, 0, payload.Length);
                client.Flush();
                return true;
            }
            catch
            {
                return false;
            }
        }

        private async Task RunPipeLoopAsync(CancellationToken cancellationToken)
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                try
                {
                    using NamedPipeServerStream server = new NamedPipeServerStream(
                        _pipeName,
                        PipeDirection.In,
                        maxNumberOfServerInstances: 4,
                        PipeTransmissionMode.Byte,
                        PipeOptions.Asynchronous);

                    await server.WaitForConnectionAsync(cancellationToken).ConfigureAwait(false);

                    using StreamReader reader = new StreamReader(server, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 256, leaveOpen: true);
                    string? command = await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false);

                    if (!string.IsNullOrWhiteSpace(command) &&
                        string.Equals(command.Trim(), ActivateCommand, StringComparison.OrdinalIgnoreCase))
                    {
                        ActivationRequested?.Invoke(this, EventArgs.Empty);
                    }
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch
                {
                    // Recover cleanly from malformed pipe client disconnects.
                    try
                    {
                        await Task.Delay(75, cancellationToken).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;

            if (_pipeCts != null)
            {
                try
                {
                    _pipeCts.Cancel();
                    _pipeServerTask?.Wait(TimeSpan.FromMilliseconds(400));
                }
                catch
                {
                    // Ignore cancellation completion race.
                }
                finally
                {
                    _pipeCts.Dispose();
                    _pipeCts = null;
                    _pipeServerTask = null;
                }
            }

            if (_mutex != null)
            {
                if (_ownsMutex)
                {
                    try
                    {
                        _mutex.ReleaseMutex();
                    }
                    catch
                    {
                        // Ignore if called from a different thread during process teardown.
                    }
                    _ownsMutex = false;
                }

                _mutex.Dispose();
                _mutex = null;
            }
        }
    }
}
