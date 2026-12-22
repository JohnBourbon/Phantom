namespace Phantom.Server.LobbyServer.Character;

[GameRequest("/character/attractive/get")]
public class GetCharacterAttractiveList : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqGetAttractiveList>();
        User user = GetUser();

        var response = new ResGetAttractiveList();
        lock (user)
        {
            user.ResetDataIfNeeded();
            response.CounselAvailableCount = user.GetDailyCounselCount();

            foreach (var item in user.BondInfo)
                response.Attractives.Add(AttractiveSnapshot.Create(user, item));
        }

        await WriteDataAsync(response);
    }
}
