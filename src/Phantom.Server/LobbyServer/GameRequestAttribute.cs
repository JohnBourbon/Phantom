namespace Phantom.Server.LobbyServer;

/// <summary>
/// Represents that this class handles a message
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public class GameRequestAttribute(string url, params string[] aliases) : Attribute
{
    public string Url { get; set; } = url;
    public string[] Aliases { get; } = aliases;
}
