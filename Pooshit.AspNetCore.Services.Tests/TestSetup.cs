using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Pooshit.AspNetCore.Services.Errors;
using Pooshit.AspNetCore.Services.Middleware;

namespace Pooshit.AspNetCore.Services.Tests;

static class TestSetup {
    internal static async Task<WebApplication> CreateServer(IErrorHandlerCollection handlers, RequestDelegate next) {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = Array.Empty<string>() });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0, listen => listen.Protocols = HttpProtocols.Http1));
        WebApplication server = builder.Build();
        ErrorHandlerMiddleware middleware = new(handlers, next);
        server.Run(middleware.Invoke);
        await server.StartAsync();
        return server;
    }

    internal static HttpClient CreateClient(WebApplication server) {
        IServer host = server.Services.GetRequiredService<IServer>();
        IServerAddressesFeature addresses = host.Features.Get<IServerAddressesFeature>();
        return new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri(addresses.Addresses.Single()) };
    }
}
