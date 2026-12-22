using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Character;

[GameRequest("/character/levelup")]
public class LevelUp : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqCharacterLevelUp req = await ReadData<ReqCharacterLevelUp>();
        User user = GetUser();
        ResCharacterLevelUp response = new();
        Dictionary<int, CharacterLevelRecord> data = GameData.Instance.GetCharacterLevelUpData();

        foreach (CharacterModel item in user.Characters.ToArray())
        {
            if (item.Csn == req.Csn)
            {
                if (req.Lv <= item.Level)
                    break;

                int requiredCredit = 0;
                int requiredBattleData = 0;
                int requiredCoreDust = 0;
                for (int i = item.Level; i < req.Lv; i++)
                {
                    CharacterLevelRecord levelUpData = data[i];
                    requiredCredit += levelUpData.Gold;
                    requiredBattleData += levelUpData.CharacterExp;
                    requiredCoreDust += levelUpData.CharacterExp2;
                }

                if (user.CanSubtractCurrency(CurrencyType.Gold, requiredCredit) &&
                    user.CanSubtractCurrency(CurrencyType.CharacterExp, requiredBattleData) &&
                    user.CanSubtractCurrency(CurrencyType.CharacterExp2, requiredCoreDust))
                {
                    user.SubtractCurrency(CurrencyType.Gold, requiredCredit);
                    user.SubtractCurrency(CurrencyType.CharacterExp, requiredBattleData);
                    user.SubtractCurrency(CurrencyType.CharacterExp2, requiredCoreDust);
                    item.Level = req.Lv;
                }
                else
                {
                    Logging.WriteLine("ERROR: Not enough currency for upgrade", LogType.WarningAntiCheat);
                    return;
                }

                response.Character = new()
                {
                    CostumeId = item.CostumeId,
                    Csn = item.Csn,
                    Lv = item.Level,
                    Skill1Lv = item.Skill1Lvl,
                    Skill2Lv = item.Skill2Lvl,
                    UltiSkillLv = item.UltimateLevel,
                    Grade = item.Grade,
                    Tid = item.Tid
                };
                List<CharacterModel> highestLevelCharacters = [.. user.Characters.OrderByDescending(x => x.Level).Take(5)];

                response.SynchroLv = user.GetSynchroLevel();

                foreach (CharacterModel? c in highestLevelCharacters)
                {
                    response.SynchroStandardCharacters.Add(c.Csn);
                }

                foreach (KeyValuePair<CurrencyType, long> currency in user.Currency)
                {
                    response.Currencies.Add(new NetUserCurrencyData() { Type = (int)currency.Key, Value = currency.Value });
                }

                break;
            }
        }

        if (response.Character != null)
        {
            user.AddTrigger(Trigger.CharacterLevelUpCount, 1);
            JsonDb.Save();
            ReportHighestLevel(user, GameContext);
        }

        await WriteDataAsync(response);
    }

    internal static void ReportHighestLevel(User user, GameContext context)
    {
        lock (user)
        {
            int highestLevel = user.Characters.Select(character => character.Level).DefaultIfEmpty().Max();
            int recordedLevel = GetRecordedHighestLevel(user, context);
            if (highestLevel > recordedLevel)
                user.AddTrigger(Trigger.CharacterLevelMax, highestLevel);
        }
    }

    internal static int GetRecordedHighestLevel(User user, GameContext context) =>
        context.Triggers.Where(trigger => trigger.UserId == user.ID &&
            trigger.Type == Trigger.CharacterLevelMax && trigger.ConditionId == 0)
            .Max(trigger => (int?)trigger.Value) ?? 0;
}
