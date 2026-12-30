using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Moq;
using NUnit.Framework;
using Pooshit.AspNetCore.Services.Errors;

namespace Pooshit.AspNetCore.Services.Tests;

/// <summary>upstream answers passed through a gateway</summary>
[TestFixture, Parallelizable]
public class HttpResponsePassthroughTests {
    const string DISPOSITION = "attachment; filename=resume.docx";

    /// <summary>a download read from an upstream keeps its file name</summary>
    /// <returns>task of the test run</returns>
    [Test, Parallelizable]
    public async Task WriteResponseBodyAsync_ReadUpstreamWithDisposition_ForwardsDisposition() {
        await using WebApplication upstream = await TestSetup.CreateUpstreamServer(context => {
            context.Response.ContentType = "application/msword";
            context.Response.Headers.ContentDisposition = DISPOSITION;
            context.Response.Headers["X-Upstream"] = "value";
            return context.Response.WriteAsync("document");
        });
        using HttpClient upstreamClient = TestSetup.CreateClient(upstream);
        await using WebApplication gateway = await TestSetup.CreateGatewayServer(await upstreamClient.GetAsync("", HttpCompletionOption.ResponseHeadersRead));
        using HttpClient client = TestSetup.CreateClient(gateway);

        using HttpResponseMessage response = await client.GetAsync("gateway");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(Value(response, "Content-Disposition"), Is.EqualTo(DISPOSITION));
        Assert.That(Value(response, "Content-Type"), Is.EqualTo("application/msword"));
        Assert.That(Value(response, "X-Upstream"), Is.EqualTo("value"));
        Assert.That(await response.Content.ReadAsStringAsync(), Is.EqualTo("document"));
    }

