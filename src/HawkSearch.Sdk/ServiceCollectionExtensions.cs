using System;
using System.Net.Http;
using System.Threading;
using HawkSearch.Sdk;
using Microsoft.Extensions.DependencyInjection.Extensions;

// In the DI namespace so `services.AddHawkSearch(...)` is found without an extra using.
namespace Microsoft.Extensions.DependencyInjection
{
    /// <summary>Registers <see cref="HawkSearchClient"/> with dependency injection (ASP.NET Core, worker services).</summary>
    public static class HawkSearchServiceCollectionExtensions
    {
        /// <summary>
        /// Registers a singleton <see cref="HawkSearchClient"/> that uses an <c>IHttpClientFactory</c> client named
        /// "HawkSearch" (add handlers or retries with the returned builder).
        /// </summary>
        public static IHttpClientBuilder AddHawkSearch(this IServiceCollection services, Action<HawkSearchOptions> configure)
        {
            if (configure == null) throw new ArgumentNullException(nameof(configure));
            var options = new HawkSearchOptions();
            configure(options);
            options.Validate();
            services.TryAddSingleton(options);
            var builder = services.AddHttpClient("HawkSearch", c => c.Timeout = Timeout.InfiniteTimeSpan);
            services.TryAddSingleton(sp => new HawkSearchClient(sp.GetRequiredService<HawkSearchOptions>(), sp.GetRequiredService<IHttpClientFactory>().CreateClient("HawkSearch")));
            return builder;
        }
    }
}
