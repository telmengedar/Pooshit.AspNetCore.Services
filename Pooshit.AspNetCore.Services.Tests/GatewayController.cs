using System.Net.Http;
using Microsoft.AspNetCore.Mvc;

namespace Pooshit.AspNetCore.Services.Tests;

/// <summary>action passing an upstream answer through</summary>
/// <param name="upstream">source of the answer</param>
[ApiController]
[Route("gateway")]
public class GatewayController(IUpstream upstream) : ControllerBase {

    /// <summary>passes the upstream answer through</summary>
    /// <returns>answer of the upstream service</returns>
    [HttpGet]
    [ProducesResponseType(200)]
    [ProducesResponseType(204)]
    [ProducesResponseType(206)]
    [ProducesResponseType(500)]
    public HttpResponseMessage Get() => upstream.Read();
}