    /// <summary>headers describing the content reach the client</summary>
    /// <param name="name">name of the content header</param>
    /// <param name="value">value of the content header</param>
    /// <returns>task of the test run</returns>
    [Parallelizable]
    [TestCase("Allow", "GET")]
    [TestCase("Content-Disposition", "attachment; filename=resume~1.docx")]
    [TestCase("Content-Language", "de-DE")]
    [TestCase("Content-Location", "/documents/1")]
    [TestCase("Content-MD5", "XrY7u+Ae7tCTyyK7j1rNww==")]
    [TestCase("Content-Range", "bytes 0-6/20")]
    [TestCase("Expires", "Wed, 30 Dec 2026 12:00:00 GMT")]
    [TestCase("Last-Modified", "Wed, 30 Dec 2026 12:00:00 GMT")]
    public async Task WriteResponseBodyAsync_ContentHeader_ForwardsHeader(string name, string value) {
        HttpResponseMessage answer = Answer(HttpStatusCode.PartialContent);
        answer.Content.Headers.TryAddWithoutValidation(name, value);
        await using WebApplication gateway = await TestSetup.CreateGatewayServer(answer);
        using HttpClient client = TestSetup.CreateClient(gateway);

        using HttpResponseMessage response = await client.GetAsync("gateway");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.PartialContent));
        Assert.That(Value(response, name), Is.EqualTo(value));
    }

    /// <summary>compressed bytes reach the client with their encoding</summary>
    /// <returns>task of the test run</returns>
    [Test, Parallelizable]
    public async Task WriteResponseBodyAsync_ReadUpstreamCompressed_ForwardsEncoding() {
        MemoryStream compressed = new();
        using (GZipStream zip = new(compressed, CompressionMode.Compress, true))
            zip.Write("document"u8);
        await using WebApplication upstream = await TestSetup.CreateUpstreamServer(context => {
            context.Response.Headers.ContentEncoding = "gzip";
            return context.Response.Body.WriteAsync(compressed.ToArray()).AsTask();
        });
        using HttpClient upstreamClient = TestSetup.CreateClient(upstream);
        await using WebApplication gateway = await TestSetup.CreateGatewayServer(await upstreamClient.GetAsync("", HttpCompletionOption.ResponseHeadersRead));
        using HttpClient client = TestSetup.CreateClient(gateway);

        using HttpResponseMessage response = await client.GetAsync("gateway");
        using StreamReader reader = new(new GZipStream(await response.Content.ReadAsStreamAsync(), CompressionMode.Decompress));

        Assert.That(Value(response, "Content-Encoding"), Is.EqualTo("gzip"));
        Assert.That(await reader.ReadToEndAsync(), Is.EqualTo("document"));
    }

    /// <summary>a length without the announced body does not break the answer</summary>
    /// <returns>task of the test run</returns>
    [Test, Parallelizable]
    public async Task WriteResponseBodyAsync_ReadUpstreamHeadAnswer_LeavesFramingToHost() {
        await using WebApplication upstream = await TestSetup.CreateUpstreamServer(context => {
            context.Response.ContentLength = 8;
            return Task.CompletedTask;
        });
        using HttpClient upstreamClient = TestSetup.CreateClient(upstream);
        using HttpRequestMessage head = new(HttpMethod.Head, "");
        HttpResponseMessage answer = await upstreamClient.SendAsync(head, HttpCompletionOption.ResponseHeadersRead);
        Assert.That(answer.Content.Headers.ContentLength, Is.EqualTo(8));
        await using WebApplication gateway = await TestSetup.CreateGatewayServer(answer);
        using HttpClient client = TestSetup.CreateClient(gateway);

        using HttpResponseMessage response = await client.GetAsync("gateway");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsByteArrayAsync(), Is.Empty);
    }

    /// <summary>a value the server refuses to send is dropped instead of failing the download</summary>
    /// <param name="value">value of the content header</param>
    /// <returns>task of the test run</returns>
    [Parallelizable]
    [TestCase("attachment; filename=\"Müller.pdf\"")]
    [TestCase("attachment; filename=\"a\u0001b.pdf\"")]
    [TestCase("attachment; filename=\"a\u007fb.pdf\"")]
    public async Task WriteResponseBodyAsync_UnsendableContentHeader_DropsHeader(string value) {
        HttpResponseMessage answer = Answer(HttpStatusCode.OK);
        Assert.That(answer.Content.Headers.TryAddWithoutValidation("Content-Disposition", value), Is.True);
        await using WebApplication gateway = await TestSetup.CreateGatewayServer(answer);
        using HttpClient client = TestSetup.CreateClient(gateway);

        using HttpResponseMessage response = await client.GetAsync("gateway");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(Value(response, "Content-Disposition"), Is.Null);
        Assert.That(await response.Content.ReadAsStringAsync(), Is.EqualTo("document"));
    }

    /// <summary>a header is dropped when only one of its values can not be sent</summary>
    /// <returns>task of the test run</returns>
    [Test, Parallelizable]
    public async Task WriteResponseBodyAsync_OneUnsendableValue_DropsHeader() {
        HttpResponseMessage answer = Answer(HttpStatusCode.OK);
        answer.Content.Headers.TryAddWithoutValidation("Content-Language", new[] { "de", "Müller" });
        Assert.That(answer.Content.Headers.NonValidated["Content-Language"].Count, Is.EqualTo(2));
        await using WebApplication gateway = await TestSetup.CreateGatewayServer(answer);
        using HttpClient client = TestSetup.CreateClient(gateway);

        using HttpResponseMessage response = await client.GetAsync("gateway");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(Value(response, "Content-Language"), Is.Null);
    }

    /// <summary>the upstream content type replaces one set by the host</summary>
    /// <returns>task of the test run</returns>
    [Test, Parallelizable]
    public async Task WriteResponseBodyAsync_ContentTypeSetByHost_SendsUpstreamType() {
        HttpResponseMessage answer = Answer(HttpStatusCode.OK);
        answer.Content.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        await using WebApplication gateway = await TestSetup.CreateGatewayServer(answer, response => response.ContentType = "text/plain");
        using HttpClient client = TestSetup.CreateClient(gateway);

        using HttpResponseMessage response = await client.GetAsync("gateway");

        Assert.That(Value(response, "Content-Type"), Is.EqualTo("application/pdf"));
    }

    /// <summary>an error answered instead of the upstream body does not describe that body</summary>
    /// <returns>task of the test run</returns>
    [Test, Parallelizable]
    public async Task WriteResponseBodyAsync_UpstreamEndsBeforeBody_AnswersErrorWithoutContentHeaders() {
        TaskCompletionSource received = new();
        await using WebApplication upstream = await TestSetup.CreateUpstreamServer(async context => {
            context.Response.ContentLength = 100;
            context.Response.ContentType = "application/pdf";
            context.Response.Headers.ContentDisposition = DISPOSITION;
            context.Response.Headers.ContentEncoding = "gzip";
            context.Response.Headers.ContentLanguage = "de";
            context.Response.Headers.Expires = "Wed, 30 Dec 2026 12:00:00 GMT";
            context.Response.Headers.LastModified = "Wed, 30 Dec 2026 12:00:00 GMT";
            await context.Response.Body.FlushAsync();
            await received.Task;
            context.Abort();
        });
        using HttpClient upstreamClient = TestSetup.CreateClient(upstream);
        HttpResponseMessage answer = await upstreamClient.GetAsync("", HttpCompletionOption.ResponseHeadersRead);
        received.SetResult();
        await using WebApplication gateway = await TestSetup.CreateGatewayServer(answer, response => response.Headers.ContentLanguage = "en");
        using HttpClient client = TestSetup.CreateClient(gateway);

        using HttpResponseMessage response = await client.GetAsync("gateway");
        ErrorResponse error = Json.Json.Read<ErrorResponse>(await response.Content.ReadAsStringAsync());

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.That(error.Code, Is.EqualTo(DefaultErrorCodes.Unhandled));
        Assert.That(Value(response, "Content-Type"), Is.EqualTo("application/json"));
        Assert.That(Value(response, "Content-Disposition"), Is.Null);
        Assert.That(Value(response, "Content-Encoding"), Is.Null);
        Assert.That(Value(response, "Expires"), Is.Null);
        Assert.That(Value(response, "Last-Modified"), Is.Null);
        Assert.That(Value(response, "Content-Language"), Is.EqualTo("en"));
    }

    /// <summary>a failure after the answer started is reported as the upstream failure</summary>
    /// <returns>task of the test run</returns>
    [Test, Parallelizable]
    public async Task WriteResponseBodyAsync_UpstreamEndsDuringBody_ReportsUpstreamFailure() {
        TaskCompletionSource received = new();
        await using WebApplication upstream = await TestSetup.CreateUpstreamServer(async context => {
            context.Response.ContentLength = 100;
            context.Response.Headers.ContentDisposition = DISPOSITION;
            await context.Response.WriteAsync("part");
            await received.Task;
            context.Abort();
        });
        using HttpClient upstreamClient = TestSetup.CreateClient(upstream);
        Mock<ILogger> log = TestSetup.CreateLog(out ILoggerProvider provider);
        await using WebApplication gateway = await TestSetup.CreateGatewayServer(await upstreamClient.GetAsync("", HttpCompletionOption.ResponseHeadersRead),
                                                                                logging: provider);
        using HttpClient client = TestSetup.CreateClient(gateway);

        using HttpResponseMessage response = await client.GetAsync("gateway", HttpCompletionOption.ResponseHeadersRead);
        received.SetResult();

        Assert.That(Value(response, "Content-Disposition"), Is.EqualTo(DISPOSITION));
        Assert.CatchAsync(() => response.Content.ReadAsByteArrayAsync());
        Assert.That(TestSetup.Problems(log).Select(problem => problem.Error), Has.Exactly(1).InstanceOf<HttpRequestException>());
    }

    /// <summary>headers set by the host are not replaced by upstream headers</summary>
    /// <returns>task of the test run</returns>
    [Test, Parallelizable]
    public async Task WriteResponseBodyAsync_HeaderSetByHost_KeepsHostValue() {
        HttpResponseMessage answer = Answer(HttpStatusCode.OK);
        answer.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("inline");
        answer.Headers.Add("X-Upstream", "upstream");
        await using WebApplication gateway = await TestSetup.CreateGatewayServer(answer, response => {
            response.Headers.ContentDisposition = DISPOSITION;
            response.Headers["X-Upstream"] = "host";
        });
        using HttpClient client = TestSetup.CreateClient(gateway);

        using HttpResponseMessage response = await client.GetAsync("gateway");

        Assert.That(Value(response, "Content-Disposition"), Is.EqualTo(DISPOSITION));
        Assert.That(Value(response, "X-Upstream"), Is.EqualTo("host"));
    }

    /// <summary>an answer without content stays without content</summary>
    /// <returns>task of the test run</returns>
    [Test, Parallelizable]
    public async Task WriteResponseBodyAsync_NoContent_AnswersWithoutBody() {
        HttpResponseMessage answer = Answer(HttpStatusCode.NoContent);
        answer.Content.Headers.ContentDisposition = new ContentDispositionHeaderValue("inline");
        Assert.That(answer.Content.Headers.ContentLength, Is.EqualTo(8));
        await using WebApplication gateway = await TestSetup.CreateGatewayServer(answer);
        using HttpClient client = TestSetup.CreateClient(gateway);

        using HttpResponseMessage response = await client.GetAsync("gateway");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.NoContent));
        Assert.That(Value(response, "Content-Disposition"), Is.EqualTo("inline"));
        Assert.That(await response.Content.ReadAsByteArrayAsync(), Is.Empty);
    }

    /// <summary>the passed message is disposed after it was written</summary>
    /// <param name="status">status of the upstream answer</param>
    /// <returns>task of the test run</returns>
    [Parallelizable]
    [TestCase(HttpStatusCode.OK)]
    [TestCase(HttpStatusCode.NoContent)]
    public async Task WriteResponseBodyAsync_WrittenMessage_IsDisposed(HttpStatusCode status) {
        HttpResponseMessage answer = Answer(status);
        await using WebApplication gateway = await TestSetup.CreateGatewayServer(answer);
        using HttpClient client = TestSetup.CreateClient(gateway);

        using HttpResponseMessage response = await client.GetAsync("gateway");

        Assert.That(response.StatusCode, Is.EqualTo(status));
        Assert.ThrowsAsync<ObjectDisposedException>(() => answer.Content.ReadAsStringAsync());
    }

    /// <summary>the passed message is disposed when copying its body fails</summary>
    /// <returns>task of the test run</returns>
    [Test, Parallelizable]
    public async Task WriteResponseBodyAsync_CopyFails_DisposesMessage() {
        HttpResponseMessage answer = new(HttpStatusCode.OK) {
            Content = new StreamContent(new FaultingStream(new IOException()))
        };
        await using WebApplication gateway = await TestSetup.CreateGatewayServer(answer);
        using HttpClient client = TestSetup.CreateClient(gateway);

        using HttpResponseMessage response = await client.GetAsync("gateway");

        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.InternalServerError));
        Assert.ThrowsAsync<ObjectDisposedException>(() => answer.Content.ReadAsStringAsync());
    }

    static HttpResponseMessage Answer(HttpStatusCode status) {
        return new HttpResponseMessage(status) {
            Content = new ByteArrayContent(Encoding.UTF8.GetBytes("document"))
        };
    }

    static string Value(HttpResponseMessage response, string name) {
        HttpHeaders headers = response.Headers.NonValidated.Contains(name) ? response.Headers : response.Content.Headers;
        return headers.NonValidated.TryGetValues(name, out HeaderStringValues values) ? values.Single() : null;
    }
}
