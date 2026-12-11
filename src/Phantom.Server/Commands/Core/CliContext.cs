using Phantom.Server.Database;

namespace Phantom.Server.Commands.Core;

public class CliContext : IExecutionContext
{
    public User? SelectedUser { get; set; }
    public void Save() => JsonDb.Save();
}
