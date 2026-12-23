using System;

namespace Pooshit.AspNetCore.Services.Errors.Exceptions;

/// <summary>
/// exception thrown when a request body is missing or can not be converted to the expected type
/// </summary>
public class RequestBodyException : FormatException {

    /// <summary>
    /// creates a new <see cref="RequestBodyException"/> for a missing body
    /// </summary>
    /// <param name="modelType">type the body was expected to contain</param>
    public RequestBodyException(Type modelType)
        : base("A request body is required") {
        ModelType = modelType;
    }

    /// <summary>
    /// creates a new <see cref="RequestBodyException"/> for a body which could not be converted
    /// </summary>
    /// <param name="modelType">type the body was expected to contain</param>
    /// <param name="innerException">error raised while converting the body</param>
    public RequestBodyException(Type modelType, Exception innerException)
        : base("The request body could not be read", innerException) {
        ModelType = modelType;
    }

    /// <summary>
    /// type the body was expected to contain
    /// </summary>
    public Type ModelType { get; }
}
