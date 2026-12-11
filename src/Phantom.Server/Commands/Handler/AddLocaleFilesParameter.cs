using Phantom.Server.Database;
using Phantom.Server.Utils;
using Phantom.Server.Commands.Core;
using Phantom.Server.Commands.Binding;

namespace Phantom.Server.Commands.Handler;

public class AddLocaleFilesParameter : ICommandParameters
{
    static ParameterDescriptor[] ICommandParameters.Descriptors => [
        Param.String(0, "localedir", "Folder that has decrypted locale files"),
    ];

    public string LocaleDir { get; init; }
}

public class AddLocaleFilesHandler(IExecutionContext context) : BaseHandler<AddLocaleFilesParameter>(context)
{
    public override string Name => "add-locale";
    public override string Description => "Select path that has decrypted locale files";

    protected async override Task<HandleResult> ExecuteAsync(AddLocaleFilesParameter parameters)
    {
        var rsp = AdminCommands.AddLocaleFiles(parameters.LocaleDir);
        JsonDb.Save();
        return rsp.ok
            ? new HandleResult(true, $"Locale Files added successfully")
            : new HandleResult(false, rsp.error);
    }
}
