using Phantom.Server.Data;

namespace Phantom.Server.Utils;

public sealed record OrdinaryRecruitCharacterRate(int CharacterId, decimal? Percent);
public sealed record OrdinaryRecruitTier(decimal Percent, bool Equalize, OrdinaryRecruitCharacterRate[] Characters);
public sealed record OrdinaryRecruitConfig(OrdinaryRecruitTier Ssr, OrdinaryRecruitTier Sr, OrdinaryRecruitTier R,
    bool SelectedOnly = false);

internal static class OrdinaryRecruitRates
{
    internal const int BannerId = 1;
    internal sealed record Entry(CharacterRecord Character, decimal Percent);
    private sealed record Catalog(Entry[] Baseline, Dictionary<int, CharacterRecord> Candidates,
        OrdinaryRecruitConfig Defaults);
    private static (GameData Source, Catalog Catalog)? cached;

    /// <summary>Read again when new game data is installed while the server runs.</summary>
    private static Catalog Current
    {
        get
        {
            GameData data = GameData.Instance;
            lock (typeof(OrdinaryRecruitRates))
            {
                if (cached is not { } known || !ReferenceEquals(known.Source, data))
                    cached = (data, ReadCatalog(data));
                return cached.Value.Catalog;
            }
        }
    }

    internal static Entry[] Baseline => Current.Baseline;
    internal static IEnumerable<CharacterRecord> Candidates => Current.Candidates.Values;
    internal static OrdinaryRecruitConfig Defaults => Current.Defaults;

    private static Catalog ReadCatalog(GameData data)
    {
        if (!data.gachaTypes.TryGetValue(BannerId, out var banner) || banner.Type != GachaPremiumType.GachaPremium)
            throw new InvalidOperationException("Ordinary Recruit is unavailable in the game data.");

        var grades = data.GachaGradeProb.Values.Where(row => row.GroupId == banner.GradeProbId && row.Prob > 0).ToArray();
        var lists = data.GachaListProb.Values.Where(row => row.Prob > 0).ToLookup(row => row.GroupId);
        decimal total = grades.Sum(row => (decimal)row.Prob);
        var rates = new Dictionary<int, decimal>();
        foreach (var grade in grades)
        {
            var rows = lists[grade.GachaListId].ToArray();
            if (rows.Length == 0 || rows.Any(row => row.GachaType != GachaCategory.Character ||
                !data.CharacterTable.TryGetValue(row.GachaId, out var character) || character.OriginalRare != grade.Rare))
                throw new InvalidOperationException("Ordinary Recruit has an unsupported character pool.");

            decimal listWeight = rows.Sum(row => (decimal)row.Prob);
            foreach (var row in rows)
                rates[row.GachaId] = rates.GetValueOrDefault(row.GachaId) +
                    100m * grade.Prob / total * (row.Prob / listWeight);
        }

        decimal TierRate(OriginalRareType rarity) =>
            total == 0 ? 0 : Math.Round(100m * grades.Where(row => row.Rare == rarity)
                .Sum(row => (decimal)row.Prob) / total, 8);

        decimal ssr = TierRate(OriginalRareType.SSR);
        decimal sr = TierRate(OriginalRareType.SR);
        decimal rare = TierRate(OriginalRareType.R);
        if (ssr <= 0 || sr <= 0 || rare <= 0 || ssr + sr + rare != 100m)
            throw new InvalidOperationException("Ordinary Recruit has invalid rarity totals.");

        var candidates = lists.SelectMany(group => group)
            .Where(row => row.GachaType == GachaCategory.Character)
            .Select(row => row.GachaId).Distinct()
            .Select(id => data.CharacterTable.GetValueOrDefault(id))
            .OfType<CharacterRecord>()
            .Where(character => character.OriginalRare is OriginalRareType.SSR or OriginalRareType.SR or OriginalRareType.R)
            .ToDictionary(character => character.Id);

        return new(rates.Select(row => new Entry(data.CharacterTable[row.Key], row.Value)).ToArray(), candidates,
            new(new(ssr, false, []), new(sr, false, []), new(rare, false, [])));
    }

