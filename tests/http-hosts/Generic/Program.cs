using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DSharp.HttpHosts.Generic;
public static class GenericProbeHost
{
    public static IHost Create(Func<HttpMessageHandler> handler, ILoggerProvider? logs = null)
    {
        var builder = Host.CreateApplicationBuilder();
        if (logs is not null) builder.Logging.ClearProviders().AddProvider(logs);
        FactoryProbeRegistration.Add(builder.Services, handler);
        return builder.Build();
    }
    public static void Main() { }
}
