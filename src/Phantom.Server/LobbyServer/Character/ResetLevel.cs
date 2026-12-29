using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Character;

[GameRequest("/character/growreset")]
public class ResetLevel : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqCharacterGrowReset>();
        var user = GetUser();
        ResCharacterGrowReset response;
        lock (user)
            response = Reset(user, request.Csn);

        await WriteDataAsync(response);
    }

    private static ResCharacterGrowReset Reset(User user, long csn)
    {
        var character = user.GetCharacterBySerialNumber(csn)
            ?? throw new BadHttpRequestException("Invalid character for level reset.");
        int oldLevel = character.Level;
        if (oldLevel >= 200)
            throw new BadHttpRequestException("This character's level cannot be reset.");

        if (oldLevel > 1)
        {
            var data = GameData.Instance.GetCharacterLevelUpData();
            long credit = 0;
            long battleData = 0;
            long coreDust = 0;
            for (int level = 1; level < oldLevel; level++)
            {
                if (!data.TryGetValue(level, out var cost))
                    throw new BadHttpRequestException("Missing character level reset cost.");
                credit += cost.Gold;
                battleData += cost.CharacterExp;
                coreDust += cost.CharacterExp2;
            }

            var oldCurrency = user.Currency;
            user.Currency = new(oldCurrency);
            try
            {
                user.AddCurrency(CurrencyType.Gold, credit);
                user.AddCurrency(CurrencyType.CharacterExp, battleData);
                user.AddCurrency(CurrencyType.CharacterExp2, coreDust);
                character.Level = 1;
                JsonDb.Save();
            }
            catch
            {
                character.Level = oldLevel;
                user.Currency = oldCurrency;
                throw;
            }
        }

        // There are no slot updates in the reset response. Keep registrations even at level 1.
        var response = new ResCharacterGrowReset
        {
            Character = new NetUserCharacterDefaultData
            {
                CostumeId = character.CostumeId,
                Csn = character.Csn,
                Lv = character.Level,
                Skill1Lv = character.Skill1Lvl,
                Skill2Lv = character.Skill2Lvl,
                UltiSkillLv = character.UltimateLevel,
                Grade = character.Grade,
                Tid = character.Tid
            },
            SynchroLv = user.GetSynchroLevel()
        };
        response.SynchroStandardCharacters.AddRange(user.GetSynchroStandardCharacters()
            .Select(standard => (long)standard.Csn));
        response.Currencies.AddRange(user.Currency.Select(currency =>
            new NetUserCurrencyData { Type = (int)currency.Key, Value = currency.Value }));
        return response;
    }
}
