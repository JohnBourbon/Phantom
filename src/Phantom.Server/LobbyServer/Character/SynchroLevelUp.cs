using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Character;

[GameRequest("/character/SynchroDevice/LevelUp")]
public class SynchroLevelUp : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqSynchroLevelUp>();
        User user = GetUser();
        ResSynchroLevelUp response = new();

        lock (user)
        {
            Upgrade(user, user.SynchroDeviceLevel + 1);
            response.SynchroLv = user.GetSynchroLevel();
            foreach (var currency in user.Currency)
                response.Currencies.Add(new NetUserCurrencyData { Type = (int)currency.Key, Value = currency.Value });
        }

        await WriteDataAsync(response);
    }

    internal static void Upgrade(User user, int requestedLevel)
    {
        if (!user.SynchroDeviceUpgraded)
            return;

        int startingLevel = user.SynchroDeviceLevel;
        int target = Math.Min(requestedLevel, user.GetSynchroMaxLevel());
        var levels = GameData.Instance.GetCharacterLevelUpData();
        long gold = 0;
        long battleData = 0;
        long coreDust = 0;
        int current = startingLevel;
        while (current < target && levels.TryGetValue(current + 1, out var cost))
        {
            gold += cost.Gold;
            battleData += cost.CharacterExp;
            coreDust += cost.CharacterExp2;
            current++;
        }

        if (current == startingLevel ||
            !user.CanSubtractCurrency(CurrencyType.Gold, gold) ||
            !user.CanSubtractCurrency(CurrencyType.CharacterExp, battleData) ||
            !user.CanSubtractCurrency(CurrencyType.CharacterExp2, coreDust))
            return;

        user.SubtractCurrency(CurrencyType.Gold, gold);
        user.SubtractCurrency(CurrencyType.CharacterExp, battleData);
        user.SubtractCurrency(CurrencyType.CharacterExp2, coreDust);
        user.SynchroDeviceLevel = current;
        user.AddTrigger(Trigger.CharacterLevelUpCount, current - startingLevel);
        JsonDb.Save();
    }
}
