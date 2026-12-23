using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using NUnit.Framework;
using Pooshit.AspNetCore.Services.Loggers;

namespace Pooshit.AspNetCore.Services.Tests;

/// <summary>console output of the task logger.</summary>
[TestFixture, NonParallelizable]
public class JsonTaskLoggerTests {
    /// <summary>every entry of concurrent calls on several loggers is printed.</summary>
    [Test, NonParallelizable, Description("No entry is lost or repeated; runs alone because it redirects the process-wide console.")]
    public void Log_ConcurrentCallsOnSeveralLoggers_PrintsEveryEntryOnce() {
        using JsonTaskLoggerProvider provider = new();
        ILogger[] loggers = [provider.CreateLogger("Some.First"), provider.CreateLogger("Some.Second")];
        string marker = Guid.NewGuid().ToString("N");
        string[] expected = Enumerable.Range(0, 200).Select(index => $"{marker} {index}").ToArray();
        TextWriter console = Console.Out;
        StringWriter output = new();

        try {
            Console.SetOut(output);
            Parallel.For(0, expected.Length, index => loggers[index % loggers.Length].LogWarning(expected[index]));
        }
        finally {
            Console.SetOut(console);
        }

        Dictionary<string, object>[] entries = output.ToString()
                                                     .Split('\n', StringSplitOptions.RemoveEmptyEntries)
                                                     .Where(line => line.Contains(marker))
                                                     .Select(line => Json.Json.Read<Dictionary<string, object>>(line))
                                                     .ToArray();

        Assert.That(entries.Select(entry => entry["message"]), Is.EquivalentTo(expected));
        Assert.That(entries.Select(entry => entry["severity"]), Is.All.EqualTo("WARNING"));
        Assert.That(entries.Select(entry => entry["module"]).Distinct(), Is.EquivalentTo(new[] { "First", "Second" }));
    }
}
