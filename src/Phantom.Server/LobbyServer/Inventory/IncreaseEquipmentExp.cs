using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Inventory;

[GameRequest("/inventory/increaseexpequipment")]
public class IncreaseEquipmentExp : LobbyMessage
{
    private static readonly (int Tid, int Exp)[] BoostModules =
        [(7010003, 10000), (7010002, 1000), (7010001, 100)];

    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqIncreaseExpEquip>();
        var user = GetUser();
        ResIncreaseExpEquip response;
        lock (user)
            response = Enhance(user, request);
        await WriteDataAsync(response);
    }

    private static ResIncreaseExpEquip Enhance(User user, ReqIncreaseExpEquip request)
    {
        var data = GameData.Instance;
        var target = user.Items.FirstOrDefault(item => item.Isn == request.Isn && item.Count > 0);
        if (target is null || !data.ItemEquipTable.TryGetValue(target.ItemType, out var equipment))
            throw new BadHttpRequestException("Invalid target equipment", 400);

        var costs = LevelCosts(data, equipment);
        if (!costs.ContainsKey(target.Level) || request.ItemList.Count == 0)
            throw new BadHttpRequestException("Equipment cannot be enhanced", 400);

        var materials = new List<(DbItemData Item, int Count)>();
        long materialExp = 0;
        foreach (var group in request.ItemList.GroupBy(material => material.Isn))
        {
            var item = user.Items.FirstOrDefault(candidate => candidate.Isn == group.Key);
            long count = group.Sum(material => (long)material.Count);
            if (item is null || item == target || item.Csn != 0 || count > item.Count ||
                EquipmentTransfer.IsOverload(user, item) ||
                group.Any(material => material.Count <= 0 || material.Tid != item.ItemType))
                throw new BadHttpRequestException("Invalid enhancement material", 400);

            materials.Add((item, (int)count));
            materialExp += GetMaterialExp(data, item) * count;
        }

        int level = target.Level;
        long exp = target.Exp + materialExp;
        while (costs.TryGetValue(level, out int cost) && exp >= cost)
        {
            exp -= cost;
            level++;
        }

        long overflow = costs.ContainsKey(level) ? 0 : exp;
        long goldCost = Math.Max(0, materialExp - overflow);
        if (user.GetCurrencyVal(CurrencyType.Gold) < goldCost)
            throw new BadHttpRequestException("Insufficient credits for equipment enhancement", 400);

        foreach (var (item, count) in materials)
            item.Count -= count;
        target.Level = level;
        target.Exp = overflow > 0 ? 0 : (int)exp;
        user.AddCurrency(CurrencyType.Gold, -goldCost);

        var response = new ResIncreaseExpEquip
        {
            Currency = new NetUserCurrencyData
            {
                Type = (int)CurrencyType.Gold,
                Value = user.GetCurrencyVal(CurrencyType.Gold)
            }
        };
        response.Items.AddRange(materials.Select(material => NetUtils.ToNet(material.Item)));
        response.Items.Add(NetUtils.ToNet(target));

        if (overflow >= 100)
        {
            var reward = new NetRewardData();
            foreach (var (tid, moduleExp) in BoostModules)
            {
                int count = (int)(overflow / moduleExp);
                overflow %= moduleExp;
                if (count > 0)
                    RewardUtils.AddSingleObject(user, ref reward, tid, RewardType.Item, count);
            }
            response.Reward = reward;
        }

        user.AddTrigger(Trigger.EquipItemLevelCount, 1);
        JsonDb.Save();
        return response;
    }

    private static Dictionary<int, int> LevelCosts(GameData data, ItemEquipRecord equipment) =>
        data.itemEquipExpTable.Values
            .Where(row => row.GradeCoreId == equipment.GradeCoreId && row.ItemRare == equipment.ItemRare && row.Exp > 0)
            .ToDictionary(row => row.Level, row => row.Exp);

    private static long GetMaterialExp(GameData data, DbItemData item)
    {
        foreach (var (tid, exp) in BoostModules)
        {
            if (item.ItemType == tid)
                return exp;
        }

        if (!data.ItemEquipTable.TryGetValue(item.ItemType, out var equipment))
            throw new BadHttpRequestException("Item cannot be used for equipment enhancement", 400);

        var grade = data.ItemEquipGradeExpTable.Values.FirstOrDefault(row =>
            row.GradeCoreId == equipment.GradeCoreId && row.ItemRare == equipment.ItemRare);
        if (grade is null || grade.Exp <= 0)
            throw new BadHttpRequestException("Equipment has no enhancement material value", 400);

        // Enhanced gear contributes its base value and 90% of the XP invested in it.
        long investedExp = item.Exp + LevelCosts(data, equipment)
            .Where(row => row.Key < item.Level).Sum(row => (long)row.Value);
        return grade.Exp + investedExp * 9 / 10;
    }
}
