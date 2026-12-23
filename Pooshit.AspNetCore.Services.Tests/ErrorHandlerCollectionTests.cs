using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using Microsoft.Extensions.Logging;
using Moq;
using NUnit.Framework;
using Pooshit.AspNetCore.Services.Errors;

namespace Pooshit.AspNetCore.Services.Tests;

/// <summary>handler lookup under concurrent requests</summary>
[TestFixture, Parallelizable]
public class ErrorHandlerCollectionTests {
    const int ROUNDS = 30;
    const int THREADS = 8;
    const int TYPES = 400;

    /// <summary>concurrent first dispatches of derived exception types all reach the base handler</summary>
    [Test, Parallelizable]
    public void HandleError_ConcurrentDerivedTypes_UsesBaseHandler() {
        Exception[] errors = typeof(object).Assembly.GetExportedTypes()
                                           .Where(type => type.IsClass && !type.IsAbstract && !type.IsGenericType)
                                           .Take(TYPES)
                                           .Select(type => (Exception)Activator.CreateInstance(typeof(DerivedException<>).MakeGenericType(type)))
                                           .ToArray();
        Assert.That(errors.Select(error => error.GetType()).Distinct().Count(), Is.EqualTo(TYPES));

        for (int round = 0; round < ROUNDS; ++round) {
            CountingHandler handler = new(typeof(InvalidOperationException));
            ErrorHandlerCollection collection = new(Mock.Of<ILogger<ErrorHandlerCollection>>(), [handler]);
            ConcurrentQueue<Exception> failures = new();
            Barrier start = new(THREADS);
            Thread[] threads = Enumerable.Range(0, THREADS)
                                         .Select(_ => new Thread(() => {
                                             start.SignalAndWait();
                                             try {
                                                 foreach (Exception error in errors)
                                                     collection.HandleError(error, null, false);
                                             }
                                             catch (Exception e) {
                                                 failures.Enqueue(e);
                                             }
                                         }) { IsBackground = true })
                                         .ToArray();

            foreach (Thread thread in threads)
                thread.Start();
            foreach (Thread thread in threads)
                Assert.That(thread.Join(TimeSpan.FromSeconds(10)), Is.True);

            Assert.That(failures, Is.Empty);
            Assert.That(handler.Count, Is.EqualTo(THREADS * TYPES));
        }
    }
}
