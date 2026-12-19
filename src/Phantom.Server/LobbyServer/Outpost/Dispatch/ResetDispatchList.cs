using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Outpost.Dispatch;

[GameRequest("/Outpost/ResetDispatchList")]
public class ResetDispatchList : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        await ReadData<ReqResetDispatchList>();
        User user = GetUser();
        ResResetDispatchList response = new();

        lock (user)
        {
            GetDispatchList.RefreshBoard(user, rerollOpenSlots: true);
            user.DispatchResetCount++;
            var data = GameData.Instance;
            var reset = data.DispatchResetTable.Values.FirstOrDefault(row => row.Id == user.DispatchResetCount);
            response.Currencies.Add(new NetUserCurrencyData
            {
                Type = (int)(reset?.CurrencyType ?? CurrencyType.FreeCash),
                Value = reset?.CurrencyValue ?? 50
            });
            response.DispatchList.AddRange(user.UserDispatchData.dispatchDatas
                .Where(entry => data.DispatchTable.ContainsKey(entry.Tid))
                .OrderByDescending(entry => entry.IsRun)
                .DistinctBy(entry => entry.Tid));
            response.DispatchResetCount = user.DispatchResetCount;
            JsonDb.Save();
        }

        await WriteDataAsync(response);
    }
}
