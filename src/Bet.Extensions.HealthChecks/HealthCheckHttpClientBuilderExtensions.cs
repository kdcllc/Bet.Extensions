using System;

using Bet.Extensions.HealthChecks;

using Polly;

#if NET10_0_OR_GREATER
using Microsoft.Extensions.Http.Resilience;
#endif

namespace Microsoft.Extensions.DependencyInjection
{
    public static class HealthCheckHttpClientBuilderExtensions
    {
        /// <summary>
        /// Adds retry and timeout resilience to a health check <see cref="IHttpClientBuilder"/>.
        /// Uses Microsoft.Extensions.Http.Resilience on net10.0 and a Polly.Core v8 handler on netstandard2.0.
        /// </summary>
        /// <param name="builder">The http client builder.</param>
        /// <param name="retryCount">The number of retries.</param>
        /// <param name="attemptTimeout">The timeout of a single attempt.</param>
        /// <returns>The same <paramref name="builder"/>.</returns>
        public static IHttpClientBuilder AddHealthCheckResilience(
            this IHttpClientBuilder builder,
            int retryCount = 2,
            TimeSpan? attemptTimeout = null)
        {
            if (builder == null)
            {
                throw new ArgumentNullException(nameof(builder));
            }

#if NET10_0_OR_GREATER
            var timeout = attemptTimeout ?? TimeSpan.FromSeconds(10);
            builder.AddResilienceHandler("healthcheck-resilience", pipeline =>
            {
                if (retryCount > 0)
                {
                    pipeline.AddRetry(new HttpRetryStrategyOptions { MaxRetryAttempts = retryCount });
                }

                pipeline.AddTimeout(timeout);
            });

            return builder;
#else
            return builder.AddHttpMessageHandler(() => new HealthCheckResilienceHandler(retryCount, attemptTimeout: attemptTimeout));
#endif
        }
    }
}
