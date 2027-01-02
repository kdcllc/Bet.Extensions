using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using Bet.Extensions.HealthChecks.Publishers;
using Bet.Extensions.Testing.Logging;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

using Xunit;

namespace Bet.Extensions.UnitTest.HealthChecks
{
    public class HealthCheckPublishersTests
    {
        private readonly ITestOutputHelper _output;

        public HealthCheckPublishersTests(ITestOutputHelper output)
        {
            _output = output ?? throw new ArgumentNullException(nameof(output));
        }

        [Fact]
        public async Task SocketHealthPublisher_Cancellation_At_Shutdown_Logs_No_Error()
        {
            var logger = new ListLogger<SocketHealthCheckPublisher>();
            var publisher = new SocketHealthCheckPublisher(0, logger);
            var report = new HealthReport(new Dictionary<string, HealthReportEntry>(), HealthStatus.Healthy, TimeSpan.Zero);

            var publish = publisher.PublishAsync(report, CancellationToken.None);
            await Task.Delay(300);

            publisher.Dispose(); // host shutdown
            await publish.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.DoesNotContain(logger.Levels, l => l >= LogLevel.Error);
            Assert.Contains(logger.Levels, l => l == LogLevel.Debug);
        }

        [Fact]
        public async Task SocketHealthPublisher_PerPublish_Timeout_Leaves_Listener_Up_And_Logs_No_Error()
        {
            var logger = new ListLogger<SocketHealthCheckPublisher>();
            using var publisher = new SocketHealthCheckPublisher(0, logger);
            var report = new HealthReport(new Dictionary<string, HealthReportEntry>(), HealthStatus.Healthy, TimeSpan.Zero);

            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));
            await publisher.PublishAsync(report, cts.Token); // completes without throwing
            await Task.Delay(300); // per-publish token is now cancelled

