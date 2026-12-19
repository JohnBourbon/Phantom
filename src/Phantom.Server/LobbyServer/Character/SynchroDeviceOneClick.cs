using Phantom.Server.Data;

namespace Phantom.Server.LobbyServer.Character;

[GameRequest("/character/synchrodevice/deviceoneclick")]
public class SynchroDeviceOneClick : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqSynchroDeviceOneClick req = await ReadData<ReqSynchroDeviceOneClick>();
        User user = GetUser();
        ResSynchroDeviceOneClick response = new();

        lock (user)
        {
            SynchroLevelUp.Upgrade(user, req.SynchroLv);
            response.SynchroLv = user.GetSynchroLevel();
            foreach (var currency in user.Currency)
                response.Currencies.Add(new NetUserCurrencyData { Type = (int)currency.Key, Value = currency.Value });
        }

        await WriteDataAsync(response);
    }
}
