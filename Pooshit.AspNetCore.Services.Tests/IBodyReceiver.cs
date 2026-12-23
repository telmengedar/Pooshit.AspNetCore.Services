namespace Pooshit.AspNetCore.Services.Tests;

/// <summary>receives the models the test actions were called with</summary>
public interface IBodyReceiver {

    /// <summary>records a bound model</summary>
    /// <param name="model">model the action received</param>
    void Receive(object model);
}
