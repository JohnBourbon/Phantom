using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;

namespace Phantom.Server.LobbyServer.LobbyUser.Mail;

[GameRequest("/mail/obtain2")]
public class Obtain2 : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqObtainMail2 req = await ReadData<ReqObtainMail2>();
        User user = GetUser();
        ResObtainMail2 response = new() { Result = ObtainMailResult.MailNotExist };
        NetRewardData ret = new();

        lock (user)
        {
            if (user.MailDatas.TryGetValue(req.Msn, out var mailData))
            {
                response.Result = ObtainMailResult.Fail;
                if (mailData.HasReward && mailData.State is 0 or 1)
                {
                    long now = DateTime.Now.Ticks;
                    foreach (var item in mailData.Items)
                        if (item.ExpiredAt >= now)
                            RewardUtils.AddSingleObject(user, ref ret, item.RewardId, (RewardType)item.RewardType, item.RewardValue);

                    mailData.State = 2;
                    response.Result = ObtainMailResult.Success;
                    response.Reward = ret;
                    JsonDb.Save();
                }
                response.Data = mailData.Clone();
            }
        }
        await WriteDataAsync(response);
    }
}
