using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using Pooshit.AspNetCore.Services.Errors.Exceptions;
using Pooshit.AspNetCore.Services.Loggers;

namespace Pooshit.AspNetCore.Services.Tests;

/// <summary>members written by the json loggers</summary>
[TestFixture, NonParallelizable]
public class LoggerNullMemberTests {

    /// <summary>an entry without exception has no exception member</summary>
    /// <param name="providerType">provider of the logger</param>
    [NonParallelizable]
    [TestCase(typeof(JsonLoggerProvider))]
    [TestCase(typeof(JsonTaskLoggerProvider))]
    public void Log_NoException_OmitsExceptionMember(Type providerType) {
        Dictionary<string, object> entry = WriteEntry(providerType, "text", null);

        Assert.That(entry.Keys, Is.EquivalentTo(new[] { "severity", "time", "module", "message" }));
    }

    /// <summary>a missing message is not written</summary>
    /// <param name="providerType">provider of the logger</param>
    [NonParallelizable]
    [TestCase(typeof(JsonLoggerProvider))]
    [TestCase(typeof(JsonTaskLoggerProvider))]
    public void Log_NoMessage_OmitsMessageMember(Type providerType) {
        Dictionary<string, object> entry = WriteEntry(providerType, null, null);

        Assert.That(entry.Keys, Is.EquivalentTo(new[] { "severity", "time", "module" }));
    }

    /// <summary>a log exception without structure and cause adds no members</summary>
    /// <param name="providerType">provider of the logger</param>
    [NonParallelizable]
    [TestCase(typeof(JsonLoggerProvider))]
    [TestCase(typeof(JsonTaskLoggerProvider))]
    public void Log_EmptyLogException_OmitsErrorAndExceptionMembers(Type providerType) {
        Dictionary<string, object> entry = WriteEntry(providerType, "text", new LogException("failure", null, null));

        Assert.That(entry.Keys, Is.EquivalentTo(new[] { "severity", "time", "module", "message" }));
    }

    /// <summary>null values of the error structure and its nested dictionaries are not written</summary>
    /// <param name="providerType">provider of the logger</param>
    [NonParallelizable]
    [TestCase(typeof(JsonLoggerProvider))]
    [TestCase(typeof(JsonTaskLoggerProvider))]
    public void Log_NullValuesInErrorStructure_OmitsThem(Type providerType) {
        Dictionary<string, object> structure = new() {
                                                         ["kept"] = "a",
                                                         ["gone"] = null,
                                                         ["nested"] = new Dictionary<string, object> { ["inner"] = "b", ["innergone"] = null }
                                                     };

        Dictionary<string, object> entry = WriteEntry(providerType, "text", new LogException("failure", new InvalidOperationException(), structure));

        Dictionary<string, object> error = (Dictionary<string, object>)entry["error"];
        Assert.That(entry.Keys, Is.EquivalentTo(new[] { "severity", "time", "module", "message", "error", "exception" }));
        Assert.That(error.Keys, Is.EquivalentTo(new[] { "kept", "nested" }));
        Assert.That(((Dictionary<string, object>)error["nested"]).Keys, Is.EquivalentTo(new[] { "inner" }));
    }

    static Dictionary<string, object> WriteEntry(Type providerType, string message, Exception exception) {
        using ILoggerProvider provider = (ILoggerProvider)Activator.CreateInstance(providerType);
        ILogger logger = provider.CreateLogger("Some.Category");
        TextWriter console = Console.Out;
        StringWriter output = new();

        try {
            Console.SetOut(output);
            logger.Log(LogLevel.Error, default, message, exception, (state, _) => state);
        }
        finally {
            Console.SetOut(console);
        }

        return Json.Json.Read<Dictionary<string, object>>(output.ToString());
    }
}
