using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DSharp.HttpHosts.Web;
public static class WebProbeHost
{
    public static IHost Create(Func<HttpMessageHandler> handler, ILoggerProvider? logs = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        if (logs is not null) builder.Logging.ClearProviders().AddProvider(logs);
        FactoryProbeRegistration.Add(builder.Services, handler);
        return builder.Build();
    }
    public static void Main() { }
}
