using System;
using System.IO;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc.Formatters;
using Pooshit.AspNetCore.Services.Errors.Exceptions;

namespace Pooshit.AspNetCore.Services.Formatters;

/// <summary>
/// input formatter using utf8-json to deserialize models
/// </summary>
public class JsonInputFormatter : InputFormatter {
        
    /// <summary>
    /// creates a new <see cref="JsonInputFormatter"/>
    /// </summary>
    public JsonInputFormatter() {
        SupportedMediaTypes.Add("application/json");
        SupportedMediaTypes.Add("text/json");
        SupportedMediaTypes.Add("application/*+json");
    }

    /// <summary>
    /// use full async operations
    /// </summary>
    public bool Async { get; set; }

    /// <summary>
    /// reject a missing or null body unless MVC allows empty input for the parameter
    /// </summary>
    public bool RequireBody { get; set; }

    /// <inheritdoc />
    protected override bool CanReadType(Type type) {
        return true;
    }

    /// <inheritdoc />
    public override Task<InputFormatterResult> ReadAsync(InputFormatterContext context) {
        return ReadRequestBodyAsync(context);
    }

    /// <inheritdoc />
    public override async Task<InputFormatterResult> ReadRequestBodyAsync(InputFormatterContext context) {
        bool bodyRequired = RequireBody && !context.TreatEmptyInputAsDefaultValue;
        if (bodyRequired && context.HttpContext.Features.Get<IHttpRequestBodyDetectionFeature>()?.CanHaveBody == false)
            throw new RequestBodyException(context.ModelType);

        object model;
        try {
            model = await ReadModel(context);
        }
        catch (Exception e) when (e is not (IOException or OperationCanceledException or OutOfMemoryException)) {
            throw new RequestBodyException(context.ModelType, e);
        }

        if (bodyRequired && model == null)
            throw new RequestBodyException(context.ModelType);

        return await InputFormatterResult.SuccessAsync(model);
    }

    async Task<object> ReadModel(InputFormatterContext context) {
        if (Async)
            return await Json.Json.ReadAsync(context.ModelType, context.HttpContext.Request.Body);

        await using MemoryStream memory=new();
        await context.HttpContext.Request.Body.CopyToAsync(memory);
        memory.Position = 0;
        // ReSharper disable once MethodHasAsyncOverload
        return Json.Json.Read(context.ModelType, memory);
    }
}