using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using NUnit.Framework;
using Pooshit.AspNetCore.Services.Errors;
using Pooshit.AspNetCore.Services.Errors.Handlers;
using Pooshit.AspNetCore.Services.Extensions;
using Pooshit.AspNetCore.Services.Formatters;

namespace Pooshit.AspNetCore.Services.Tests;

/// <summary>requests rejected by the server</summary>
[TestFixture, Parallelizable]
public class RejectedRequestTests {
    const string MARKER = "inputmarker";
    const string FIXED_TEXT = "The request was rejected by the server";

    /// <summary>a body over the server limit answers 413 naming the limit</summary>
    /// <param name="async">whether the formatter reads asynchronously</param>
    /// <param name="chunked">whether the body is sent without a declared length</param>
    /// <returns>task of the test run</returns>
    [Parallelizable]
    [TestCase(false, false)]
    [TestCase(false, true)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task Post_BodyOverLimit_Answers413RequestRejected(bool async, bool chunked) {
        Mock<ILogger> log = TestSetup.CreateLog(out ILoggerProvider provider);
        await using WebApplication server = await TestSetup.CreateApiServer(new JsonInputFormatter { Async = async }, logging: provider, bodyLimit: 64);
        using HttpClient client = TestSetup.CreateClient(server);
        using HttpRequestMessage request = new(HttpMethod.Post, "api/array") {
            Content = new StringContent($"[{new string('1', 200)}]", Encoding.UTF8, "application/json")
        };
        request.Headers.TransferEncodingChunked = chunked;

        using HttpResponseMessage response = await client.SendAsync(request);
        ErrorResponse result = Json.Json.Read<ErrorResponse>(await response.Content.ReadAsStringAsync());
        (LogLevel Level, string Message, Exception Error)[] problems = TestSetup.Problems(log);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.RequestEntityTooLarge));
        Assert.That(result.Code, Is.EqualTo(DefaultErrorCodes.RequestRejected));
        Assert.That(result.Text, Does.Contain("64 bytes"));
        Assert.That(problems, Has.Length.EqualTo(1));
        Assert.That(problems[0].Level, Is.EqualTo(LogLevel.Warning));
        Assert.That(problems[0].Error, Is.Null);
    }

    /// <summary>the status is the rejection's own and only 413 and 408 repeat its message</summary>
    /// <param name="status">status of the rejection</param>
    /// <param name="text">text expected in the answer and the log</param>
    /// <returns>task of the test run</returns>
    [Parallelizable]
    [TestCase(400, FIXED_TEXT)]
    [TestCase(408, MARKER)]
    [TestCase(409, FIXED_TEXT)]
    [TestCase(412, FIXED_TEXT)]
    [TestCase(413, MARKER)]
    [TestCase(414, FIXED_TEXT)]
    [TestCase(431, FIXED_TEXT)]
    public async Task HandleError_Rejection_WritesOwnStatus(int status, string text) {
        Mock<ILogger> log = TestSetup.CreateLog(out ILoggerProvider provider);
        await using ServiceProvider services = TestSetup.CreateDefaultHandlers(provider);
        DefaultHttpContext context = new();
        context.Request.Method = "PATCH";
        context.Request.Path = "/secretpath";
        context.Request.QueryString = new QueryString("?key=secretquery");
        context.Request.ContentLength = 7777;
        context.SetEndpoint(new Endpoint(null, null, "probe-endpoint"));
        context.Response.Body = new MemoryStream();

        await services.GetRequiredService<IErrorHandlerCollection>().HandleError(new BadHttpRequestException(MARKER, status), context.Response, true);
        string answer = Encoding.UTF8.GetString(((MemoryStream)context.Response.Body).ToArray());
        ErrorResponse result = Json.Json.Read<ErrorResponse>(answer);
        (LogLevel Level, string Message, Exception Error)[] problems = TestSetup.Problems(log);

        Assert.That(context.Response.StatusCode, Is.EqualTo(status));
        Assert.That(result.Code, Is.EqualTo(DefaultErrorCodes.RequestRejected));
        Assert.That(result.Text, Is.EqualTo(text));
        Assert.That(problems, Has.Length.EqualTo(1));
        Assert.That(problems[0].Level, Is.EqualTo(LogLevel.Warning));
        Assert.That(problems[0].Error, Is.Null);
        Assert.That(problems[0].Message, Does.Contain(status.ToString())
                                             .And.Contain("PATCH")
                                             .And.Contain("probe-endpoint")
                                             .And.Contain("7777 bytes declared")
                                             .And.Contain(nameof(BadHttpRequestException))
                                             .And.Contain(text));
        Assert.That(problems[0].Message, Does.Not.Contain("secretpath").And.Not.Contain("secretquery"));
        Assert.That(problems[0].Message.Contains(MARKER), Is.EqualTo(text == MARKER));
        Assert.That(answer.Contains(MARKER), Is.EqualTo(text == MARKER));
    }

    /// <summary>a rejection is answered however deeply it is wrapped, as the public rule finds it</summary>
    /// <param name="levels">number of exceptions wrapping the rejection</param>
    /// <param name="aggregated">whether the wrapped exception is additionally aggregated</param>
    /// <returns>task of the test run</returns>
    [Parallelizable]
    [TestCase(0, false)]
    [TestCase(1, false)]
    [TestCase(2, false)]
    [TestCase(1, true)]
    public async Task Invoke_WrappedRejection_AnswersRejectionStatus(int levels, bool aggregated) {
        BadHttpRequestException rejection = new("too large", 413);
        Exception error = rejection;
        for (int level = 0; level < levels; ++level)
            error = new HttpRequestException("forwarding failed", error);
        if (aggregated)
            error = new AggregateException(error);
        await using ServiceProvider services = TestSetup.CreateDefaultHandlers(CreateSilentLogging());
        await using WebApplication server = await TestSetup.CreateServer(services.GetRequiredService<IErrorHandlerCollection>(), _ => throw error);
        using HttpClient client = TestSetup.CreateClient(server);

        using HttpResponseMessage response = await client.GetAsync("/");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.RequestEntityTooLarge));
        Assert.That(error.FindRejection(), Is.SameAs(rejection));
    }

    /// <summary>the rejection wrapped by a forwarding http client is answered instead of the wrapper</summary>
    /// <returns>task of the test run</returns>
    [Test, Parallelizable]
    public async Task Invoke_ForwardedBodyOverLimit_Answers413() {
        await using ServiceProvider services = TestSetup.CreateDefaultHandlers(CreateSilentLogging());
        IErrorHandlerCollection handlers = services.GetRequiredService<IErrorHandlerCollection>();
        await using WebApplication upstream = await TestSetup.CreateServer(handlers, context => context.Request.Body.CopyToAsync(Stream.Null));
        Exception forwardingError = null;
        await using WebApplication server = await TestSetup.CreateServer(handlers, async context => {
            using HttpClient forward = TestSetup.CreateClient(upstream);
            try {
                using HttpResponseMessage answer = await forward.PostAsync("/", new StreamContent(context.Request.Body));
            }
            catch (Exception e) {
                forwardingError = e;
                throw;
            }
        }, 64);
        using HttpClient client = TestSetup.CreateClient(server);

        using HttpResponseMessage response = await client.PostAsync("/", new ByteArrayContent(new byte[200]));

        Assert.That(forwardingError, Is.InstanceOf<HttpRequestException>());
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.RequestEntityTooLarge));
    }

    /// <summary>a wrapper without a rejection is handled as before</summary>
    /// <returns>task of the test run</returns>
    [Test, Parallelizable]
    public async Task Invoke_WrapperWithoutRejection_UsesWrapperHandler() {
        HttpRequestException error = new("forwarding failed", new IOException("broken"));
        Mock<IErrorHandler> wrapperHandler = new();
        wrapperHandler.Setup(handler => handler.ExceptionType).Returns(typeof(HttpRequestException));
        wrapperHandler.Setup(handler => handler.HandleError(error, It.IsAny<HttpResponse>(), true))
                      .Returns((Exception _, HttpResponse written, bool _) => {
                          written.StatusCode = 503;
                          return Task.CompletedTask;
                      });
        await using ServiceProvider services = TestSetup.CreateDefaultHandlers(CreateSilentLogging(), collection => collection.AddSingleton(wrapperHandler.Object));
        await using WebApplication server = await TestSetup.CreateServer(services.GetRequiredService<IErrorHandlerCollection>(), _ => throw error);
        using HttpClient client = TestSetup.CreateClient(server);

        using HttpResponseMessage response = await client.GetAsync("/");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.ServiceUnavailable));
    }

    /// <summary>a consumer handler registered after the defaults replaces the default</summary>
    /// <returns>task of the test run</returns>
    [Test, Parallelizable]
    public async Task HandleError_ConsumerHandlerRegisteredLater_Wins() {
        BadHttpRequestException error = new("too large", 413);
        Mock<IErrorHandler> consumerHandler = new();
        consumerHandler.Setup(handler => handler.ExceptionType).Returns(typeof(BadHttpRequestException));
        await using ServiceProvider services = TestSetup.CreateDefaultHandlers(CreateSilentLogging(), collection => collection.AddSingleton(consumerHandler.Object));
        DefaultHttpContext context = new();

        await services.GetRequiredService<IErrorHandlerCollection>().HandleError(error, context.Response, true);

        consumerHandler.Verify(handler => handler.HandleError(error, context.Response, true), Times.Once);
    }

    static ILoggerProvider CreateSilentLogging() {
        TestSetup.CreateLog(out ILoggerProvider provider);
        return provider;
    }
}
