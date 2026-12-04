using Microsoft.Extensions.DependencyInjection;

namespace DSharp.HttpHosts;

internal static class FactoryProbeRegistration
{
    internal static void Add(IServiceCollection services, Func<HttpMessageHandler> handler) =>
        DSharp.Runtime.Http.HttpSetupProbe.AddProbe(services, handler);
}
