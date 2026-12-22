using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Inventory;

[GameRequest("/inventory/levelupharmonycube")]
public class LevelUpHarmonyCube : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqLevelUpHarmonyCube req = await ReadData<ReqLevelUpHarmonyCube>();
        User user = GetUser();

        ResLevelUpHarmonyCube response;
        try
        {
            lock (user)
            {
                response = Upgrade(user, req.Isn);
                JsonDb.Save();
            }
        }
        catch (BadHttpRequestException error)
        {
            ctx!.Response.StatusCode = error.StatusCode;
            return;
        }
        await WriteDataAsync(response);
    }

    private static ResLevelUpHarmonyCube Upgrade(User user, long cubeIsn)
    {
        ResLevelUpHarmonyCube response = new();

        DbItemData? harmonyCubeItem = user.Items.FirstOrDefault(x => x.Isn == cubeIsn && x.Count > 0);
        if (harmonyCubeItem == null)
        {
            throw new BadHttpRequestException("Harmony cube not found", 404);
        }

        if (!GameData.Instance.ItemHarmonyCubeTable.TryGetValue(harmonyCubeItem.ItemType, out ItemHarmonyCubeRecord? harmonyCubeData))
        {
            throw new BadHttpRequestException("Item is not a harmony cube", 400);
        }

        List<ItemHarmonyCubeLevelRecord> levelData = GameData.Instance.ItemHarmonyCubeLevelTable.Values
            .Where(x => x.LevelEnhanceId == harmonyCubeData.LevelEnhanceId)
            .OrderBy(x => x.Level)
            .ToList();

        ItemHarmonyCubeLevelRecord? currentLevelData = levelData.FirstOrDefault(x => x.Level == harmonyCubeItem.Level);
        if (currentLevelData == null)
        {
            throw new BadHttpRequestException("Current level data not found", 400);
        }

        int nextLevel = harmonyCubeItem.Level + 1;
        if (!levelData.Any(x => x.Level == nextLevel))
        {
            throw new BadHttpRequestException("No further upgrade is available for this harmony cube", 400);
        }

        // Each row specifies the cost of upgrading from that level.
        int requiredMaterialCount = currentLevelData.MaterialValue;
        int requiredMaterialId = currentLevelData.MaterialId;
        int requiredGold = currentLevelData.GoldValue;
        if (requiredMaterialCount <= 0 || requiredMaterialId <= 0 || requiredGold < 0)
        {
            throw new BadHttpRequestException("Invalid harmony cube upgrade cost", 400);
        }

        var materialStacks = user.Items.Where(x => x.ItemType == requiredMaterialId && x.Count > 0).ToList();
        if (materialStacks.Sum(x => (long)x.Count) < requiredMaterialCount)
        {
            throw new BadHttpRequestException($"Not enough materials. Required: {requiredMaterialCount} of item {requiredMaterialId}", 400);
        }

        if (user.GetCurrencyVal(CurrencyType.Gold) < requiredGold)
        {
            throw new BadHttpRequestException($"Not enough gold. Required: {requiredGold}", 400);
        }

        int remaining = requiredMaterialCount;
        foreach (var stack in materialStacks)
        {
            if (remaining == 0)
                break;

            int spent = Math.Min(stack.Count, remaining);
            stack.Count -= spent;
            remaining -= spent;
            // Include depleted stacks so the client removes them from its inventory.
            response.Items.Add(NetUtils.UserItemDataToNet(stack));
            if (stack.Count == 0)
                user.Items.Remove(stack);
        }

        user.Currency[CurrencyType.Gold] -= requiredGold;

        harmonyCubeItem.Level = nextLevel;
        harmonyCubeItem.Exp = 0; // Reset exp for the new level

        user.AddTrigger(Trigger.HarmonyCubeLevel, harmonyCubeItem.Level, harmonyCubeItem.ItemType);

        if (nextLevel == levelData[^1].Level)
        {
            user.AddTrigger(Trigger.HarmonyCubeLevelMax, 1, harmonyCubeItem.ItemType);
        }

        response.Items.Add(NetUtils.UserItemDataToNet(harmonyCubeItem));

        response.Currency = new NetUserCurrencyData
        {
            Type = (int)CurrencyType.Gold,
            Value = user.GetCurrencyVal(CurrencyType.Gold)
        };

        return response;
    }
}
