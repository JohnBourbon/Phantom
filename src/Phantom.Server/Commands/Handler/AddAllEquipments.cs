using Phantom.Server.Utils;
using Phantom.Server.Commands.Core;
using Phantom.Server.Commands.Binding;

namespace Phantom.Server.Commands.Handler;

public class AddAllEquipmentsParameter : ICommandParameters
{
    static ParameterDescriptor[] ICommandParameters.Descriptors => [
        Param.Int(0, "amount1", "Amount of FavoriteItems to add", true),
        Param.Int(1, "amount2", "Amount of consumables to add", true),
        Param.Int(2, "amount3", "Amount of T9 equipment to add", true),
    ];

    public int Amount1 { get; init; }
    public int Amount2 { get; init; }
    public int Amount3 { get; init; }
}

public class AddAllEquipmentsHandler(IExecutionContext context) : BaseHandler<AddAllEquipmentsParameter>(context)
{
    public override string Name => "add-all-equipments";
    public override string Description => "Adds all FavoriteItem, consumables and T9 equipment";

    protected async override Task<HandleResult> ExecuteAsync(AddAllEquipmentsParameter parameters)
    {
        if (context.SelectedUser == null)
            return new HandleResult(false, "No user selected");

        int amount1 = parameters.Amount1, amount2 = parameters.Amount2, amount3 = parameters.Amount3;
        // The GM Tools button sends no amounts: give one of each collectible, 100 of each
        // consumable and spare body, and one set of T9 gear, instead of silently adding nothing.
        if (amount1 <= 0 && amount2 <= 0 && amount3 <= 0)
        {
            amount1 = 1;
            amount2 = 100;
            amount3 = 1;
        }
        var rsp = AdminCommands.AddAllEq(context.SelectedUser, amount1, amount2, amount3);
        return rsp.ok
            ? new HandleResult(true, "All equipment added successfully")
            : new HandleResult(false, rsp.error);
    }
}
