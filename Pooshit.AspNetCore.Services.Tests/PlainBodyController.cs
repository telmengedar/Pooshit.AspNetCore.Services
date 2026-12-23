using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace Pooshit.AspNetCore.Services.Tests;

/// <summary>actions taking a body, without api controller behaviour</summary>
/// <param name="receiver">receives the bound models</param>
[Route("plain")]
public class PlainBodyController(IBodyReceiver receiver) : ControllerBase {

    /// <summary>takes an object</summary>
    /// <param name="model">object read from the body</param>
    [HttpPost("object")]
    [ProducesResponseType(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(413)]
    [ProducesResponseType(415)]
    public void PostObject([FromBody] BodyModel model) => receiver.Receive(model);

    /// <summary>takes an explicitly optional object</summary>
    /// <param name="model">object read from the body, if any</param>
    [HttpPost("allowed")]
    [ProducesResponseType(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(413)]
    [ProducesResponseType(415)]
    public void PostAllowed([FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] BodyModel model) => receiver.Receive(model);

    /// <summary>takes an object with a default value</summary>
    /// <param name="model">object read from the body, if any</param>
    [HttpPost("defaulted")]
    [ProducesResponseType(200)]
    [ProducesResponseType(400)]
    [ProducesResponseType(413)]
    [ProducesResponseType(415)]
    public void PostDefaulted([FromBody] BodyModel model = null) => receiver.Receive(model);
}
