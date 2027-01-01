using Phantom.Server.Database;
using Phantom.Server.LobbyServer.Gacha;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Inventory;

[GameRequest("/inventory/get")]
public class GetInventoryData : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetInventoryData>();
        User user = GetUser();

        ResGetInventoryData response = new();
        lock (user)
        {
            if (StepUpRecruitment.RestoreMissingRewards(user))
                JsonDb.Save();
            HarmonyCubeSnapshot.AddTo(user, response.HarmonyCubes, response.ArenaHarmonyCubes);
            response.Items.AddRange(user.Items.Select(NetUtils.ToNet));
        }


        // Add all equipment awakenings
        foreach (EquipmentAwakeningData awakening in user.EquipmentAwakenings)
        {
            response.Awakenings.Add(new NetEquipmentAwakening()
            {
                Isn = awakening.Isn,
                Option = awakening.Option
            });
        }
        // TODO:  UserRedeems

        await WriteDataAsync(response);
    }
}
