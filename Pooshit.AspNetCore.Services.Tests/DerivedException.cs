using System;

namespace Pooshit.AspNetCore.Services.Tests;

/// <summary>exception type which is distinct per type argument</summary>
/// <typeparam name="T">type which makes the exception type distinct</typeparam>
public class DerivedException<T> : InvalidOperationException;
