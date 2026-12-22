using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.LobbyUser;

[GameRequest("/user/setprofilerepresentativeframe")]
public class SetProfileRepresentativeFrame : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqSetProfileRepresentativeFrame>();
        var user = GetUser();

        lock (user)
        {
            var ownedFrames = user.GetOwnedProfileFrameIds().ToHashSet();
            user.ProfileFrameHistoryType = request.ProfileFrameHistoryType;
            user.RepresentativeProfileFrames = request.UserProfileRepresentativeFrames
                .Where(frame => frame.Slot is >= 0 and <= 5 && ownedFrames.Contains(frame.FrameTableId))
                .GroupBy(frame => frame.Slot)
                .Take(5)
                .ToDictionary(slot => slot.Key, slot => slot.Last().FrameTableId);
            user.RecentAcquireFrameFilterTypes = request.RecentAcquireFilterTypes.Distinct().ToList();
            JsonDb.Save();
        }

        await WriteDataAsync(new ResSetProfileRepresentativeFrame());
    }
}
