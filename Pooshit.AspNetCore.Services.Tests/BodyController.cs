using System;
using Microsoft.AspNetCore.Mvc;

namespace Pooshit.AspNetCore.Services.Tests;

/// <summary>actions taking a body, with api controller behaviour</summary>
/// <param name="receiver">receives the bound models</param>
[ApiController]
[Route("api")]
public class BodyController(IBodyReceiver receiver) : ControllerBase {

    /// <summary>takes an object</summary>
    /// <param name="model">object read from the body</param>
    [HttpPost("object")]
    [ProducesResponseType(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(413)]
    [ProducesResponseType(415)]
    public void PostObject([FromBody] BodyModel model) => receiver.Receive(model);

    /// <summary>takes an array</summary>
    /// <param name="values">array read from the body</param>
    [HttpPost("array")]
    [ProducesResponseType(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(413)]
    [ProducesResponseType(415)]
    public void PostArray([FromBody] long[] values) => receiver.Receive(values);

    /// <summary>takes a value type</summary>
    /// <param name="number">number read from the body</param>
    [HttpPost("number")]
    [ProducesResponseType(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(413)]
    [ProducesResponseType(415)]
    public void PostNumber([FromBody] long number) => receiver.Receive(number);

    /// <summary>fails after the body was read</summary>
    /// <param name="model">object read from the body</param>
    [HttpPost("fail")]
    [ProducesResponseType(400)]
    [ProducesResponseType(413)]
    [ProducesResponseType(415)]
    [ProducesResponseType(500)]
    public void PostFail([FromBody] BodyModel model) => throw new FormatException("stored data is broken");
}
