using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using Bet.Extensions.Hosting.Hosted;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

using Moq;

using Xunit;

namespace Bet.Extensions.UnitTest.Hosting
{
    public class TimedHostedServiceTests
    {
        [Fact]
        public void Options_Should_Have_Defaults()
        {
            var o = new TimedHostedServiceOptions();

            Assert.Equal(FailMode.LogAndRetry, o.FailMode);
            Assert.NotNull(o.TaskToExecuteAsync);
        }

        [Fact]
        public void Exception_Ctors_Should_Preserve_Message_And_Inner()
        {
            var inner = new InvalidOperationException("i");

            Assert.Equal("m", new TimedHostedException("m").Message);
            Assert.Same(inner, new TimedHostedException("m", inner).InnerException);
            Assert.NotNull(new TimedHostedException().Message);
        }

        [Fact]
        public void Ctor_Should_Throw_On_Null_Arguments()
        {
            var sp = new ServiceCollection().BuildServiceProvider();
            var o = new TimedHostedServiceOptions();
            var hooks = Array.Empty<ITimedHostedLifeCycleHook>();
            var log = NullLogger<TimedHostedService>.Instance;

            Assert.Equal("options", Assert.Throws<ArgumentNullException>(() => new TimedHostedService(sp, null!, hooks, log)).ParamName);
            Assert.Equal("logger", Assert.Throws<ArgumentNullException>(() => new TimedHostedService(sp, o, hooks, null!)).ParamName);
            Assert.Equal("lifeCycleHooks", Assert.Throws<ArgumentNullException>(() => new TimedHostedService(sp, o, null!, log)).ParamName);
            Assert.Equal("serviceProvider", Assert.Throws<ArgumentNullException>(() => new TimedHostedService(null!, o, hooks, log)).ParamName);
        }

        [Fact]
        public async Task ExecuteOnceAsync_Should_Run_Task_In_Scope()
        {
            var ran = 0;
            var options = new TimedHostedServiceOptions
            {
                TaskToExecuteAsync = (o, sp, t) =>
                {
                    ran++;
                    return Task.CompletedTask;
                },
            };
            using var svc = Create(options);

            await svc.ExecuteOnceAsync(CancellationToken.None);

            Assert.Equal(1, ran);
        }

        [Fact]
        public async Task ExecuteOnceAsync_Should_Notify_Hooks_And_Rethrow()
        {
            var hook = new Mock<ITimedHostedLifeCycleHook>();
            var boom = new InvalidOperationException("boom");
            var options = new TimedHostedServiceOptions { TaskToExecuteAsync = (o, sp, t) => throw boom };
            using var svc = Create(options, hook.Object);

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => svc.ExecuteOnceAsync(CancellationToken.None));

