using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Formatters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging;
using Moq;
using NUnit.Framework;
using Pooshit.AspNetCore.Services.Errors;
using Pooshit.AspNetCore.Services.Formatters;

namespace Pooshit.AspNetCore.Services.Tests;

/// <summary>request bodies read by the json input formatter</summary>
[TestFixture, Parallelizable]
public class RequestBodyTests {
    const string MARKER = "inputmarker";

    /// <summary>a body which can not be converted is the client's error</summary>
    /// <param name="url">route of the action</param>
    /// <param name="body">body to post</param>
    /// <returns>task of the test run</returns>
    [Parallelizable]
    [TestCase("api/object", "{")]
    [TestCase("api/object", "[]")]
    [TestCase("api/object", "{\"count\":\"x\"}")]
    [TestCase("api/object", "{\"count\":99999999999999999999}")]
    [TestCase("api/object", "\"file\"")]
    [TestCase("api/object", "42")]
    [TestCase("api/object", "{\"kind\":\"nope\"}")]
    [TestCase("api/array", "{}")]
    [TestCase("api/object", "{\"values\":{\"a\":1}}")]
    [TestCase("api/object", "{\"part\":{}}")]
    [TestCase("api/object", "{\"guarded\":\"x\"}")]
    public async Task Post_UnreadableBody_Answers400BadParameter(string url, string body) {
        foreach (bool async in new[] { false, true }) {
            Mock<IBodyReceiver> receiver = new();
            await using WebApplication server = await TestSetup.CreateApiServer(new JsonInputFormatter { Async = async }, receiver.Object);
            using HttpClient client = TestSetup.CreateClient(server);

            using HttpResponseMessage response = await client.PostAsync(url, JsonBody(body));
            ErrorResponse result = Json.Json.Read<ErrorResponse>(await response.Content.ReadAsStringAsync());

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), $"async: {async}");
            Assert.That(result.Code, Is.EqualTo(DefaultErrorCodes.BadParameter));
            Assert.That(result.Text, Is.EqualTo("The request body could not be read"));
            receiver.Verify(r => r.Receive(It.IsAny<object>()), Times.Never);
        }
    }

    /// <summary>a body nested too deeply to be read is the client's error</summary>
    /// <returns>task of the test run</returns>
    [Test, Parallelizable]
    public async Task Post_TooDeeplyNestedBody_Answers400BadParameter() {
        const int DEPTH = 100_000;
        string body = "{\"unknown\":" + new string('[', DEPTH) + new string(']', DEPTH) + "}";
        foreach (bool async in new[] { false, true }) {
            Mock<IBodyReceiver> receiver = new();
            await using WebApplication server = await TestSetup.CreateApiServer(new JsonInputFormatter { Async = async }, receiver.Object);
            using HttpClient client = TestSetup.CreateClient(server);

            using HttpResponseMessage response = await client.PostAsync("api/object", JsonBody(body));
            ErrorResponse result = Json.Json.Read<ErrorResponse>(await response.Content.ReadAsStringAsync());

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), $"async: {async}");
            Assert.That(result.Code, Is.EqualTo(DefaultErrorCodes.BadParameter));
            Assert.That(result.Text, Is.EqualTo("The request body could not be read"));
            receiver.Verify(r => r.Receive(It.IsAny<object>()), Times.Never);
        }
    }

    /// <summary>an unreadable body never reaches an action without api controller behaviour</summary>
    /// <returns>task of the test run</returns>
    [Test, Parallelizable]
    public async Task Post_UnreadableBodyWithoutApiController_DoesNotRunAction() {
        Mock<IBodyReceiver> receiver = new();
        await using WebApplication server = await TestSetup.CreateApiServer(new JsonInputFormatter(), receiver.Object);
        using HttpClient client = TestSetup.CreateClient(server);

        using HttpResponseMessage response = await client.PostAsync("plain/object", JsonBody("{"));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        receiver.Verify(r => r.Receive(It.IsAny<object>()), Times.Never);
    }

    /// <summary>neither the answer nor the log repeats input, and the failure is logged as one warning</summary>
    /// <returns>task of the test run</returns>
    [Test, Parallelizable]
    public async Task Post_UnreadableBody_KeepsInputOutOfAnswerAndLog() {
        Mock<ILogger> log = TestSetup.CreateLog(out ILoggerProvider provider);
        await using WebApplication server = await TestSetup.CreateApiServer(new JsonInputFormatter(), logging: provider);
        using HttpClient client = TestSetup.CreateClient(server);

        using StringContent content = JsonBody($"{{\"count\":\"{MARKER}\"}}");
        long? length = content.Headers.ContentLength;

        using HttpResponseMessage response = await client.PostAsync(QueryHelpers.AddQueryString("api/object", "key", MARKER), content);
        string answer = await response.Content.ReadAsStringAsync();
        (LogLevel Level, string Message, Exception Error)[] problems = TestSetup.Problems(log);

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest));
        Assert.That(answer, Does.Not.Contain(MARKER));
        Assert.That(problems, Has.Length.EqualTo(1));
        Assert.That(problems[0].Level, Is.EqualTo(LogLevel.Warning));
        Assert.That(problems[0].Error, Is.Null);
        Assert.That(problems[0].Message, Does.Contain("POST").And.Contain(nameof(BodyController)).And.Contain(nameof(BodyModel)).And.Contain(nameof(FormatException)));
        Assert.That(problems[0].Message, Does.Contain($"{length} bytes declared"));
        Assert.That(problems[0].Message, Does.Not.Contain(MARKER));
        Assert.That(problems[0].Message, Does.Not.Contain("api/object"));
    }

    /// <summary>faults of the transport are not reported as a bad body</summary>
    /// <param name="faultType">type of the transport fault</param>
    /// <param name="async">whether the formatter reads asynchronously</param>
    [Parallelizable]
    [TestCase(typeof(IOException), false)]
    [TestCase(typeof(IOException), true)]
    [TestCase(typeof(OperationCanceledException), false)]
    [TestCase(typeof(OperationCanceledException), true)]
    [TestCase(typeof(OutOfMemoryException), false)]
    [TestCase(typeof(OutOfMemoryException), true)]
    public void ReadAsync_TransportFault_PropagatesUnchanged(Type faultType, bool async) {
        Exception fault = (Exception)Activator.CreateInstance(faultType);
        JsonInputFormatter formatter = new() { Async = async };

        Exception thrown = Assert.CatchAsync(() => formatter.ReadAsync(CreateContext(new FaultingStream(fault))));

        Assert.That(thrown, Is.SameAs(fault));
    }

    /// <summary>a failure of the action keeps its status</summary>
    /// <returns>task of the test run</returns>
    [Test, Parallelizable]
    public async Task Post_ActionThrowsFormatException_Answers500() {
        await using WebApplication server = await TestSetup.CreateApiServer(new JsonInputFormatter());
        using HttpClient client = TestSetup.CreateClient(server);

        using HttpResponseMessage response = await client.PostAsync("api/fail", JsonBody("{}"));
        ErrorResponse result = Json.Json.Read<ErrorResponse>(await response.Content.ReadAsStringAsync());

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(result.Code, Is.EqualTo(DefaultErrorCodes.Unhandled));
    }

    /// <summary>consumers catching format errors still catch an unreadable body</summary>
    [Test, Parallelizable]
    public void ReadAsync_UnreadableBody_ThrowsFormatException() {
        JsonInputFormatter formatter = new();

        Assert.CatchAsync<FormatException>(() => formatter.ReadAsync(CreateContext(new MemoryStream("{"u8.ToArray()))));
    }

    /// <summary>by default an empty body reaches the action as null</summary>
    /// <param name="body">body to post</param>
    /// <returns>task of the test run</returns>
    [Parallelizable]
    [TestCase("")]
    [TestCase("null")]
    public async Task Post_EmptyBody_ReachesActionAsNull(string body) {
        Mock<IBodyReceiver> receiver = new();
        await using WebApplication server = await TestSetup.CreateApiServer(new JsonInputFormatter(), receiver.Object);
        using HttpClient client = TestSetup.CreateClient(server);

        using HttpResponseMessage response = await client.PostAsync("plain/object", JsonBody(body));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        receiver.Verify(r => r.Receive(null), Times.Once);
    }

    /// <summary>a required body rejects empty and null bodies</summary>
    /// <param name="url">route of the action</param>
    /// <param name="body">body to post</param>
    /// <param name="chunked">whether the body is sent without a declared length</param>
    /// <returns>task of the test run</returns>
    [Parallelizable]
    [TestCase("api/object", "", false)]
    [TestCase("api/object", "null", false)]
    [TestCase("api/object", "", true)]
    [TestCase("api/object", "null", true)]
    [TestCase("plain/object", "", false)]
    [TestCase("api/number", "", false)]
    public async Task Post_EmptyBodyWhenRequired_Answers400(string url, string body, bool chunked) {
        foreach (bool async in new[] { false, true }) {
            Mock<IBodyReceiver> receiver = new();
            await using WebApplication server = await TestSetup.CreateApiServer(new JsonInputFormatter { Async = async, RequireBody = true }, receiver.Object);
            using HttpClient client = TestSetup.CreateClient(server);
            using HttpRequestMessage request = new(HttpMethod.Post, url) { Content = JsonBody(body) };
            request.Headers.TransferEncodingChunked = chunked;

            using HttpResponseMessage response = await client.SendAsync(request);
            ErrorResponse result = Json.Json.Read<ErrorResponse>(await response.Content.ReadAsStringAsync());

            Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.BadRequest), $"async: {async}");
            Assert.That(result.Code, Is.EqualTo(DefaultErrorCodes.BadParameter));
            Assert.That(result.Text, Is.EqualTo("A request body is required"));
            receiver.Verify(r => r.Receive(It.IsAny<object>()), Times.Never);
        }
    }

    /// <summary>a parameter which allows empty input accepts it although bodies are required</summary>
    /// <param name="url">route of the action</param>
    /// <param name="body">body to post</param>
    /// <param name="allowedByOption">whether MVC allows empty input globally</param>
    /// <returns>task of the test run</returns>
    [Parallelizable]
    [TestCase("plain/allowed", "", false)]
    [TestCase("plain/allowed", "null", false)]
    [TestCase("plain/defaulted", "", false)]
    [TestCase("plain/object", "", true)]
    public async Task Post_EmptyBodyExplicitlyAllowed_ReachesAction(string url, string body, bool allowedByOption) {
        Mock<IBodyReceiver> receiver = new();
        await using WebApplication server = await TestSetup.CreateApiServer(new JsonInputFormatter { RequireBody = true }, receiver.Object,
                                                                            configure: options => options.AllowEmptyInputInBodyModelBinding = allowedByOption);
        using HttpClient client = TestSetup.CreateClient(server);

        using HttpResponseMessage response = await client.PostAsync(url, JsonBody(body));

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        receiver.Verify(r => r.Receive(null), Times.Once);
    }

    /// <summary>the advertised request content types stay the json ones</summary>
    [Test, Parallelizable]
    public void GetSupportedContentTypes_JsonBody_ReturnsJsonTypes() {
        JsonInputFormatter formatter = new();

        Assert.That(formatter.GetSupportedContentTypes(null, typeof(BodyModel)),
                    Is.EquivalentTo(new[] { "application/json", "text/json", "application/*+json" }));
    }

    static StringContent JsonBody(string body) {
        return new StringContent(body, Encoding.UTF8, "application/json");
    }

    static InputFormatterContext CreateContext(Stream body) {
        DefaultHttpContext context = new();
        context.Request.Body = body;
        return new InputFormatterContext(context, "model", new ModelStateDictionary(),
                                         new EmptyModelMetadataProvider().GetMetadataForType(typeof(BodyModel)),
                                         (stream, encoding) => new StreamReader(stream, encoding));
    }
}
