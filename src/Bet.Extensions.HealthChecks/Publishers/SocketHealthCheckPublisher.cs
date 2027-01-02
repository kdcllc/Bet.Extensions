using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging;

namespace Bet.Extensions.HealthChecks.Publishers
{
    /// <summary>
    /// The health check publishers are run on a schedule and provide a convenient entry point.
    /// </summary>
    public class SocketHealthCheckPublisher : IHealthCheckPublisher, IDisposable
    {
        private readonly TcpListener _listener;
        private readonly ILogger<SocketHealthCheckPublisher> _logger;
        private readonly CancellationTokenSource _shutdown = new CancellationTokenSource();

        // guards _disposed so that starting or stopping the listener never interleaves with Dispose.
        private readonly object _sync = new object();
        private Task? _listenTask;
        private int _started;
        private bool _disposed;

        /// <summary>
        /// Initializes a new instance of the <see cref="SocketHealthCheckPublisher"/> class.
        /// </summary>
        /// <param name="port"></param>
        /// <param name="logger"></param>
        public SocketHealthCheckPublisher(int port, ILogger<SocketHealthCheckPublisher> logger)
        {
            _listener = new TcpListener(IPAddress.Any, port);

            _logger = logger ?? throw new System.ArgumentNullException(nameof(logger));
        }

        public Task PublishAsync(HealthReport report, CancellationToken cancellationToken)
        {
            Exception? failure = null;

            lock (_sync)
            {
                if (_disposed)
                {
                    return Task.CompletedTask;
                }

                try
                {
                    if (report.Status == HealthStatus.Healthy)
                    {
                        // start the listen loop exactly once; it lives until this publisher is disposed
                        // (host shutdown), never for the duration or token of a publish call.
                        if (Interlocked.CompareExchange(ref _started, 1, 0) == 0)
                        {
                            // read the token here: the CTS may be disposed by the time the task runs.
                            var token = _shutdown.Token;
                            _listenTask = Task.Run(() => ListenAsync(token));

                            // observe a fault even if it happens after Dispose stopped waiting.
                            _listenTask.ContinueWith(
                                t => _ = t.Exception,
                                CancellationToken.None,
                                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                                TaskScheduler.Default);
                        }
                    }
                    else
                    {
                        _listener.Stop();
                    }
                }
                catch (Exception ex)
                {
                    failure = ex;
                }
            }

            if (failure != null)
            {
                _logger.LogCritical("Something went wrong with the Socket connection: {message}", failure.Message);
            }

            return Task.CompletedTask;
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            lock (_sync)
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;

                try
                {
                    _shutdown.Cancel();
                }
                catch (AggregateException ex)
                {
                    _logger.LogDebug(ex, "[TcpSocket HealthCheck] cancellation callback failed during dispose.");
                }

                _listener.Stop();
            }

            // wait outside the lock: the listen task takes it before starting the listener.
            try
            {
                _listenTask?.Wait(TimeSpan.FromSeconds(2));
            }
            catch (AggregateException)
            {
                // listener loop already logged its own outcome.
            }

            _shutdown.Dispose();
            GC.SuppressFinalize(this);
        }

        private async Task<TcpClient> AcceptAsync(CancellationToken cancellationToken)
        {
#if NETSTANDARD2_0
            using var stopOnCancel = cancellationToken.Register(() => _listener.Stop());
#endif
            try
            {
#if NETSTANDARD2_0
                return await _listener.AcceptTcpClientAsync();
#else
                return await _listener.AcceptTcpClientAsync(cancellationToken);
#endif
            }
            catch (Exception ex) when (cancellationToken.IsCancellationRequested
                && (ex is InvalidOperationException || ex is SocketException))
            {
                // ObjectDisposedException derives from InvalidOperationException.
                throw new OperationCanceledException(cancellationToken);
            }
        }

        private async Task ListenAsync(CancellationToken cancellationToken)
        {
            try
            {
                lock (_sync)
                {
                    // Dispose cancels under this lock, so a stopped listener is never restarted.
                    cancellationToken.ThrowIfCancellationRequested();
                    _listener.Start();
                }

                _logger.LogInformation("Waiting for a connection...");

                // Continue listening.
                TcpClient? client = null;
                while ((client = await AcceptAsync(cancellationToken)) != null
                    && client.Connected)
                {
                    _logger.LogInformation("[TcpSocket HealthCheck] Client Connected...");

                    await ProcessAsync(client, cancellationToken);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                // normal host shutdown: not a failure.
                _logger.LogDebug("[TcpSocket HealthCheck] listener stopped: shutdown requested.");
                _listener.Stop();
                Interlocked.Exchange(ref _started, 0);
            }
            catch (Exception ex)
            {
                _logger.LogCritical("[TcpSocket HealthCheck] failed: {0}", ex);
                _listener.Stop();

                // reset count
                Interlocked.Exchange(ref _started, 0);
            }

            await Task.CompletedTask;
        }

        private async Task ProcessAsync(TcpClient client, CancellationToken cancellationToken)
        {
            var bytes = new byte[1024];
            int i;
            try
            {
                using var closeOnCancel = cancellationToken.Register(() => client.Close());
                using var stream = client.GetStream();
                while ((i = await stream.ReadAsync(bytes, 0, bytes.Length, cancellationToken)) != 0)
                {
                    // received.
                    var data = bytes.ConvertToString(0, i);
                    _logger.LogInformation("{threadId}: Data Received: {data}", Thread.CurrentThread.ManagedThreadId, data);

                    // send
                    var reply = data.ToBytes();
                    await stream.WriteAsync(reply, 0, reply.Length, cancellationToken);
                    _logger.LogInformation("{threadId}: Data Sent: {data}", Thread.CurrentThread.ManagedThreadId, data);
                }
            }
            catch (Exception ex) when (cancellationToken.IsCancellationRequested
                && (ex is OperationCanceledException || ex is ObjectDisposedException || ex is System.IO.IOException))
            {
                _logger.LogDebug("[TcpSocket HealthCheck] connection closed: shutdown requested.");
                client.Close();
                throw new OperationCanceledException(cancellationToken);
            }
            catch (Exception e)
            {
                _logger.LogError("ProcessAsync failed with : {message}", e.GetBaseException().Message);
                client.Close();
            }
        }
    }
}