            Assert.DoesNotContain(logger.Levels, l => l >= LogLevel.Error);
            Assert.DoesNotContain(logger.Levels, l => l == LogLevel.Debug); // listener not stopped
        }

        [Fact]
        public void SocketHealthPublisher_Dispose_Is_Idempotent() // characterization
        {
            var publisher = new SocketHealthCheckPublisher(0, new ListLogger<SocketHealthCheckPublisher>());
            publisher.Dispose();
            publisher.Dispose();
        }

        // characterization
        [Fact]
        public async Task SocketHealthPublisher_Publish_After_Dispose_Does_Not_Start_Listener()
        {
            var logger = new ListLogger<SocketHealthCheckPublisher>();
            var publisher = new SocketHealthCheckPublisher(0, logger);
            var report = new HealthReport(new Dictionary<string, HealthReportEntry>(), HealthStatus.Healthy, TimeSpan.Zero);
            publisher.Dispose();

            await publisher.PublishAsync(report, CancellationToken.None);
            await Task.Delay(100); // a wrongly started listener would have logged by now

            Assert.Empty(logger.Levels); // neither Critical nor "Waiting for a connection"
        }

        // characterization: the race may pass by chance without the lock.
        [Fact]
        public async Task SocketHealthPublisher_Concurrent_Publish_And_Dispose_Leaves_No_Listener()
        {
            var report = new HealthReport(new Dictionary<string, HealthReportEntry>(), HealthStatus.Healthy, TimeSpan.Zero);
            var unobserved = new ConcurrentQueue<string>();
            EventHandler<UnobservedTaskExceptionEventArgs> handler = (_, e) =>
            {
                // the event is process wide: keep only faults from the publisher or its listener.
                var text = e.Exception.ToString();
                if (text.Contains("SocketHealthCheckPublisher") || text.Contains("TcpListener"))
                {
                    unobserved.Enqueue(text);
                }
            };
            TaskScheduler.UnobservedTaskException += handler;
            try
            {
                for (var i = 0; i < 50; i++)
                {
                    var port = GetFreePort();
                    var logger = new ListLogger<SocketHealthCheckPublisher>();
                    var publisher = new SocketHealthCheckPublisher(port, logger);

                    await Task.WhenAll(
                        Task.Run(() => publisher.PublishAsync(report, CancellationToken.None)),
                        Task.Run(() => publisher.Dispose()));

                    using var client = new TcpClient();
                    await Assert.ThrowsAnyAsync<SocketException>(() => client.ConnectAsync(IPAddress.Loopback, port));
                    Assert.DoesNotContain(logger.Levels, l => l >= LogLevel.Error);
                }

                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();

                Assert.Empty(unobserved);
            }
            finally
            {
                TaskScheduler.UnobservedTaskException -= handler;
            }
        }

        [Fact]
        public async Task SocketHealthPublisher_Through_HostedService_Logs_No_Error()
        {
            var provider = new ListLoggerProvider();
            var host = new HostBuilder()
                .ConfigureLogging(b => b.ClearProviders().AddProvider(provider).SetMinimumLevel(LogLevel.Trace))
                .ConfigureServices(services =>
                {
                    services.AddHealthChecks().AddCheck("ok", () => HealthCheckResult.Healthy()).AddSocketListener(0);
                    services.Configure<HealthCheckPublisherOptions>(o =>
                    {
                        o.Delay = TimeSpan.Zero;
                        o.Period = TimeSpan.FromSeconds(1);
                        o.Timeout = TimeSpan.FromSeconds(5);
                    });
                })
                .Build();

            await host.StartAsync();
            await Task.Delay(2500); // ~2 publish periods
            await host.StopAsync();
            host.Dispose();

            Assert.Contains(provider.Entries, e => e.Level == LogLevel.Information);
            var errors = provider.Entries.Where(e => e.Level >= LogLevel.Error).Select(e => $"[{e.Category}] {e.Message}").ToArray();
            Assert.True(errors.Length == 0, "Unexpected Error entries: " + string.Join(" | ", errors));
        }

        [Fact]
        public async Task SocketHealthPublisher_Should_Start_TcpListener()
        {
#pragma warning disable CA2000 // Dispose objects before losing scope
            var logFactory = TestLoggerBuilder.Create(builder =>
            {
                builder.AddConsole();
                builder.AddDebug();
                builder.AddXunit(_output, LogLevel.Debug);
            });
#pragma warning restore CA2000 // Dispose objects before losing scope

            var port = GetFreePort();

            var publishers = new List<IHealthCheckPublisher>
            {
                new SocketHealthCheckPublisher(port, logFactory.CreateLogger<SocketHealthCheckPublisher>())
            };

            var services = CreateService(publishers.ToArray(), _output);

            var healthService = services.GetRequiredService<HealthCheckService>();

            var report = await healthService.CheckHealthAsync();

            var publisher = services.GetServices<IHealthCheckPublisher>().OfType<SocketHealthCheckPublisher>().Single();

            var response = string.Empty;
            Exception clientError = null;

            var clientThread = new Thread(() =>
            {
                _output.WriteLine("client-started");

                try
                {
                    response = TcpClientResponse(port, "ping");
                }
                catch (Exception ex)
                {
                    // never throw on a background thread; asserted on the test thread.
                    clientError = ex;
                }

                _output.WriteLine("client-stopped");
            });

            try
            {
                clientThread.Start();

                _output.WriteLine("server-started");
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await Task.Factory.StartNew(async () => await publisher.PublishAsync(report, cts.Token), cts.Token, TaskCreationOptions.None, TaskScheduler.Default);

                clientThread.Join(TimeSpan.FromSeconds(15));

                Assert.Null(clientError);
                Assert.Equal("ping", response);
                Assert.Equal(HealthStatus.Healthy, report.Status);
            }
            finally
            {
                _output.WriteLine("server-stopped");
            }
        }

        [Fact]
        public async Task SocketHealthPublisher_Should_Execute()
        {
            var loggerHelper = new XunitTestOutputHelper();

            var port = GetFreePort();

            var host = new HostBuilder()
                .ConfigureLogging(loggerBuilder =>
                {
                    loggerBuilder.AddXunit(_output, LogLevel.Debug);
                    loggerBuilder.AddXunit(loggerHelper, LogLevel.Debug);
                })
                .ConfigureServices(services =>
                {
                    services.Configure<HealthCheckPublisherOptions>(options =>
                    {
                        options.Delay = TimeSpan.FromSeconds(1);
                        options.Period = TimeSpan.FromSeconds(2);
                        options.Timeout = TimeSpan.FromSeconds(2);
                    });

                    services.AddHealthChecks()
                            .AddCheck("Healthy_Check_One", () => HealthCheckResult.Healthy())
                            .AddCheck("Healthy_Check_Two", () => HealthCheckResult.Healthy())
                            .AddSocketListener(port)
                            .AddLoggerPublisher();
                }).Build();

            await host.StartAsync();

            await Task.Delay(TimeSpan.FromSeconds(1));

            var response1 = TcpClientResponse(port, "ping");
            Assert.Equal("ping", response1);

            var response2 = TcpClientResponse(port, "ping2");
            Assert.Equal("ping2", response2);

            await Task.Delay(TimeSpan.FromSeconds(4));

            await host.StopAsync();
        }

        [Fact]
        public async Task LoggingHealthCheckPublisher_Should_Execute()
        {
            var loggerHelper = new XunitTestOutputHelper();

            var host = new HostBuilder()
                .ConfigureLogging(loggerBuilder =>
                {
                    loggerBuilder.AddXunit(_output, LogLevel.Debug);
                    loggerBuilder.AddXunit(loggerHelper, LogLevel.Debug);
                })
                .ConfigureServices(services =>
                {
                    services.Configure<HealthCheckPublisherOptions>(options =>
                    {
                        options.Delay = TimeSpan.FromSeconds(1);
                        options.Period = TimeSpan.FromSeconds(1);
                        options.Timeout = TimeSpan.FromSeconds(1);
                    });

                    services.AddHealthChecks()
                            .AddCheck("Degraded_Check", () => HealthCheckResult.Degraded())
                            .AddCheck("Unhealthy_Check", () => HealthCheckResult.Unhealthy())
                            .AddLoggerPublisher();
                }).Build();

            await host.StartAsync();

            await Task.Delay(TimeSpan.FromSeconds(2));

            Assert.Contains("Degraded_Check", loggerHelper.Output);
            Assert.Contains("Unhealthy_Check", loggerHelper.Output);

            await host.StopAsync();
        }

        private static int GetFreePort()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                return ((IPEndPoint)listener.LocalEndpoint).Port;
            }
            finally
            {
                listener.Stop();
            }
        }

        private string TcpClientResponse(int port, string message)
        {
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (true)
            {
                try
                {
                    using var client = new TcpClient();
                    client.Connect(IPAddress.Loopback, port);
                    using var stream = client.GetStream();
                    var data = message.ToBytes();
                    stream.Write(data, 0, data.Length);
                    data = new byte[256];

                    var bytes = stream.Read(data, 0, data.Length);
                    return data.ConvertToString(0, bytes);
                }
                catch (Exception ex) when (ex is SocketException || ex is System.IO.IOException)
                {
                    _output.WriteLine(ex.Message);
                    if (DateTime.UtcNow >= deadline)
                    {
                        throw;
                    }

                    Thread.Sleep(200);
                }
            }
        }

        private ServiceProvider CreateService(
            IHealthCheckPublisher[] publishers,
            ITestOutputHelper outputHelper,
            Action<HealthCheckPublisherOptions> configure = null)
        {
            var serviceCollection = new ServiceCollection();
            serviceCollection.AddOptions();

            serviceCollection.AddLogging();

            serviceCollection.AddHealthChecks()
                .AddCheck("one", () => HealthCheckResult.Healthy())
                .AddCheck("two", () => HealthCheckResult.Healthy());

            serviceCollection.Configure<HealthCheckPublisherOptions>(options =>
            {
                options.Delay = TimeSpan.FromMilliseconds(1);
                options.Period = TimeSpan.FromMilliseconds(1);
                options.Timeout = TimeSpan.FromMilliseconds(1);
            });

            if (publishers != null)
            {
                for (var i = 0; i < publishers.Length; i++)
                {
                    serviceCollection.AddSingleton<IHealthCheckPublisher>(publishers[i]);
                }
            }

            if (configure != null)
            {
                serviceCollection.Configure(configure);
            }

#pragma warning disable CA2000 // Dispose objects before losing scope
            var logFactory = TestLoggerBuilder.Create(builder =>
            {
                builder.AddConsole();
                builder.AddDebug();
                builder.AddXunit(outputHelper, LogLevel.Debug);
            });
#pragma warning restore CA2000 // Dispose objects before losing scope

            serviceCollection.AddSingleton<ILoggerFactory>(logFactory);

            return serviceCollection.BuildServiceProvider();
        }

        private sealed class ListLoggerProvider : ILoggerProvider
        {
            private readonly List<(LogLevel Level, string Category, string Message)> _entries = new ();

            public IReadOnlyList<(LogLevel Level, string Category, string Message)> Entries
            {
                get
                {
                    lock (_entries)
                    {
                        return _entries.ToArray();
                    }
                }
            }

            public ILogger CreateLogger(string categoryName) => new Sink(_entries, categoryName);

            public void Dispose()
            {
            }

            private sealed class Sink : ILogger
            {
                private readonly List<(LogLevel Level, string Category, string Message)> _list;
                private readonly string _category;

                public Sink(List<(LogLevel Level, string Category, string Message)> list, string category)
                {
                    _list = list;
                    _category = category;
                }

                public IDisposable? BeginScope<TState>(TState state)
                    where TState : notnull => null;

                public bool IsEnabled(LogLevel logLevel) => true;

                public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                {
                    var message = formatter(state, exception) + (exception is null ? string.Empty : " " + exception.GetType().Name);
                    lock (_list)
                    {
                        _list.Add((logLevel, _category, message));
                    }
                }
            }
        }

        private sealed class ListLogger<T> : ILogger<T>
        {
            private readonly List<LogLevel> _levels = new ();

            public IReadOnlyList<LogLevel> Levels
            {
                get
                {
                    lock (_levels)
                    {
                        return _levels.ToArray();
                    }
                }
            }

            public IDisposable? BeginScope<TState>(TState state)
                where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                lock (_levels)
                {
                    _levels.Add(logLevel);
                }
            }
        }
    }
}
