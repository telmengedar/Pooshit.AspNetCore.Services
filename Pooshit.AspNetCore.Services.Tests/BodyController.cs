using Microsoft.AspNetCore.Mvc;

namespace Pooshit.AspNetCore.Services.Tests;

/// <summary>actions taking a body, with api controller behaviour</summary>
[ApiController]
[Route("api")]
public class BodyController : ControllerBase {

    /// <summary>takes an array</summary>
    /// <param name="values">array read from the body</param>
    [HttpPost("array")]
    [ProducesResponseType(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(413)]
    [ProducesResponseType(415)]
    public void PostArray([FromBody] long[] values) {
    }
}
