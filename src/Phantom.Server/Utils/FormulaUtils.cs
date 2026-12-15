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

        double critResult = 1 + charRecord.CriticalRatio / 10000d * (charRecord.CriticalDamage / 10000d - 1);
        double effectiveHealth = def * 100 + hp;
        double skillBonus = character.Skill1Lvl * 0.01 + character.Skill2Lvl * 0.01 + character.UltimateLevel * 0.02;

        // The server currently calculates base profile power without equipment or bond bonuses.
        double finalResult = (critResult * atk * 18 + effectiveHealth * 0.7) * (1.3 + skillBonus) / 100;

        return (int)Math.Round(finalResult);
    }
}
