using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Character.Counsel;

[GameRequest("/character/attractive/present")]
public class Present : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqCharacterPresent req = await ReadData<ReqCharacterPresent>();
        User user = GetUser();

        ResCharacterPresent? response;
        lock (user)
            response = GivePresents(user, req);

        if (response != null)
            await WriteDataAsync(response);
    }

    private ResCharacterPresent? GivePresents(User user, ReqCharacterPresent req)
    {
        ResCharacterPresent response = new();

        NetUserAttractiveData? bondInfo = user.BondInfo.FirstOrDefault(x => x.NameCode == req.NameCode);
        if (bondInfo == null)
        {
            return null;
        }

        int totalExpGained = 0;
        int presentsUsed = 0;
        var updatedItems = new Dictionary<long, DbItemData>();
        CharacterRecord? characterRecord = GameData.Instance.CharacterTable.Values.FirstOrDefault(x => x.NameCode == req.NameCode);

        foreach (NetItemData item in req.Items)
        {
            ItemMaterialRecord? materialInfo = GameData.Instance.itemMaterialTable.GetValueOrDefault(item.Tid);
            if (item.Count > 0 && materialInfo != null && materialInfo.ItemSubType == ItemSubType.AttractiveMaterial)
            {
                var stacks = user.Items
                    .Where(stack => stack.ItemType == item.Tid && stack.Count > 0)
                    .OrderByDescending(stack => stack.Isn == item.Isn)
                    .ToArray();
                if (stacks.Sum(stack => (long)stack.Count) < item.Count)
                    continue;

                int expGained = materialInfo.ItemValue * item.Count;

                if (characterRecord != null)
                {
                    if (materialInfo.MaterialType == MaterialType.Corporation)
                    {
                        string corporation = materialInfo.NameLocalkey.Split('_')[2];
                        if (corporation.Equals(characterRecord.Corporation.ToString(), StringComparison.OrdinalIgnoreCase))
                        {
                            expGained *= 5;
                        }
                    }
                    else if (materialInfo.MaterialType == MaterialType.Squad)
                    {
                        string squad = materialInfo.NameLocalkey.Split('_')[2];
                        if (squad.Equals(characterRecord.Squad.ToString(), StringComparison.OrdinalIgnoreCase))
                        {
                            expGained *= 3;
                        }
                    }
                }

                totalExpGained += expGained;
                presentsUsed += item.Count;
                int remaining = item.Count;
                foreach (var stack in stacks)
                {
                    int consumed = Math.Min(stack.Count, remaining);
                    stack.Count -= consumed;
                    remaining -= consumed;
                    updatedItems[stack.Isn] = stack;
                    if (stack.Count == 0)
                        user.Items.Remove(stack);
                    if (remaining == 0)
                        break;
                }
            }
        }

        int beforeLv = bondInfo.Lv;
        int beforeExp = bondInfo.Exp;

        if (bondInfo.Lv < user.GetMaxAttractiveLevel(req.NameCode))
        {
            bondInfo.Exp += totalExpGained;
            UpdateAttractiveLevel(bondInfo);
        }

        // Outpost events can require a character's attractive level to be maxed
        if (bondInfo.Lv >= user.GetMaxAttractiveLevel(req.NameCode) &&
            !GameContext.Triggers.Any(t => t.UserId == user.ID && t.Type == Trigger.CharacterAttractiveLevelMax && t.ConditionId == req.NameCode))
        {
            user.AddTrigger(Trigger.CharacterAttractiveLevelMax, bondInfo.Lv, req.NameCode);
        }

        lock (user)
        {
            user.ResetDataIfNeeded();
            response.Attractive = bondInfo.Clone();
            response.Attractive.CanCounselToday = user.CanCounselToday(req.NameCode);
        }
        response.Exp = new NetIncreaseExpData
        {
            NameCode = bondInfo.NameCode,
            BeforeLv = beforeLv,
            BeforeExp = beforeExp,
            CurrentLv = bondInfo.Lv,
            CurrentExp = bondInfo.Exp,
            GainExp = totalExpGained
        };

        response.Items.AddRange(updatedItems.Values.Select(NetUtils.UserItemDataToNet));
        if (presentsUsed > 0)
            user.AddTrigger(Trigger.CharacterAttractivePresent, presentsUsed);

        JsonDb.Save();

        return response;
    }

    private void UpdateAttractiveLevel(NetUserAttractiveData attractiveData)
    {
        while (attractiveData.Lv < 40)
        {
            AttractiveLevelRecord? levelInfo = GameData.Instance.AttractiveLevelTable.Values.FirstOrDefault(x => x.AttractiveLevel == attractiveData.Lv);

            if (levelInfo == null)
            {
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
