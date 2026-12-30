using System.Net.Http;

namespace Pooshit.AspNetCore.Services.Tests;

/// <summary>source of the answer a gateway passes through</summary>
public interface IUpstream {

    /// <summary>answer of the upstream service</summary>
    /// <returns>message to pass through</returns>
    HttpResponseMessage Read();
}
