using System.Net;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Pooshit.AspNetCore.Services.Errors.Exceptions;

namespace Pooshit.AspNetCore.Services.Errors.Handlers;

/// <summary>
/// handles <see cref="RequestBodyException"/>s
/// </summary>
public class RequestBodyHandler : ErrorHandler<RequestBodyException> {

    /// <summary>
    /// creates a new <see cref="RequestBodyHandler"/>
    /// </summary>
    /// <param name="logger">access to logging</param>
    public RequestBodyHandler(ILogger<RequestBodyHandler> logger)
        : base(logger) {
    }

    /// <inheritdoc />
    protected override void LogError(ILogger errorlogger, RequestBodyException error, HttpContext context) {
        errorlogger.LogWarning("Unusable request body on {Method} {Endpoint} ({Length} bytes declared): {Message}, target {Target}, cause {Cause}",
                               context.Request.Method, context.GetEndpoint()?.DisplayName, context.Request.ContentLength,
                               error.Message, error.ModelType.Name, error.InnerException?.GetType().Name);
    }

    /// <inheritdoc />
    protected override HttpStatusCode HttpStatus(RequestBodyException exception) => HttpStatusCode.BadRequest;

    /// <inheritdoc />
    protected override Task<ErrorResponse> GenerateResponse(RequestBodyException exception, HttpContext context) {
        return Task.FromResult(new ErrorResponse(DefaultErrorCodes.BadParameter, exception.Message));
    }
}
