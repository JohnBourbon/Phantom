using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Character.Counsel;

[GameRequest("/character/counsel/quick")]
public class QuickCounsel : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqCharacterQuickCounsel req = await ReadData<ReqCharacterQuickCounsel>();
        User user = GetUser();
        ResCharacterQuickCounsel response;
        lock (user)
        {
            user.ResetDataIfNeeded();
            response = user.TryConsumeDailyCounsel(req.NameCode) ? PerformCounsel(user, req) : new();
        }

        await WriteDataAsync(response);
    }

    private ResCharacterQuickCounsel PerformCounsel(User user, ReqCharacterQuickCounsel req)
    {
        ResCharacterQuickCounsel response = new();
        bool canCounselToday = user.CanCounselToday(req.NameCode);

        foreach (KeyValuePair<CurrencyType, long> currency in user.Currency)
        {
            response.Currencies.Add(new NetUserCurrencyData() { Type = (int)currency.Key, Value = currency.Value });
        }

        NetUserAttractiveData? bondInfo = user.BondInfo.FirstOrDefault(x => x.NameCode == req.NameCode);

        if (bondInfo != null)
        {
            int beforeLv = bondInfo.Lv;
            int beforeExp = bondInfo.Exp;

            bondInfo.CounseledCount++;
            bondInfo.CanCounselToday = canCounselToday;
            if (bondInfo.Lv < user.GetMaxAttractiveLevel(req.NameCode))
            {
                bondInfo.Exp += 100;
                UpdateAttractiveLevel(bondInfo);
            }

            response.Attractive = bondInfo;
            response.Exp = new NetIncreaseExpData
            {
                NameCode = bondInfo.NameCode,
                BeforeLv = beforeLv,
                BeforeExp = beforeExp,
                CurrentLv = bondInfo.Lv,
                CurrentExp = bondInfo.Exp,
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
            AttractiveLevelRecord? levelInfo = GameData.Instance.AttractiveLevelTable.Values.FirstOrDefault(x => x.AttractiveLevel == attractiveData.Lv);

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
