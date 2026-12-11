using Phantom.Server.Utils;
using Phantom.Server.Commands.Core;
using Phantom.Server.Commands.Binding;

namespace Phantom.Server.Commands.Handler;

public class UnlockAllSkillCutscenesParameter : ICommandParameters
{
    static ParameterDescriptor[] ICommandParameters.Descriptors => [];
}

public class UnlockAllSkillCutscenesHandler(IExecutionContext context) : BaseHandler<UnlockAllSkillCutscenesParameter>(context)
{
    public override string Name => "unlock-all-skill-cutscenes";
    public override string Description => "Raise owned Nikkes to the limit break their skill cutscene needs";

    protected async override Task<HandleResult> ExecuteAsync(UnlockAllSkillCutscenesParameter parameters)
    {
        if (context.SelectedUser == null)
            return new HandleResult(false, "No user selected");

        var rsp = AdminCommands.UnlockAllSkillCutscenes(context.SelectedUser);
        return rsp.ok
            ? new HandleResult(true, rsp.error)
            : new HandleResult(false, rsp.error);
    }
}
