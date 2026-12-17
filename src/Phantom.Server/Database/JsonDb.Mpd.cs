using Phantom.Server.Models;

namespace Phantom.Server.Database;

internal partial class JsonDb
{
    internal static void SaveMpd(User user, int eventId, MpdEventState state, User? rewards = null)
    {
        lock (SaveLock)
        {
            using var context = GameContext.CreateNew();
            var previousEvents = user.MpdEvents;
            var previousItems = user.Items;
            var previousCurrency = user.Currency;
            var previousBackgrounds = user.BackgroundList;
            var previousStickers = user.StickerList;
            user.MpdEvents = new(previousEvents) { [eventId] = state };
            if (rewards != null)
            {
                user.Items = rewards.Items;
                user.Currency = rewards.Currency;
                user.BackgroundList = rewards.BackgroundList;
                user.StickerList = rewards.StickerList;
            }
            try
            {
                // Save rewards and their claim/finish receipts in the same SQLite transaction.
                WriteChanges(context, Instance);
            }
            catch
            {
                user.MpdEvents = previousEvents;
                user.Items = previousItems;
                user.Currency = previousCurrency;
                user.BackgroundList = previousBackgrounds;
                user.StickerList = previousStickers;
                throw;
            }
        }
    }
}
