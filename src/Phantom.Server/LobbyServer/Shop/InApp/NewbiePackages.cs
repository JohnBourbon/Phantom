using Google.Protobuf.WellKnownTypes;
using Phantom.Server.Data;
using Phantom.Server.Database;

namespace Phantom.Server.LobbyServer.Shop.InApp;

internal static class NewbiePackages
{
    internal static DateTime? Registration(User user, GameContext context)
    {
        long seconds = user.RegisterTime > 0 ? user.RegisterTime :
            context.SdkUsers.Where(x => x.ID == user.ID).Select(x => x.RegisterTime).FirstOrDefault();
        return seconds > 0 && seconds <= 253402300799
            ? DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime : null;
    }

    internal static DateTime? GetShopEnd(User user, DateTime? registration, InAppShopManagerRecord manager, DateTime now)
    {
        lock (user)
        {
            DateTime? end = null;
            foreach (var row in GameData.Instance.NewbiePackageShopTable.Values.Where(x => x.PackageShopId == manager.PackageShopId))
            {
                if (!IsVisible(user, row, registration, now))
                    continue;

                var claimDeadline = LoginClaimDeadline(user, row);
                var deadline = claimDeadline ?? registration.GetValueOrDefault().AddDays(row.PurchasePeriod);
                if (claimDeadline == null && manager.EndDate != default && manager.EndDate < deadline)
                    deadline = manager.EndDate;
                if (end == null || deadline > end.Value)
                    end = deadline;
            }
            return end;
        }
    }

    private static bool CanPurchase(NewbiePackageShopRecord_Raw row, DateTime? registration, DateTime now) =>
        registration is { } start && start <= now && now < start.AddDays(row.PurchasePeriod) &&
        InAppPurchaseHelper.IsPackageShopOpen(InAppShopCategory.NewbiePackageShop, row.PackageShopId, now);

    private static DateTime? LoginClaimDeadline(User user, NewbiePackageShopRecord_Raw row) =>
        row.NewbiePackageType == NewbiePackageType.LoginPackage &&
        user.CashShopNewbiePurchases.TryGetValue(row.Id, out var purchasedAt) &&
        GameData.Instance.LoginPackageShopTable.TryGetValue(row.NewbiePackageId, out var offer)
            ? purchasedAt.AddDays(offer.ExtraPeriod) : null;

    private static bool CanClaimLogin(User user, NewbiePackageShopRecord_Raw row, DateTime now) =>
        LoginClaimDeadline(user, row) is { } deadline && now < deadline;

    private static bool IsVisible(User user, NewbiePackageShopRecord_Raw row, DateTime? registration, DateTime now)
    {
        if (row.NewbiePackageType == NewbiePackageType.LoginPackage && user.CashShopNewbiePurchases.ContainsKey(row.Id))
            return CanClaimLogin(user, row, now);

        return CanPurchase(row, registration, now);
    }

    internal static bool Purchase(User user, MidasProductRecord product, DateTime now, ref NetRewardData reward)
    {
        using var context = GameContext.CreateNew();
        var registration = Registration(user, context);
        var type = product.ProductType == ProductType.LoginPackageShop
            ? NewbiePackageType.LoginPackage : NewbiePackageType.OnePagePackage;
        var row = GameData.Instance.NewbiePackageShopTable.Values.FirstOrDefault(x =>
            x.NewbiePackageType == type && x.NewbiePackageId == product.ProductId && CanPurchase(x, registration, now));
        if (row == null || user.CashShopNewbiePurchases.ContainsKey(row.Id))
            return false;

        var data = GameData.Instance;
        if (type == NewbiePackageType.OnePagePackage)
        {
            if (!data.OnepagePackageShopTable.TryGetValue(row.NewbiePackageId, out var offer) ||
                offer.MidasProductId != product.Id ||
                !InAppPurchaseHelper.GrantPackageGroup(user, offer.PackageGroupId, ref reward))
                return false;
        }
        else
        {
            if (!data.LoginPackageShopTable.TryGetValue(row.NewbiePackageId, out var offer) ||
                offer.MidasProductId != product.Id || !GrantFirstDay(user, offer.Id, ref reward))
                return false;
            user.CashShopNewbieAttendance.Add(User.GetDailyMissionDay(now));
        }

        user.CashShopNewbiePurchases[row.Id] = now;
        return true;
    }

    internal static void RecordAttendance(User user, DateTime now)
    {
        lock (user)
        {
            if (GameData.Instance.NewbiePackageShopTable.Values.Any(x => CanClaimLogin(user, x, now)) &&
                user.CashShopNewbieAttendance.Add(User.GetDailyMissionDay(now)))
                JsonDb.Save();
        }
    }

    private static bool GrantFirstDay(User user, int offerId, ref NetRewardData reward)
    {
        var data = GameData.Instance;
        if (!data.LoginPackageShopTable.TryGetValue(offerId, out var offer))
            return false;

        var day = data.LoginPackageListTable.Values.SingleOrDefault(x => x.LoginGroupId == offer.LoginGroupId && x.Day == 1);
        if (day == null || user.CashShopNewbieLoginClaims.Contains(day.Id) ||
            !InAppPurchaseHelper.GrantPackageGroup(user, day.PackageGroupId, ref reward))
            return false;

        user.CashShopNewbieLoginClaims.Add(day.Id);
        return true;
    }