    internal static Entry[] BuildPool(OrdinaryRecruitConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var tiers = new[] { (OriginalRareType.SSR, config.Ssr), (OriginalRareType.SR, config.Sr), (OriginalRareType.R, config.R) };
        if (tiers.Any(entry => entry.Item2 == null || !IsPercent(entry.Item2.Percent)) ||
            tiers.Sum(entry => entry.Item2.Percent) != 100m)
            throw new ArgumentException("SSR, SR and R rates must add up to exactly 100%.");

        var catalog = Current;
        var result = new List<Entry>();
        foreach (var (rarity, tier) in tiers)
        {
            var overrides = new Dictionary<int, decimal?>();
            if (tier.Characters == null || tier.Characters.Length > catalog.Candidates.Count)
                throw new ArgumentException($"Invalid {rarity} character list.");

            foreach (var rate in tier.Characters)
            {
                if (rate == null || !catalog.Candidates.TryGetValue(rate.CharacterId, out var character) ||
                    character.OriginalRare != rarity || (rate.Percent is decimal value && !IsPercent(value)) ||
                    !overrides.TryAdd(rate.CharacterId, rate.Percent))
                    throw new ArgumentException($"Choose distinct recruitable {rarity} Nikkes and enter valid rates.");
            }

            decimal remainder = tier.Percent - overrides.Values.Sum(rate => rate ?? 0);
            if (remainder < 0)
                throw new ArgumentException($"The fixed {rarity} rates exceed the {tier.Percent:G29}% rarity rate.");

            if (config.SelectedOnly && tier.Percent > 0 && overrides.Count == 0)
                throw new ArgumentException($"Select at least one {rarity} Nikke or set the rarity rate to 0%.");

            Dictionary<int, decimal> weights;
            if (config.SelectedOnly)
            {
                weights = overrides.Keys.ToDictionary(id => id, _ => 1m);
            }
            else
            {
                weights = catalog.Baseline.Where(entry => entry.Character.OriginalRare == rarity)
                    .ToDictionary(entry => entry.Character.Id, entry => entry.Percent);
                decimal addedWeight = weights.Values.Average();
                foreach (int id in overrides.Keys)
                    weights.TryAdd(id, addedWeight);
            }

            var automatic = weights.Where(entry => overrides.GetValueOrDefault(entry.Key) == null).ToArray();
            if (remainder > 0 && automatic.Length == 0)
                throw new ArgumentException($"Assign all of the {rarity} rate or leave a Nikke on automatic.");

            decimal remainingWeight = tier.Equalize ? automatic.Length : automatic.Sum(entry => entry.Value);
            decimal undistributed = remainder;
            for (int index = 0; index < automatic.Length && remainder > 0; index++)
            {
                var entry = automatic[index];
                decimal share = index == automatic.Length - 1 ? undistributed :
                    remainder * (tier.Equalize ? 1 : entry.Value) / remainingWeight;
                result.Add(new(catalog.Candidates[entry.Key], share));
                undistributed -= share;
            }

            foreach (var (id, percent) in overrides)
                if (percent is > 0)
                    result.Add(new(catalog.Candidates[id], percent.Value));
        }
        return result.ToArray();
    }

    private static bool IsPercent(decimal percent) => percent is >= 0 and <= 100 &&
        decimal.Round(percent, 8) == percent;

    internal static CharacterRecord Roll(Entry[] pool)
    {
        decimal target = (decimal)Random.Shared.NextDouble() * 100m;
        foreach (var entry in pool)
        {
            if (target < entry.Percent)
                return entry.Character;
            target -= entry.Percent;
        }
        return pool[^1].Character;
    }
}
