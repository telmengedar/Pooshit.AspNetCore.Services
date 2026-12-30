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
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using Pooshit.AspNetCore.Services.Errors;
using Pooshit.AspNetCore.Services.Extensions;
using Pooshit.AspNetCore.Services.Formatters;
using Pooshit.AspNetCore.Services.Middleware;

namespace Pooshit.AspNetCore.Services.Tests;

static class TestSetup {
    internal static async Task<WebApplication> CreateServer(IErrorHandlerCollection handlers, RequestDelegate next, long? bodyLimit = null) {
        WebApplication server = CreateBuilder(bodyLimit).Build();
        ErrorHandlerMiddleware middleware = new(handlers, next);
        server.Run(middleware.Invoke);
        await server.StartAsync();
        return server;
    }

    internal static async Task<WebApplication> CreateApiServer(JsonInputFormatter formatter, IBodyReceiver receiver = null, ILoggerProvider logging = null,
                                                               long? bodyLimit = null, Action<MvcOptions> configure = null) {
        WebApplicationBuilder builder = CreateBuilder(bodyLimit);
        if (logging != null)
            builder.Logging.AddProvider(logging);
        builder.Services.AddErrorHandlers();
        builder.Services.AddSingleton(receiver ?? Mock.Of<IBodyReceiver>());
        builder.Services.AddControllers(options => {
                   options.InputFormatters.Insert(0, formatter);
                   configure?.Invoke(options);
               })
               .AddApplicationPart(typeof(TestSetup).Assembly);
        WebApplication server = builder.Build();
        server.UseMiddleware<ErrorHandlerMiddleware>();
        server.MapControllers();
        await server.StartAsync();
        return server;
    }

    internal static async Task<WebApplication> CreateGatewayServer(HttpResponseMessage answer, Action<HttpResponse> prepare = null,
                                                                   ILoggerProvider logging = null) {
        WebApplicationBuilder builder = CreateBuilder(null);
        if (logging != null)
            builder.Logging.AddProvider(logging);
        builder.Services.AddErrorHandlers();
        builder.Services.AddSingleton(Mock.Of<IUpstream>(upstream => upstream.Read() == answer));
        builder.Services.AddSingleton<IConfigureOptions<MvcOptions>, MvcConfiguration>();
        builder.Services.AddControllers()
               .AddApplicationPart(typeof(TestSetup).Assembly);
        WebApplication server = builder.Build();
        server.UseMiddleware<ErrorHandlerMiddleware>();
        server.Use((context, next) => {
            prepare?.Invoke(context.Response);
            return next(context);
        });
        server.MapControllers();
        await server.StartAsync();
        return server;
    }

    internal static async Task<WebApplication> CreateUpstreamServer(RequestDelegate answer) {
        WebApplication server = CreateBuilder(null).Build();
        server.Run(answer);
        await server.StartAsync();
        return server;
    }

    internal static ServiceProvider CreateDefaultHandlers(ILoggerProvider logging, Action<IServiceCollection> configure = null) {
        ServiceCollection services = new();
        services.AddLogging(builder => builder.AddProvider(logging));
        services.AddErrorHandlers();
        configure?.Invoke(services);
        return services.BuildServiceProvider();
    }

    internal static Mock<ILogger> CreateLog(out ILoggerProvider provider) {
        Mock<ILogger> log = new();
        log.Setup(logger => logger.IsEnabled(It.IsAny<LogLevel>())).Returns(true);
        Mock<ILoggerProvider> source = new();
        source.Setup(factory => factory.CreateLogger(It.IsAny<string>())).Returns(log.Object);
        provider = source.Object;
        return log;
    }

    internal static (LogLevel Level, string Message, Exception Error)[] Problems(Mock<ILogger> log) {
        return log.Invocations
                  .Where(invocation => invocation.Method.Name == nameof(ILogger.Log) && (LogLevel)invocation.Arguments[0] >= LogLevel.Warning)
                  .Select(invocation => ((LogLevel)invocation.Arguments[0], invocation.Arguments[2].ToString(), (Exception)invocation.Arguments[3]))
                  .ToArray();
    }

    static WebApplicationBuilder CreateBuilder(long? bodyLimit) {
        WebApplicationBuilder builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = Array.Empty<string>() });
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => {
            options.Listen(IPAddress.Loopback, 0, listen => listen.Protocols = HttpProtocols.Http1);
            if (bodyLimit.HasValue)
                options.Limits.MaxRequestBodySize = bodyLimit;
        });
        return builder;
    }

    internal static HttpClient CreateClient(WebApplication server) {
        IServer host = server.Services.GetRequiredService<IServer>();
        IServerAddressesFeature addresses = host.Features.Get<IServerAddressesFeature>();
        return new HttpClient(new SocketsHttpHandler { UseProxy = false }) { BaseAddress = new Uri(addresses.Addresses.Single()) };
    }
}
