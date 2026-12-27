using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace Satellite.Server;

// The prices by Loot > Filters > Prices, whoever is playing: "flea" the flea's price, "trader" the most a trader
// pays, "most" (the default) whichever of the two is more. No player's profile counts (their level, the traders they
// have unlocked, their loyalty): a Fika headless's profile, level 1 with no flea, priced everything at a trader's.
// A trader counts when it buys that kind of item, and pays the handbook price less its buy coefficient at its best
// loyalty level (Fence too). The flea counts only for an item the game lets onto it.
public partial class LiveMapRoute
{
    // every trader that buys things, with its best buy coefficient (made once: the traders don't change in a game)
    private sealed record Seller((TraderBase Trader, double Coefficient)[] Traders);

    private Seller? _seller;

    // (under _namesLock)
    private Seller SellerOf()
    {
        if (_seller != null)
        {
            return _seller;
        }

        var traders = new List<(TraderBase, double)>();
        if (services.GetService(typeof(TradersTable)) is TradersTable table)
        {
            foreach (var (_, trader) in table)
            {
                if (trader?.Base is { ItemsBuy: not null, LoyaltyLevels: { Count: > 0 } levels } trade)
                {
                    traders.Add((trade, levels.Min(l => (double?)l.BuyPriceCoefficient ?? 100)));
                }
            }
        }

        return _seller = new Seller(traders.ToArray());
    }

    // the most a trader pays for a kind of item, in roubles (0: none of them buys it)
    private double TraderPrice(string tpl, Seller seller)
    {
        if (!MongoId.IsValidMongoId(tpl))
        {
            return 0;
        }

        _handbook ??= (templates.Handbook?.Items ?? []).GroupBy(i => i.Id.ToString()).ToDictionary(g => g.Key, g => g.First().Price ?? 0);
        var handbook = _handbook.GetValueOrDefault(tpl);
        if (handbook <= 0)
        {
            return 0;
        }

        // the item and the kinds it's of, up to the root
        var kinds = new List<MongoId>();
        var at = new MongoId(tpl);
        for (var i = 0; i < 16 && templates.Items.TryGetValue(at, out var item); i++)
        {
            kinds.Add(at);
            var parent = item.Parent;
            if (!MongoId.IsValidMongoId(parent.ToString()) || parent == at)
            {
                break;
            }

            at = parent;
        }

        double best = 0;
        foreach (var (trader, coefficient) in seller.Traders)
        {
            if (!Buys(trader.ItemsBuy, kinds) || Buys(trader.ItemsBuyProhibited, kinds))
            {
                continue;
            }

            best = Math.Max(best, handbook * (100 - coefficient) / 100);
        }

        return best;
    }

    private static bool Buys(ItemBuyData? list, List<MongoId> kinds) =>
        list != null && kinds.Count > 0 && (list.IdList?.Contains(kinds[0]) == true || kinds.Any(k => list.Category?.Contains(k) == true));

    // whether the game lets a kind of item onto the flea
    private bool FleaSells(string tpl) =>
        MongoId.IsValidMongoId(tpl) && templates.Items.TryGetValue(new MongoId(tpl), out var item) && item.Properties?.CanSellOnRagfair == true;
}
