using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.Outpost.Dispatch;

public class DispatchHelper
{
    public static T SelectItemByProbability<T>(List<T> items, Func<T, double> probabilitySelector)
    {
        if (!items.Any())
            return default;

        double totalProb = items.Sum(probabilitySelector);

        if (totalProb <= 0)
            return default;

        Random random = new Random();
        double randomValue = random.NextDouble() * totalProb;

        double cumulativeProb = 0;

        foreach (var item in items)
        {
            cumulativeProb += probabilitySelector(item);

            if (randomValue <= cumulativeProb)
            {
                return item;
            }
        }

        return items.Last();
    }

    public static void SyncDispatchLevel(User user)
    {
        var lessons = GameData.Instance.TacticAcademyLessons;
        int normalLevel = 1;
        int collectionLevel = 0;
        int favoriteLevel = 0;
        foreach (int lessonId in user.CompletedTacticAcademyLessons.Distinct())
        {
            if (!lessons.TryGetValue(lessonId, out var lesson) || lesson.LessonReward == null)
                continue;

            foreach (var reward in lesson.LessonReward)
            {
                switch (lesson.LessonType)
                {
                    case LessonType.Dispatch:
                        normalLevel = Math.Max(normalLevel, reward.LessonRewardId);
                        break;
                    case LessonType.DispatchCollection:
                        collectionLevel = Math.Max(collectionLevel, reward.LessonRewardId);
                        break;
                    case LessonType.DispatchFavorite:
                        favoriteLevel = Math.Max(favoriteLevel, reward.LessonRewardId);
                        break;
                }
            }
        }
        if (normalLevel != user.DispatchLv || collectionLevel != user.DispatchCollectionLv ||
            favoriteLevel != user.DispatchFavoriteLv)
        {
            user.DispatchLv = normalLevel;
            user.DispatchCollectionLv = collectionLevel;
            user.DispatchFavoriteLv = favoriteLevel;
            user.UserDispatchData.RefreshForAcademy = true;
        }
    }
}
