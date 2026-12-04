using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;

[assembly: InternalsVisibleTo("Generic")]
[assembly: InternalsVisibleTo("Web")]
[assembly: InternalsVisibleTo("DSH")]

namespace DSharp.Runtime.Http;

// Internal setup evidence only; this is not a resource or adapter contract.
internal static class HttpSetupProbe
{
    internal static IServiceCollection AddProbe(IServiceCollection services, Func<HttpMessageHandler> handler)
    {
        services.AddHttpClient("probe").RemoveAllLoggers().ConfigurePrimaryHttpMessageHandler(handler);
        return services;
    }
}
