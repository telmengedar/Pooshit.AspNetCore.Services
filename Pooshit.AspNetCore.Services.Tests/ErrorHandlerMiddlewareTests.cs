using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Moq;
using NUnit.Framework;
using Pooshit.AspNetCore.Services.Errors;
using Pooshit.AspNetCore.Services.Errors.Handlers;

namespace Pooshit.AspNetCore.Services.Tests;

/// <summary>HTTP response completion through the error middleware.</summary>
[TestFixture, Parallelizable]
public class ErrorHandlerMiddlewareTests {
    /// <summary>A failure before response start retains the complete error response.</summary>
    [Test, Parallelizable]
    public async Task Invoke_ResponseNotStarted_PreservesCompleteErrorResponse() {
        InvalidOperationException error = new("outermarker", new IOException("innermarker"));
        string traceId = null;
        Mock<ILogger<ErrorHandlerCollection>> logger = new();
        bool responseStarted = true;
        ErrorHandlerCollection handlers = new(logger.Object, Array.Empty<IErrorHandler>());
        await using WebApplication server = await TestSetup.CreateServer(handlers, context => {
            responseStarted = context.Response.HasStarted;
            traceId = context.TraceIdentifier;
            throw error;
        });
        using HttpClient client = TestSetup.CreateClient(server);

        using HttpResponseMessage response = await client.GetAsync("/", HttpCompletionOption.ResponseHeadersRead);
        string body = await response.Content.ReadAsStringAsync();
        ErrorResponse result = Json.Json.Read<ErrorResponse>(body);

        Assert.That(responseStarted, Is.False);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(response.Content.Headers.ContentType.MediaType, Is.EqualTo("application/json"));
        Assert.That(response.Headers.GetValues("Access-Control-Allow-Origin"), Is.EqualTo(new[] { "*" }));
        Assert.That(result.Code, Is.EqualTo(DefaultErrorCodes.Unhandled));
        Assert.That(traceId, Is.Not.Empty);
        Assert.That(result.Text, Is.EqualTo($"An unexpected error occurred. Error id: {traceId}"));
        Assert.That(body, Does.Not.Contain("outermarker").And.Not.Contain("innermarker").And.Not.Contain(nameof(InvalidOperationException)));
        VerifyErrorLoggedOnce(logger, error);
        logger.Verify(log => log.Log(LogLevel.Error, It.IsAny<EventId>(), It.Is<It.IsAnyType>((state, _) => state.ToString().Contains(traceId)), error,
                                    It.IsAny<Func<It.IsAnyType, Exception, string>>()), Times.Once);
    }

    /// <summary>A failure after a flushed prefix leaves the HTTP body incomplete.</summary>
    [Test, Parallelizable]
    public async Task Invoke_ResponseStarted_AbortsIncompleteBody() {
        InvalidOperationException error = new("stream failed");
        Mock<ILogger<ErrorHandlerCollection>> logger = new();
        ErrorHandlerCollection errorHandlers = new(logger.Object, Array.Empty<IErrorHandler>());
        Mock<IErrorHandlerCollection> handlers = new();
        handlers.Setup(collection => collection.HandleError(error, It.IsAny<HttpResponse>(), It.IsAny<bool>()))
                .Returns((Exception caught, HttpResponse response, bool available) => errorHandlers.HandleError(caught, response, available));
        TaskCompletionSource<bool> responseStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> fail = new(TaskCreationOptions.RunContinuationsAsynchronously);
        await using WebApplication server = await TestSetup.CreateServer(handlers.Object, async context => {
            await context.Response.WriteAsync("prefix");
            await context.Response.Body.FlushAsync();
            responseStarted.SetResult(context.Response.HasStarted);
            await fail.Task;
            throw error;
        });
        using HttpClient client = TestSetup.CreateClient(server);

        try {
            using HttpResponseMessage response = await client.GetAsync("/", HttpCompletionOption.ResponseHeadersRead);
            await using Stream body = await response.Content.ReadAsStreamAsync();
            byte[] prefix = new byte[6];
            await body.ReadExactlyAsync(prefix);

            Assert.That(await responseStarted.Task, Is.True);
            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
            Assert.That(Encoding.UTF8.GetString(prefix), Is.EqualTo("prefix"));
            fail.SetResult(true);
            Assert.CatchAsync<IOException>(() => body.CopyToAsync(Stream.Null));
            handlers.Verify(collection => collection.HandleError(error, It.IsAny<HttpResponse>(), false), Times.Once);
            VerifyErrorLoggedOnce(logger, error);
        }
        finally {
            fail.TrySetResult(true);
        }
    }

    /// <summary>A successful response reaches its normal end.</summary>
    [Test, Parallelizable]
    public async Task Invoke_CompletedResponse_PreservesCompleteBody() {
        Mock<ILogger<ErrorHandlerCollection>> logger = new();
        ErrorHandlerCollection handlers = new(logger.Object, Array.Empty<IErrorHandler>());
        await using WebApplication server = await TestSetup.CreateServer(handlers, async context => {
            await context.Response.WriteAsync("prefix");
            await context.Response.Body.FlushAsync();
            await context.Response.WriteAsync("suffix");
        });
        using HttpClient client = TestSetup.CreateClient(server);

        using HttpResponseMessage response = await client.GetAsync("/", HttpCompletionOption.ResponseHeadersRead);
        string body = await response.Content.ReadAsStringAsync();

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(body, Is.EqualTo("prefixsuffix"));
        logger.VerifyNoOtherCalls();
    }

    static void VerifyErrorLoggedOnce(Mock<ILogger<ErrorHandlerCollection>> logger, Exception error) {
        logger.Verify(log => log.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), error,
                                    It.IsAny<Func<It.IsAnyType, Exception, string>>()), Times.Once);
    }
}
