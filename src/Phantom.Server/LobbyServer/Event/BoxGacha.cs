using Google.Protobuf;
using Phantom.Server.Data;
using Phantom.Server.Database;
using Phantom.Server.Utils;
using System.Security.Cryptography;

namespace Phantom.Server.LobbyServer.Event;

internal static class BoxGacha
{
    internal static ResGetEventBoxGacha Get(User user, int eventId)
    {
        lock (user)
        {
            var response = new ResGetEventBoxGacha();
            if (!GameData.Instance.EventBoxGachaTable.Values.Any(x => x.EventId == eventId))
                return response;
            var state = State(user, eventId);
            response.GachaCount = state.BoxRewardOrders.Count;
            response.RewardOrders.AddRange(state.BoxRewardOrders);
            return response;
        }
    }

    private static EventData State(User user, int eventId)
    {
        if (!user.EventInfo.TryGetValue(eventId, out var state))
            user.EventInfo[eventId] = state = new EventData();
        return state;
    }

    internal static ResExecuteEventBoxGacha Execute(User user, int eventId, int currentCount)
    {
        lock (user)
        {
            var data = GameData.Instance;
            var response = new ResExecuteEventBoxGacha { Reward = new NetRewardData() };
            var box = data.EventBoxGachaTable.Values.FirstOrDefault(x => x.EventId == eventId);
            if (box == null)
                return response;
            var state = State(user, eventId);
            // CurrentCount is the number of draws already made, including zero for the first draw.
            if (currentCount != state.BoxRewardOrders.Count)
            {
                if (currentCount >= 0 && currentCount == state.BoxRewardOrders.Count - 1 &&
                    !string.IsNullOrEmpty(state.LastBoxDrawResponse))
                    return ResExecuteEventBoxGacha.Parser.ParseFrom(Convert.FromBase64String(state.LastBoxDrawResponse));

                response.RewardOrders.AddRange(state.BoxRewardOrders);
                return response;
            }
            var rewards = data.EventBoxGachaRewardTable.Values
                .Where(x => x.Group == box.GachaRewardGroup && !state.BoxRewardOrders.Contains(x.Order)).ToList();
            var prices = data.EventBoxGachaPriceTable.Values.Where(x => x.Group == box.PriceGroup);
            var rates = data.EventBoxGachaProbTable.Values.Where(x => x.Group == box.ProbGroup);
            int priceCount = currentCount + (prices.Any(x => x.Count == 0) ? 0 : 1);
            int rateCount = currentCount + (rates.Any(x => x.Count == 0) ? 0 : 1);
            var price = prices
                .FirstOrDefault(x => x.Count == priceCount);
            var probabilities = rates
                .Where(x => x.Count == rateCount && x.Rate > 0)
                .Where(x => rewards.Any(r => r.Order == x.Order)).ToList();
            if (price == null || probabilities.Count == 0 || price.ItemCount < 0)
                return response;
            var ticketStacks = user.Items
                .Where(x => x.ItemType == price.ItemId && x.Count > 0)
                .OrderByDescending(x => x.Count).ToList();
            bool currency = price.ItemType == RewardType.Currency;
            var freeStacks = user.Items.Where(x => box.FreeTicketItemId > 0 &&
                x.ItemType == box.FreeTicketItemId && x.Count > 0 &&
                (currency || x.ItemType != price.ItemId)).OrderByDescending(x => x.Count).ToList();
            int freeCost = (int)Math.Min(price.ItemCount, freeStacks.Sum(x => (long)x.Count));
            int paidCost = price.ItemCount - freeCost;
            if (paidCost > 0 && (currency
                ? user.GetCurrencyVal((CurrencyType)price.ItemId) < paidCost
                : ticketStacks.Sum(x => (long)x.Count) < paidCost))
                return response;
            long total = probabilities.Sum(x => (long)x.Rate);
            long roll = RandomNumberGenerator.GetInt32(0, checked((int)total));
            var selected = probabilities[0];
            foreach (var probability in probabilities)
            {
                selected = probability;
                roll -= probability.Rate;
                if (roll < 0) break;
            }
            var reward = rewards.Single(x => x.Order == selected.Order);
            var responseReward = new NetRewardData();
            int remainingFreeCost = freeCost;
            foreach (var stack in freeStacks)
            {
                if (remainingFreeCost == 0)
                    break;
                int spent = Math.Min(remainingFreeCost, stack.Count);
                user.RemoveItemBySerialNumber(stack.Isn, spent);
                if (response.FreeTicket == null)
                {
                    response.FreeTicket = new NetUserRedeemData
                    {
                        RedeemId = stack.Isn, Tid = stack.ItemType, Count = stack.Count
                    };
                }
                else
                    responseReward.UserItems.Add(NetUtils.ToNet(stack));
                remainingFreeCost -= spent;
            }
            if (paidCost > 0 && currency)
                user.SubtractCurrency((CurrencyType)price.ItemId, paidCost);
            else if (paidCost > 0)
            {
                int remainingCost = paidCost;
                foreach (var stack in ticketStacks)
                {
                    int spent = Math.Min(remainingCost, stack.Count);
                    if (spent == 0)
                        continue;
                    user.RemoveItemBySerialNumber(stack.Isn, spent);
                    var updated = NetUtils.ToNet(stack);
                    if (response.Ticket == null)
                        response.Ticket = updated;
                    else
                        responseReward.UserItems.Add(updated);
                    remainingCost -= spent;
                    if (remainingCost == 0)
                        break;
                }
            }
            RewardUtils.AddSingleObject(user, ref responseReward, reward.ItemId, reward.ItemType, reward.ItemCount);
            state.BoxRewardOrders.Add(reward.Order);
            response.Reward = responseReward;
            response.RewardOrders.AddRange(state.BoxRewardOrders);
            state.LastBoxDrawResponse = Convert.ToBase64String(response.ToByteArray());

            JsonDb.Save();
            return response;
        }
    }
}
