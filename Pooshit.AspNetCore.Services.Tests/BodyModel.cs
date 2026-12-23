using System;

namespace Pooshit.AspNetCore.Services.Tests;

/// <summary>request body of the test actions</summary>
public class BodyModel {

    /// <summary>numeric member</summary>
    public int Count { get; set; }

    /// <summary>enum member</summary>
    public BodyKind Kind { get; set; }

    /// <summary>array member</summary>
    public long[] Values { get; set; }

    /// <summary>abstract member</summary>
    public BodyPart Part { get; set; }

    /// <summary>member whose setter throws</summary>
    public string Guarded {
        get => null;
        set => throw new InvalidOperationException(value);
    }
}