            Assert.Same(boom, ex);
            hook.Verify(h => h.OnExceptionAsync(boom, It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task ExecuteOnceAsync_Should_Skip_When_Already_Running()
        {
            var gate = new TaskCompletionSource<bool>();
            var started = new TaskCompletionSource<bool>();
            var ran = 0;
            var options = new TimedHostedServiceOptions
            {
                TaskToExecuteAsync = async (o, sp, t) =>
                {
                    Interlocked.Increment(ref ran);
                    started.TrySetResult(true);
                    await gate.Task;
                },
            };
            using var svc = Create(options);

            var first = svc.ExecuteOnceAsync(CancellationToken.None);
            await started.Task;
            await svc.ExecuteOnceAsync(CancellationToken.None);
            gate.SetResult(true);
            await first;

            Assert.Equal(1, ran);
        }

        [Fact]
        public async Task ExecuteAsync_Should_Call_Success_Hook()
        {
            var hook = new Mock<ITimedHostedLifeCycleHook>();
            using var svc = Create(new TimedHostedServiceOptions(), hook.Object);

            await svc.ExecuteAsync(CancellationToken.None);

            hook.Verify(h => h.OnRunOnceSucceededAsync(It.IsAny<CancellationToken>()), Times.Once);
            hook.Verify(h => h.OnExceptionAsync(It.IsAny<Exception>(), It.IsAny<CancellationToken>()), Times.Never);
        }

        [Theory]
        [InlineData(FailMode.LogAndContinue)]
        [InlineData(FailMode.LogAndRetry)]
        [InlineData(FailMode.Unhandled)]
        public async Task ExecuteAsync_Should_Swallow_Failure_And_Skip_Success_Hook(FailMode mode)
        {
            var hook = new Mock<ITimedHostedLifeCycleHook>();
            var options = new TimedHostedServiceOptions
            {
                FailMode = mode,
                RetryInterval = TimeSpan.FromMilliseconds(50),
                TaskToExecuteAsync = (o, sp, t) => throw new TimedHostedException("fail"),
            };
            using var svc = Create(options, hook.Object);

            await svc.ExecuteAsync(CancellationToken.None);

            hook.Verify(h => h.OnExceptionAsync(It.IsAny<TimedHostedException>(), It.IsAny<CancellationToken>()), Times.Once);
            hook.Verify(h => h.OnRunOnceSucceededAsync(It.IsAny<CancellationToken>()), Times.Never);
        }

        [Fact]
        public async Task StartAsync_Should_Call_Hook_And_Run_Task_Immediately_Then_Stop()
        {
            var hook = new Mock<ITimedHostedLifeCycleHook>();
            var ran = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var options = new TimedHostedServiceOptions
            {
                Interval = Timeout.InfiniteTimeSpan,
                TaskToExecuteAsync = (o, sp, t) =>
                {
                    ran.TrySetResult(true);
                    return Task.CompletedTask;
                },
            };
            using var svc = Create(options, hook.Object);

            await svc.StartAsync(CancellationToken.None);
            var done = await Task.WhenAny(ran.Task, Task.Delay(TimeSpan.FromSeconds(5)));
            await svc.StopAsync(CancellationToken.None);

            Assert.Same(ran.Task, done);
            hook.Verify(h => h.OnStartAsync(It.IsAny<CancellationToken>()), Times.Once);
            hook.Verify(h => h.OnStopAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public async Task StartAsync_Should_Throw_When_Already_Cancelled()
        {
            using var svc = Create(new TimedHostedServiceOptions());
            using var cts = new CancellationTokenSource();
            cts.Cancel();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => svc.StartAsync(cts.Token));
        }

        [Fact]
        public async Task StopAsync_Without_Start_Should_Call_Hooks()
        {
            var hook = new Mock<ITimedHostedLifeCycleHook>();
            using var svc = Create(new TimedHostedServiceOptions(), hook.Object);

            await svc.StopAsync(CancellationToken.None);

            hook.Verify(h => h.OnStopAsync(It.IsAny<CancellationToken>()), Times.Once);
        }

        [Fact]
        public void AddTimedHostedService_Should_Register_Singleton_Hosted_Service_With_Options()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
            services.AddSingleton<IEnumerable<ITimedHostedLifeCycleHook>>(Array.Empty<ITimedHostedLifeCycleHook>());

            services.AddTimedHostedService("svc", o => o.Interval = TimeSpan.FromMinutes(3));
            using var sp = services.BuildServiceProvider();

            var svc = Assert.Single(sp.GetServices<IHostedService>());
            Assert.IsType<TimedHostedService>(svc);
            Assert.Same(svc, sp.GetServices<IHostedService>().Single());
        }

        [Fact]
        public void AddTimedHostedService_Null_Name_Should_Be_Handled()
        {
            var services = new ServiceCollection();

            var result = services.AddTimedHostedService(null, o => { });

            Assert.Same(services, result);
            Assert.Contains(services, d => d.ServiceType == typeof(IHostedService) && d.Lifetime == ServiceLifetime.Singleton);
        }

        private static TimedHostedService Create(
            TimedHostedServiceOptions options,
            params ITimedHostedLifeCycleHook[] hooks)
            => new TimedHostedService(
                new ServiceCollection().BuildServiceProvider(),
                options,
                hooks,
                NullLogger<TimedHostedService>.Instance);
    }
}
