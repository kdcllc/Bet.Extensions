using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

using Polly;
using Polly.Retry;
using Polly.Timeout;

namespace Bet.Extensions.HealthChecks
{
    /// <summary>
    /// A <see cref="DelegatingHandler"/> that applies a Polly.Core v8 retry and timeout pipeline to health check HTTP calls.
    /// </summary>
    public sealed class HealthCheckResilienceHandler : DelegatingHandler
    {
        private readonly ResiliencePipeline<HttpResponseMessage> _pipeline;

        public HealthCheckResilienceHandler(int retryCount = 2, TimeSpan? delay = null, TimeSpan? attemptTimeout = null)
        {
            if (retryCount < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(retryCount));
            }

            var builder = new ResiliencePipelineBuilder<HttpResponseMessage>();

            if (retryCount > 0)
            {
                builder.AddRetry(new RetryStrategyOptions<HttpResponseMessage>
                {
                    MaxRetryAttempts = retryCount,
                    Delay = delay ?? TimeSpan.FromMilliseconds(200),
                    BackoffType = DelayBackoffType.Exponential,
                    ShouldHandle = new PredicateBuilder<HttpResponseMessage>()
                        .Handle<HttpRequestException>()
                        .Handle<TimeoutRejectedException>()
                        .HandleResult(r => (int)r.StatusCode >= 500 || r.StatusCode == System.Net.HttpStatusCode.RequestTimeout || (int)r.StatusCode == 429),
                });
            }

            builder.AddTimeout(attemptTimeout ?? TimeSpan.FromSeconds(10));

            _pipeline = builder.Build();
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request == null)
            {
                throw new ArgumentNullException(nameof(request));
            }

            return await _pipeline.ExecuteAsync(
                static async (state, ct) => await state.Handler.SendInternalAsync(state.Request, ct).ConfigureAwait(false),
                (Handler: this, Request: request),
                cancellationToken).ConfigureAwait(false);
        }

        private Task<HttpResponseMessage> SendInternalAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => base.SendAsync(request, cancellationToken);
    }
}
