using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Outpost;

[GameRequest("/outpost/tactic/clearlesson")]
public class ClearTacticAcademyLesson : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqTacticAcademyClearLesson req = await ReadData<ReqTacticAcademyClearLesson>();
        User user = GetUser();
        ResTacticAcademyClearLesson response = new();

        lock (user)
        {
            var lessons = GameData.Instance.TacticAcademyLessons;
            if (lessons.TryGetValue(req.LessonTid, out var lesson))
            {
                var completed = user.CompletedTacticAcademyLessons;
                if (completed.Contains(lesson.Id))
                {
                    response.ClearLessonTid = lesson.Id;
                }
                else if (CanComplete(user, lesson) &&
                    lesson.CurrencyValue >= 0 &&
                    (lesson.CurrencyValue == 0 ||
                     user.SubtractCurrency((CurrencyType)lesson.CurrencyId, lesson.CurrencyValue)))
                {
                    if (lesson.LessonType == LessonType.SynchroDevice && !user.SynchroSlotCountMigrated)
                        user.EnsureSynchroSlots();
                    completed.Add(lesson.Id);
                    if (lesson.LessonType == LessonType.SynchroDevice)
                        user.EnsureSynchroSlots();
                    JsonDb.Save();
                    response.ClearLessonTid = lesson.Id;
                }
            }

            foreach (var currency in user.Currency)
                response.Currencies.Add(new NetUserCurrencyData { Type = (int)currency.Key, Value = currency.Value });
        }

        await WriteDataAsync(response);
    }

    private static bool CanComplete(User user, TacticAcademyFunctionRecord lesson)
    {
        var completed = user.CompletedTacticAcademyLessons;
        var characterTable = GameData.Instance.CharacterTable;
        int[] requiredNameCodes =
            [lesson.CharacterConditionValue1, lesson.CharacterConditionValue2, lesson.CharacterConditionValue3];
        if (requiredNameCodes.Any(nameCode => nameCode > 0 && !user.Characters.Any(character =>
            characterTable.TryGetValue(character.Tid, out var record) && record.NameCode == nameCode)))
            return false;

        long now = DateTime.UtcNow.Ticks;
        return lesson.LessonCondition == null || lesson.LessonCondition.All(condition =>
            condition.ConditionType switch
            {
                LessonConditionType.None => true,
                LessonConditionType.StageClear => condition.ConditionValue > 0 &&
                    user.LastNormalStageCleared >= condition.ConditionValue,
                LessonConditionType.OpenLesson => completed.Contains(condition.ConditionValue),
                LessonConditionType.Build => user.OutpostBuildings?.Any(building =>
                    BuildBuilding.GetConstructionId(building.BuildingId) ==
                    BuildBuilding.GetConstructionId(condition.ConditionValue) &&
                    (building.IsDone || (building.CompleteAt > 0 && building.StartAt <= now &&
                    (building.CompleteAt <= now || user.CompleteOutpostConstructionOnLoad)))) == true,
                _ => false
            });
    }
}
