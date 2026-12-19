using Phantom.Server.Data;

namespace Phantom.Server.Utils;

public class FormulaUtils
{
    public static int CalculateCP(User user, long csn)
    {
        CharacterModel? character = user.GetCharacterBySerialNumber(csn);
        if (character == null) return 0;

        var data = GameData.Instance;
        if (!data.CharacterTable.TryGetValue(character.Tid, out var charRecord)) return 0;

        int level = user.GetCharacterLevel(character.Csn, character.Level);
        CharacterStatRecord? statRecord = data.characterStatTable.Values.FirstOrDefault(
            stat => stat.Group == charRecord.StatEnhanceId && stat.Level == level);
        if (statRecord == null) return 0;

        double hp = statRecord.LevelHp;
        double atk = statRecord.LevelAttack;
        double def = statRecord.LevelDefence;
        if (data.CharacterStatEnhanceTable.TryGetValue(charRecord.StatEnhanceId, out var enhance) &&
            data.GradeCoreTable.TryGetValue(charRecord.GradeCoreId, out var gradeCore))
        {
            double gradeMultiplier = 1 + gradeCore.Grade * enhance.GradeRatio / 10000d;
            hp = EnhanceStat(hp, gradeCore.Grade * enhance.GradeHp, enhance.CoreHp);
            atk = EnhanceStat(atk, gradeCore.Grade * enhance.GradeAttack, enhance.CoreAttack);
            def = EnhanceStat(def, gradeCore.Grade * enhance.GradeDefence, enhance.CoreDefence);

            double EnhanceStat(double baseValue, double flatGradeBonus, double coreRate)
                => Math.Floor((baseValue * gradeMultiplier + flatGradeBonus) * (1 + gradeCore.Core * coreRate / 10000d));
        }

        foreach (var (researchId, progress) in user.ResearchProgress)
        {
            if (!data.RecycleResearchStats.TryGetValue(researchId, out var research) || progress.Level <= 0)
                continue;

            bool applies = research.RecycleType switch
            {
                RecycleType.Personal => true,
                RecycleType.Class => research.RecycleSubType.ToString() == charRecord.Class.ToString(),
                RecycleType.Corporation => research.RecycleSubType.ToString() == charRecord.Corporation.ToString(),
                _ => false
            };
            if (!applies)
                continue;

            hp += (double)research.Hp * progress.Level;
            atk += (double)research.Attack * progress.Level;
            def += (double)research.Defence * progress.Level;
        }

        double overloadPower = 0;
        foreach (var item in user.Items.Where(item => item.Csn == csn && item.Count > 0))
        {
            if (!data.ItemEquipTable.TryGetValue(item.ItemType, out var equipment))
                continue;

            double equipmentMultiplier = 1 + Math.Max(0, item.Level) * 0.1;
            if (item.Corp != 0 && item.Corp == (int)charRecord.Corporation)
                equipmentMultiplier += 0.3;

            foreach (var stat in equipment.Stat ?? [])
            {
                double value = Math.Round(stat.StatValue * equipmentMultiplier, MidpointRounding.AwayFromZero);
                switch (stat.StatType)
                {
                    case StatType.Hp: hp += value; break;
                    case StatType.Atk: atk += value; break;
                    case StatType.Defence: def += value; break;
                }
            }

            // A pending reroll is a preview. Only the accepted options contribute.
            var awakening = user.EquipmentAwakenings.FirstOrDefault(entry => entry.Isn == item.Isn && !entry.IsNewData);
            if (awakening == null)
                continue;

            int[] effects = [awakening.Option.Option1Id, awakening.Option.Option2Id, awakening.Option.Option3Id];
            foreach (int effectId in effects)
            {
                if (!data.StateEffectTable.TryGetValue(effectId, out var effect))
                    continue;

                var functions = (effect.Functions ?? []).Select(function => function.Function)
                    .Concat(effect.UseFunctionIdList ?? []).Where(id => id > 0).Distinct();
                foreach (int functionId in functions)
                {
                    if (data.FunctionRecords.TryGetValue(functionId, out var function))
                        overloadPower += function.FunctionBattlepower / 10000d;
                }
            }
        }

        double critResult = 1 + charRecord.CriticalRatio / 10000d * (charRecord.CriticalDamage / 10000d - 1);
        double effectiveHealth = def * 100 + hp;
        double skillBonus = character.Skill1Lvl * 0.01 + character.Skill2Lvl * 0.01 + character.UltimateLevel * 0.02;

        // Overload power is an additive multiplier, using the configured function battle power.
        double finalResult = (critResult * atk * 18 + effectiveHealth * 0.7) * (1.3 + skillBonus + overloadPower) / 100;

        return (int)Math.Clamp(Math.Round(finalResult), 0, int.MaxValue);
    }
}
