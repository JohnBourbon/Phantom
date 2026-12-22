using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Character.Counsel;

[GameRequest("/character/attractive/counsel")]
public class DoCounsel : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqCharacterCounsel req = await ReadData<ReqCharacterCounsel>();
        User user = GetUser();
        ResCharacterCounsel response;
        lock (user)
        {
            user.ResetDataIfNeeded();
            response = user.TryConsumeDailyCounsel(req.NameCode) ? PerformCounsel(user, req) : new();
        }

        await WriteDataAsync(response);
    }

    private ResCharacterCounsel PerformCounsel(User user, ReqCharacterCounsel req)
    {
        ResCharacterCounsel response = new();
        bool canCounselToday = user.CanCounselToday(req.NameCode);

        foreach (KeyValuePair<CurrencyType, long> currency in user.Currency)
        {
            response.Currencies.Add(new NetUserCurrencyData() { Type = (int)currency.Key, Value = currency.Value });
        }

        NetUserAttractiveData? currentBondInfo = user.BondInfo.FirstOrDefault(x => x.NameCode == req.NameCode);

        if (currentBondInfo != null)
        {
            int beforeLv = currentBondInfo.Lv;
            int beforeExp = currentBondInfo.Exp;

            currentBondInfo.CounseledCount++;
            if (!currentBondInfo.CounselDialogCompleteIds.Contains(req.CounselTid))
                currentBondInfo.CounselDialogCompleteIds.Add(req.CounselTid);
            currentBondInfo.CanCounselToday = canCounselToday;
            if (currentBondInfo.Lv < user.GetMaxAttractiveLevel(req.NameCode))
            {
                currentBondInfo.Exp += 100;
                UpdateAttractiveLevel(currentBondInfo);
            }

            // Outpost events can require a character's attractive level to be maxed
            if (currentBondInfo.Lv >= user.GetMaxAttractiveLevel(req.NameCode) &&
                !GameContext.Triggers.Any(t => t.UserId == user.ID && t.Type == Trigger.CharacterAttractiveLevelMax && t.ConditionId == req.NameCode))
            {
                user.AddTrigger(Trigger.CharacterAttractiveLevelMax, currentBondInfo.Lv, req.NameCode);
            }

            response.Attractive = currentBondInfo;
            response.Exp = new NetIncreaseExpData
            {
                NameCode = currentBondInfo.NameCode,
                BeforeLv = beforeLv,
                BeforeExp = beforeExp,
                CurrentLv = currentBondInfo.Lv,
                CurrentExp = currentBondInfo.Exp,
                GainExp = 100
            };
        }
        else
        {
            NetUserAttractiveData data = new()
            {
                NameCode = req.NameCode,
                Exp = 100,
                CounseledCount = 1,
                IsFavorites = false,
                CanCounselToday = canCounselToday,
                Lv = 1
            };
            data.CounselDialogCompleteIds.Add(req.CounselTid);
            UpdateAttractiveLevel(data);
            user.BondInfo.Add(data);
            response.Attractive = data;
            response.Exp = new NetIncreaseExpData
            {
                NameCode = data.NameCode,
                BeforeLv = 1,
                BeforeExp = 0,
                CurrentLv = 1,
                CurrentExp = 100,
                GainExp = 100
            };
        }

        user.AddTrigger(Trigger.CharacterCounsel, 1);
        JsonDb.Save();

        response.Attractive = AttractiveSnapshot.Create(user, response.Attractive);
        return response;
    }

    private void UpdateAttractiveLevel(NetUserAttractiveData attractiveData)
    {
        while (attractiveData.Lv < 40)
        {
            AttractiveLevelRecord? levelInfo = GameData.Instance.AttractiveLevelTable.FirstOrDefault(x => x.Value.AttractiveLevel == attractiveData.Lv).Value;

            if (levelInfo == null)
            {
                // No more level data
                break;
            }

            if (attractiveData.Exp >= levelInfo.AttractivePoint)
            {
                attractiveData.Exp -= levelInfo.AttractivePoint;
                attractiveData.Lv++;
            }
            else
            {
                break;
            }
        }
    }
}
