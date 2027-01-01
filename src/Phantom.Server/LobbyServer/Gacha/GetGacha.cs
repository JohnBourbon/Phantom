using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.LobbyServer.Mission;
namespace Phantom.Server.LobbyServer.Gacha;

[GameRequest("/Gacha/Get")]
public class GetGacha : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        ReqGetGachaData req = await ReadData<ReqGetGachaData>();
        User user = GetUser();

        ResGetGachaData response = new();

        // TODO: should not return anything when not completed chatper 2

        // Adding a default GachaType if the tutorial is done
        if (user.GetGachaCountForType( GachaPremiumType.GachaTutorial) > 0)
        {
            response.Gacha.Add(new NetUserGachaData() { GachaType = 3, PlayCount = 1 });
        }

        response.Gacha.Add(new NetUserGachaData() { GachaType = 9, PlayCount = 0 }); //type 9 = pickup gacha
        int newCommanderPulls = user.GachaBannerMaxPulls.GetValueOrDefault(ChallengeProgress.NewCommanderBannerId);
        if (newCommanderPulls > 0)
            response.Gacha.Add(new NetUserGachaData { GachaType = ChallengeProgress.NewCommanderBannerId, PlayCount = newCommanderPulls });
        lock (user)
        {
            foreach (var banner in GameData.Instance.gachaTypes.Values)
                if (banner.Type == GachaPremiumType.GachaStepup && StepUpRecruitment.IsComplete(user, banner))
                    response.Gacha.Add(new NetUserGachaData { GachaType = banner.Id, PlayCount = banner.GachaPlayMaxCount });

            if (NewYearGuaranteedRecruit.ActiveBanner(DateTime.UtcNow) is { } guaranteed &&
                NewYearGuaranteedRecruit.GetChoice(user) is { } choice)
            {
                response.GachaGuaranteedData.Add(new NetUserGachaGuaranteedData
                {
                    GachaTypeId = guaranteed.Id,
                    GachaGuaranteedId = choice.Id
                });
                if (NewYearGuaranteedRecruit.IsComplete(user))
                    response.Gacha.Add(new NetUserGachaData { GachaType = guaranteed.Id, PlayCount = guaranteed.GachaPlayMaxCount });
            }
        }
        response.GachaEventData.Add(new NetGachaEvent() { FreeCount = 1, GachaTypeId = 9 });
        response.MultipleCustom.AddRange(user.CharacterWishlist.Select(id => new NetGachaCustomData() { Type = 9, Tid = id.CharacterId })); // Fill the user wishlist
        
        // Daily discount used
        if (user.DailyDiscountUsed)
            response.GachaDiscountData.Add(new NetUserGachaDiscountData() { GachaTypeId = 1, Count = 1 });  //type 1 = normal/wishlist gacha

        // Selectup Lists
        var selectupList = GameData.Instance.GachaSelectupListTable.Values
            .Where(row => GameData.Instance.gachaTypes.GetValueOrDefault(row.GachaTypeId)?.Type != GachaPremiumType.GachaGuaranteed)
            .GroupBy(row => row.GachaTypeId);

        // Add first entry or player selected entry if available
        foreach (var selectup in selectupList)
        {
            if (!user.GachaSelectupChoices.ContainsKey(selectup.Key))
            {
                user.GachaSelectupChoices.Add(selectup.Key, selectup.First().Id);
                JsonDb.Save();
            }

            response.GachaSelectupData.Add(new NetUserGachaSelectupData()
            {
                GachaSelectupId = user.GachaSelectupChoices[selectup.Key], //e.g. 10303,
                GachaTypeId = selectup.Key // e.g. 10078
            });
        }

        // Write the response back
        await WriteDataAsync(response);
    }
}
