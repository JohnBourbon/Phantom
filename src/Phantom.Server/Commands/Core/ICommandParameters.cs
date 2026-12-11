using Phantom.Server.Commands.Binding;

namespace Phantom.Server.Commands.Core;

public interface ICommandParameters
{
    static abstract ParameterDescriptor[] Descriptors { get; }
}