    internal static void QueueMissingFirstDayReceipts(User user)
    {
        var data = GameData.Instance;
        foreach (var row in data.NewbiePackageShopTable.Values)
        {
            if (row.NewbiePackageType != NewbiePackageType.LoginPackage ||
                !user.CashShopNewbiePurchases.ContainsKey(row.Id) ||
                !data.LoginPackageShopTable.TryGetValue(row.NewbiePackageId, out var offer))
                continue;

            InAppPurchaseHelper.QueueRecoveredLoginReward(user, offer.MidasProductId, offer.Id);
        }
    }

    internal static NetRewardData? RecoverFirstDay(User user, int offerId)
    {
        var reward = new NetRewardData { PassPoint = new NetPassPointData() };
        return GrantFirstDay(user, offerId, ref reward) ? reward : null;
    }

    internal static NetNewbiePackageState GetState(User user, DateTime? registration, DateTime now)
    {
        // The client builds both packages from this answer on every login and the lobby stays empty if one
        // is missing, so expired packages are sent too (closed). Visible ones go last and take precedence.
        var state = new NetNewbiePackageState { ActivatedAt = Timestamp.FromDateTime(registration ?? DateTime.UnixEpoch) };

        var data = GameData.Instance;
        foreach (var (row, visible) in data.NewbiePackageShopTable.Values
                     .Select(x => (Row: x, Visible: IsVisible(user, x, registration, now)))
                     .OrderBy(x => x.Visible).ThenBy(x => x.Row.Id))
        {
            if (row.NewbiePackageType == NewbiePackageType.OnePagePackage)
            {
                state.Onepage = new()
                {
                    OnepagePackageShopId = row.NewbiePackageId,
                    IsPurchased = user.CashShopNewbiePurchases.ContainsKey(row.Id)
                };
                continue;
            }

            if (!data.LoginPackageShopTable.TryGetValue(row.NewbiePackageId, out var offer))
                continue;
            var login = new NetNewbieLoginPackageState { LoginPackageShopId = offer.Id };
            if (user.CashShopNewbiePurchases.TryGetValue(row.Id, out var purchasedAt))
            {
                login.ActivatedAtTicks = purchasedAt.Ticks;
                // The tab header adds PurchasePeriod to the outer activation date.
                // Align that timer with the claim deadline and keep the actual purchase time in LoginPackage.
                if (visible)
                {
                    var claimDeadline = purchasedAt.AddDays(offer.ExtraPeriod);
                    state.ActivatedAt = Timestamp.FromDateTime(
                        DateTime.SpecifyKind(claimDeadline.AddDays(-row.PurchasePeriod), DateTimeKind.Utc));
                }
                var firstDay = User.GetDailyMissionDay(purchasedAt);
                login.AttendanceDayCount = user.CashShopNewbieAttendance.Count(x => x >= firstDay);
            }
            foreach (var day in data.LoginPackageListTable.Values.Where(x => x.LoginGroupId == offer.LoginGroupId).OrderBy(x => x.Day))
            {
                login.Days.Add(new NetNewbieLoginPackageDay
                {
                    LoginPackageListId = day.Id,
                    Status = user.CashShopNewbieLoginClaims.Contains(day.Id) ? NewbieLoginPackageDayStatus.Rewarded :
                        CanClaimLogin(user, row, now) && login.AttendanceDayCount >= day.Day
                            ? NewbieLoginPackageDayStatus.Rewardable : NewbieLoginPackageDayStatus.NotOpen
                });
            }
            state.LoginPackage = login;
        }
        return state;
    }
}

[GameRequest("/inappshop/newbiepackage/get")]
public sealed class GetNewbiePackages : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        _ = await ReadData<ReqGetNewbiePackage>();
        var user = GetUser();
        var now = DateTime.UtcNow;
        NewbiePackages.RecordAttendance(user, now);
        NetNewbiePackageState state;
        lock (user)
        {
            NewbiePackages.QueueMissingFirstDayReceipts(user);
            state = NewbiePackages.GetState(user, NewbiePackages.Registration(user, GameContext), now);
        }
        await WriteDataAsync(new ResGetNewbiePackage { State = state });
    }
}

[GameRequest("/inappshop/newbiepackage/receive")]
public sealed class ReceiveNewbieLoginPackage : LobbyMessage
{
    protected override async Task HandleAsync()
    {
        var request = await ReadData<ReqReceiveNewbieLoginPackage>();
        var user = GetUser();
        var now = DateTime.UtcNow;
        var reward = new NetRewardData();
        NetNewbieLoginPackageState? login;
        lock (user)
        {
            var registration = NewbiePackages.Registration(user, GameContext);
            login = NewbiePackages.GetState(user, registration, now).LoginPackage;
            if (login?.Days.Any(x => x.LoginPackageListId == request.LoginPackageListId &&
                                     x.Status == NewbieLoginPackageDayStatus.Rewardable) == true &&
                GameData.Instance.LoginPackageListTable.TryGetValue(request.LoginPackageListId, out var day) &&
                InAppPurchaseHelper.GrantPackageGroup(user, day.PackageGroupId, ref reward))
            {
                user.CashShopNewbieLoginClaims.Add(day.Id);
                JsonDb.Save();
                login = NewbiePackages.GetState(user, registration, now).LoginPackage;
            }
        }
        await WriteDataAsync(new ResReceiveNewbieLoginPackage { Reward = reward, LoginPackage = login });
    }
}
