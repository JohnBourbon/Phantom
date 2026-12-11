namespace Phantom.Server.LobbyServer;

/// <summary>
/// Represents that this class handles a message
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public class GameRequestAttribute(string url) : Attribute
{
    public string Url { get; set; } = url;
}
