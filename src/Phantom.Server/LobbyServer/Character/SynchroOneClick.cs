using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Models;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.Character;

[GameRequest("/character/synchrodevice/oneclick")]
public class SynchroOneClick : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqSynchroOneClick>();
        var user = GetUser();
        ResSynchroOneClick response;
        lock (user)
            response = Upgrade(user, request);

        await WriteDataAsync(response);
    }

    private ResSynchroOneClick Upgrade(User user, ReqSynchroOneClick request)
    {
        if (user.SynchroDeviceUpgraded || request.Chars.Count is < 1 or > 5 ||
            request.Chars.Select(entry => entry.Csn).Distinct().Count() != request.Chars.Count ||
            request.ReplaceSlots.Select(entry => entry.Slot).Distinct().Count() != request.ReplaceSlots.Count ||
            request.ReplaceSlots.Select(entry => entry.Csn).Distinct().Count() != request.ReplaceSlots.Count)
            throw new BadHttpRequestException("Invalid Synchro Device upgrade.");

        var data = GameData.Instance;
        var selected = request.Chars.ToDictionary(entry => entry.Csn);
        var foundation = user.GetSynchroStandardCharacters()
            .Select(character => (long)character.Csn).ToHashSet();
        var slots = user.SynchroSlots.ToDictionary(slot => slot.Slot);
        var replacements = new Dictionary<SynchroSlot, CharacterModel>();
        var levels = new Dictionary<CharacterModel, int>();
        var inheritedLevels = new Dictionary<long, int>();

        // A retried replacement already has the outgoing characters in their destination slots.
        bool alreadyApplied = request.ReplaceSlots.Count > 0 &&
            request.ReplaceSlots.All(entry => slots.TryGetValue(entry.Slot, out var slot) &&
                slot.CharacterSerialNumber == entry.Csn) &&
            request.Chars.All(entry => user.GetCharacterBySerialNumber(entry.Csn) is { } character &&
                character.Level >= entry.Lv);
        if (alreadyApplied)
            return CreateResponse(user, selected.Keys.Concat(request.ReplaceSlots.Select(entry => entry.Csn)));

        foreach (var entry in request.ReplaceSlots)
        {
            if (!slots.TryGetValue(entry.Slot, out var slot) || !selected.ContainsKey(slot.CharacterSerialNumber) ||
                foundation.Contains(slot.CharacterSerialNumber) || selected.ContainsKey(entry.Csn) ||
                !foundation.Contains(entry.Csn) || user.GetSynchro(entry.Csn) ||
                user.GetCharacterBySerialNumber(slot.CharacterSerialNumber) is not { } incoming ||
                user.GetCharacterBySerialNumber(entry.Csn) is not { } outgoing ||
                outgoing.Level >= 200 ||
                (incoming.Level > outgoing.Level && incoming.Level > outgoing.GetLevelCap()) ||
                !inheritedLevels.TryAdd(incoming.Csn, outgoing.Level))
                throw new BadHttpRequestException("Invalid Synchro Device replacement slots.");

            replacements.Add(slot, outgoing);
            levels.Add(outgoing, incoming.Level);
        }

        var costs = new Dictionary<CurrencyType, long>
        {
            [CurrencyType.Gold] = 0,
            [CurrencyType.CharacterExp] = 0,
            [CurrencyType.CharacterExp2] = 0
        };
        var levelCosts = data.GetCharacterLevelUpData();
        int levelUps = 0;
        foreach (var entry in request.Chars)
        {
            if (user.GetCharacterBySerialNumber(entry.Csn) is not { } character ||
                (user.GetSynchro(entry.Csn) && !inheritedLevels.ContainsKey(entry.Csn)))
                throw new BadHttpRequestException("Invalid Synchro Device character.");

            int startingLevel = inheritedLevels.GetValueOrDefault(entry.Csn, character.Level);
            if (entry.Lv < startingLevel ||
                (entry.Lv != character.Level && entry.Lv > character.GetLevelCap()))
                throw new BadHttpRequestException("Invalid Synchro Device level.");

            // A promoted character inherits the outgoing character's training before leveling up.
            for (int level = startingLevel; level < entry.Lv; level++)
            {
                if (!levelCosts.TryGetValue(level, out var cost))
                    throw new BadHttpRequestException("Missing Synchro Device level cost.");
                costs[CurrencyType.Gold] += cost.Gold;
                costs[CurrencyType.CharacterExp] += cost.CharacterExp;
                costs[CurrencyType.CharacterExp2] += cost.CharacterExp2;
            }
            levelUps += entry.Lv - startingLevel;
            levels.Add(character, entry.Lv);
        }

        if (levelUps == 0 && replacements.Count == 0)
            return CreateResponse(user, selected.Keys);

        var balances = new Dictionary<CurrencyType, long>(user.Currency);
        var consumed = new Dictionary<DbItemData, DbItemData>();
        foreach (var entry in request.Items)
        {
            var item = user.Items.FirstOrDefault(item => item.Isn == entry.Isn);
            if (item == null || consumed.ContainsKey(item) || entry.Count <= 0 ||
                !data.ConsumableItems.TryGetValue(item.ItemType, out var box) ||
                box.UseType != ItemUseType.CurrencyTimeReward || box.UseValue <= 0 || box.UseFragCost <= 0)
                throw new BadHttpRequestException("Invalid Synchro Device consumable.");

            long usedCount = (long)entry.Count * box.UseFragCost;
            if (usedCount > item.Count)
                throw new BadHttpRequestException("Not enough Synchro Device consumables.");

            var currency = box.UseId switch
            {
                1 => CurrencyType.Gold,
                2 => CurrencyType.CharacterExp,
                4 => CurrencyType.CharacterExp2,
                _ => throw new BadHttpRequestException("Unsupported Synchro Device consumable.")
            };
            long amount = NetUtils.GetOutpostCaseRewardAmount(user, currency, box.UseValue);
            balances[currency] = checked(balances.GetValueOrDefault(currency) + amount * entry.Count);
            var remaining = item.CopyForInventoryReward();
            remaining.Count -= (int)usedCount;
            consumed.Add(item, remaining);
        }

        foreach (var (currency, cost) in costs)
        {
            if (balances.GetValueOrDefault(currency) < cost)
                throw new BadHttpRequestException("Not enough resources to upgrade the Synchro Device.");
            if (cost > 0)
                balances[currency] -= cost;
        }

        var oldBalances = user.Currency;
        var oldItems = user.Items;
        var oldLevels = levels.Keys.ToDictionary(character => character, character => character.Level);
        var oldSlots = replacements.Keys.ToDictionary(slot => slot, slot => slot.CharacterSerialNumber);
        user.Currency = balances;
        if (consumed.Count > 0)
            user.Items = oldItems.Where(item => !consumed.TryGetValue(item, out var remaining) || remaining.Count > 0)
                .Select(item => consumed.GetValueOrDefault(item, item)).ToList();
        foreach (var (character, level) in levels)
            character.Level = level;
        foreach (var (slot, outgoing) in replacements)
            slot.CharacterSerialNumber = outgoing.Csn;

        try
        {
            JsonDb.Save();
        }
        catch
        {
            user.Currency = oldBalances;
            user.Items = oldItems;
            foreach (var (character, level) in oldLevels)
                character.Level = level;
            foreach (var (slot, csn) in oldSlots)
                slot.CharacterSerialNumber = csn;
            throw;
        }

        if (levelUps > 0)
        {
            user.AddTrigger(Trigger.CharacterLevelUpCount, levelUps);
            LevelUp.ReportHighestLevel(user, GameContext);
        }

        var response = CreateResponse(user, levels.Keys.Select(character => (long)character.Csn));
        if (consumed.Count > 0)
        {
            response.Reward = new NetRewardData { PassPoint = new() };
            response.Reward.UserItems.AddRange(consumed.Values.Select(NetUtils.UserItemDataToNet));
        }
        return response;
    }

    private static ResSynchroOneClick CreateResponse(User user, IEnumerable<long> characters)
    {
        var response = new ResSynchroOneClick { SynchroLv = user.GetSynchroLevel() };
        response.SynchroCharacters.AddRange(user.GetSynchroStandardCharacters()
            .Select(character => (long)character.Csn));
        response.Currencies.AddRange(user.Currency.Select(currency =>
            new NetUserCurrencyData { Type = (int)currency.Key, Value = currency.Value }));
        // Refresh the complete slot list, including empty slots and unchanged registrations.
        response.Slots.AddRange(user.SynchroSlots.OrderBy(slot => slot.Slot).Select(slot => new NetSynchroSlot
        {
            Slot = slot.Slot,
            Csn = slot.CharacterSerialNumber,
            AvailableRegisterAt = slot.AvailableAt
        }));
        response.Characters.AddRange(characters.Select(user.GetCharacterBySerialNumber).OfType<CharacterModel>()
            .Select(character => new NetUserCharacterDefaultData
            {
                Csn = character.Csn,
                Tid = character.Tid,
                // The client applies SynchroLv separately to characters registered in Slots.
                Lv = character.Level,
                Grade = character.Grade,
                CostumeId = character.CostumeId,
                UltiSkillLv = character.UltimateLevel,
                Skill1Lv = character.Skill1Lvl,
                Skill2Lv = character.Skill2Lvl
            }));
        return response;
    }
}
