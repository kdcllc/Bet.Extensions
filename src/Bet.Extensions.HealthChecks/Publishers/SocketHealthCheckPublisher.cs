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
        private Task? _listenTask;
        private int _started;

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

        public async Task PublishAsync(HealthReport report, CancellationToken cancellationToken)
        {
            try
            {
                if (report.Status == HealthStatus.Healthy)
                {
                    if (_started == 0)
                    {
                        // the listener lives until this publisher is disposed (host shutdown),
                        // not for the duration of this publish call.
                        _listenTask = ListenAsync(_shutdown.Token);

                        var perPublishCancelled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                        using (cancellationToken.Register(() => perPublishCancelled.TrySetResult(true)))
                        {
                            await Task.WhenAny(_listenTask, perPublishCancelled.Task);
                        }
                    }
                }
                else
                {
                    _listener.Stop();
                }
            }
            catch (Exception ex)
            {
                _logger.LogCritical("Something went wrong with the Socket connection: {message}", ex.Message);
            }

            cancellationToken.ThrowIfCancellationRequested();

            await Task.CompletedTask;
        }

        /// <inheritdoc/>
        public void Dispose()
        {
            _shutdown.Cancel();
            _shutdown.Dispose();
            _listener.Stop();
            GC.SuppressFinalize(this);
        }

        private async Task<TcpClient> AcceptAsync(CancellationToken cancellationToken)
        {
#if NETSTANDARD2_0
            using (cancellationToken.Register(() => _listener.Stop()))
            {
                try
                {
                    return await _listener.AcceptTcpClientAsync();
                }
                catch (Exception ex) when (cancellationToken.IsCancellationRequested
                    && (ex is ObjectDisposedException || ex is SocketException))
                {
                    throw new OperationCanceledException(cancellationToken);
                }
            }
#else
            return await _listener.AcceptTcpClientAsync(cancellationToken);
#endif
        }

        private async Task ListenAsync(CancellationToken cancellationToken)
        {
            try
            {
                Interlocked.Increment(ref _started);

                _listener.Start();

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
                Interlocked.Decrement(ref _started);
            }
            catch (Exception ex)
            {
                _logger.LogCritical("[TcpSocket HealthCheck] failed: {0}", ex);
                _listener.Stop();

                // reset count
                Interlocked.Decrement(ref _started);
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
