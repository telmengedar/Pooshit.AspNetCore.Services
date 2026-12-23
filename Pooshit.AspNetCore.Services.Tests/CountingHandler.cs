using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Pooshit.AspNetCore.Services.Errors.Handlers;

namespace Pooshit.AspNetCore.Services.Tests;

/// <summary>error handler which counts the dispatches it receives</summary>
/// <param name="exceptionType">type of exception to handle</param>
public class CountingHandler(Type exceptionType) : IErrorHandler {
    int count;

    /// <inheritdoc />
    public Type ExceptionType => exceptionType;

    /// <summary>number of handled errors</summary>
    public int Count => count;

    /// <inheritdoc />
    public Task HandleError(Exception error, HttpResponse response, bool responseavailable) {
        Interlocked.Increment(ref count);
        return Task.CompletedTask;
    }
}
