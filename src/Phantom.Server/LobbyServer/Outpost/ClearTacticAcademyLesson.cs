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
                else if (CanComplete(user, lesson, lessons.Values) &&
                    lesson.CurrencyValue >= 0 &&
                    (lesson.CurrencyValue == 0 ||
                     user.SubtractCurrency((CurrencyType)lesson.CurrencyId, lesson.CurrencyValue)))
                {
                    completed.Add(lesson.Id);
                    ApplyOutpostBuffs(user, lesson);
                    JsonDb.Save();
                    response.ClearLessonTid = lesson.Id;
                }
            }

            foreach (var currency in user.Currency)
                response.Currencies.Add(new NetUserCurrencyData { Type = (int)currency.Key, Value = currency.Value });
        }

        await WriteDataAsync(response);
    }

    private static bool CanComplete(User user, TacticAcademyFunctionRecord lesson,
        IEnumerable<TacticAcademyFunctionRecord> lessons)
    {
        var completed = user.CompletedTacticAcademyLessons;
        if (lessons.Any(previous =>
            (previous.GroupId < lesson.GroupId ||
             (previous.GroupId == lesson.GroupId && previous.Id < lesson.Id)) &&
            !completed.Contains(previous.Id)))
            return false;

        int[] requiredCharacters =
            [lesson.CharacterConditionValue1, lesson.CharacterConditionValue2, lesson.CharacterConditionValue3];
        if (requiredCharacters.Any(id => id > 0 && !user.Characters.Any(character => character.Tid == id)))
            return false;

        return lesson.LessonCondition == null || lesson.LessonCondition.All(condition =>
            condition.ConditionType switch
            {
                LessonConditionType.None => true,
                LessonConditionType.StageClear => condition.ConditionValue > 0 &&
                    user.LastNormalStageCleared >= condition.ConditionValue,
                LessonConditionType.OpenLesson => completed.Contains(condition.ConditionValue),
                LessonConditionType.Build => user.OutpostBuildings?.Any(building =>
                    building.BuildingId == condition.ConditionValue && building.IsDone) == true,
                _ => false
            });
    }

    private static void ApplyOutpostBuffs(User user, TacticAcademyFunctionRecord lesson)
    {
        if (lesson.LessonType != LessonType.OutpostBattle || lesson.LessonReward == null)
            return;

        foreach (var reward in lesson.LessonReward)
        {
            var currency = (CurrencyType)reward.LessonRewardId;
            if (reward.LessonRewardValue != 0 && currency is
                (CurrencyType.Gold or CurrencyType.UserExp or CurrencyType.CharacterExp or CurrencyType.CharacterExp2))
                user.OutpostBuffs.GetPercentages(currency).Add(reward.LessonRewardValue);
        }
    }
}
