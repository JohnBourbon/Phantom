using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.LobbyUser.Mail;

[GameRequest("/mail/allobtain")]
public class AllObtain : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqAllObtainMail req = await ReadData<ReqAllObtainMail>();
        User user = GetUser();
        ResAllObtainMail response = new();
        NetRewardData ret = new();

        lock (user)
        {
            long now = DateTime.Now.Ticks;
            foreach (var mail in user.MailDatas.Values.Where(x => x.HasReward && x.State is 0 or 1))
            {
                foreach (var item in mail.Items)
                    if (item.ExpiredAt >= now)
                        RewardUtils.AddSingleObject(user, ref ret, item.RewardId, (RewardType)item.RewardType, item.RewardValue);
                mail.State = 2;
                response.SucceedMails.Add(new global::Mail { Msn = mail.Msn, Type = mail.Type });
            }
            if (response.SucceedMails.Count > 0)
                JsonDb.Save();
        }

        response.Reward = ret;
        await WriteDataAsync(response);
    }
}
