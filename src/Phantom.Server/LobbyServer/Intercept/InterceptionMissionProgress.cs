using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.Intercept;

internal static class InterceptionMissionProgress
{
    public static void AddClearProgress(User user, int count, int? interceptType = null, bool metClearCondition = true)
    {
        if (count <= 0)
        {
            return;
        }

        user.AddTrigger(Trigger.InterceptClear, count);

        if (!metClearCondition || interceptType is null)
        {
            return;
        }

        user.AddTrigger(interceptType is 0 or 1
            ? Trigger.InterceptNormalClearWithCondition
            : Trigger.InterceptSpecialClearWithCondition, count);
    }
}
