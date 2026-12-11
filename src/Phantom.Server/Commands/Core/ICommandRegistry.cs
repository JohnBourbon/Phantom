namespace Phantom.Server.Commands.Core;

public interface ICommandRegistry
{
    IReadOnlyList<IHandlerInfo> GetHandlers();
    IHandlerInfo? FindHandler(string name);
}
