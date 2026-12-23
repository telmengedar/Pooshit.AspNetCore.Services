using System.Net;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;

namespace Pooshit.AspNetCore.Services.Errors.Handlers;

/// <summary>
/// handles requests rejected by the server
/// </summary>
public class RejectedRequestHandler : ErrorHandler<BadHttpRequestException> {

    /// <summary>
    /// creates a new <see cref="RejectedRequestHandler"/>
    /// </summary>
    /// <param name="logger">access to logging</param>
    public RejectedRequestHandler(ILogger<RejectedRequestHandler> logger)
        : base(logger) {
    }

    /// <inheritdoc />
    protected override void LogError(ILogger errorlogger, BadHttpRequestException error, HttpContext context) {
        errorlogger.LogWarning("Request rejected with {Status} on {Method} {Endpoint} ({Length} bytes declared): {Type}: {Text}",
                               error.StatusCode, context.Request.Method, context.GetEndpoint()?.DisplayName,
                               context.Request.ContentLength, error.GetType().Name, Text(error));
    }

    /// <inheritdoc />
    protected override HttpStatusCode HttpStatus(BadHttpRequestException exception) => (HttpStatusCode)exception.StatusCode;

    /// <inheritdoc />
    protected override Task<ErrorResponse> GenerateResponse(BadHttpRequestException exception, HttpContext context) {
        return Task.FromResult(new ErrorResponse(DefaultErrorCodes.RequestRejected, Text(exception)));
    }

    static string Text(BadHttpRequestException rejection) {
        return rejection.StatusCode is StatusCodes.Status413PayloadTooLarge or StatusCodes.Status408RequestTimeout
                   ? rejection.Message
                   : "The request was rejected by the server";
    }
}
