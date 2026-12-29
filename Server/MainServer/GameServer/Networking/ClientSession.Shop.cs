using GameServer.Logging;
using GameServer.Maps;
using GameServer.Shops;
using Microsoft.Extensions.Logging;
using Shared.Networking;
using Shared.Networking.Packets;

namespace GameServer.Networking
{
    // 상점 목록과 구매/매입. 상인 근처인지, 무엇을 얼마에 거래하는지는 서버가 정하고, 골드/아이템 저장은 MainServer가 한 번에 한다.
    public partial class ClientSession
    {
        private static readonly TimeSpan MinShopRequestInterval = TimeSpan.FromMilliseconds(300);

        private DateTime _lastShopRequestAtUtc = DateTime.MinValue;

        private void HandleShopOpenRequest(byte[] body)
        {
            var request = C2SShopOpenRequest.Decode(body);

            if (_playerId is not { } playerId || request.PlayerId != playerId)
            {
                return;
            }

            var result = new S2CShopOpenResult { ShopId = request.ShopId, Result = CheckShopAccess(playerId, request.ShopId) };
            if (result.Result == ShopResult.Success)
            {
                ShopTable shops = ShopCatalog.Current;
                foreach (string itemId in shops.GetStock(request.ShopId))
                {
                    if (shops.TryGetBuyPrice(itemId, out int price))
                    {
                        result.Stock.Add((itemId, price));
                    }
                }

                result.SellPrices.AddRange(shops.GetSellPrices());
            }

            Send(OpCode.Game_ShopOpenResult, result.Encode());
        }

        private async Task HandleShopTradeRequestAsync(byte[] body, CancellationToken ct)
        {
            var request = C2SShopTradeRequest.Decode(body);

            if (_playerId is not { } playerId || request.PlayerId != playerId)
            {
                return;
            }

            var result = new S2CShopTradeResult { ShopId = request.ShopId, ItemId = request.ItemId };

            var now = DateTime.UtcNow;
            if (now - _lastShopRequestAtUtc < MinShopRequestInterval)
            {
                result.Result = ShopResult.TooFast;
            }
            else
            {
                _lastShopRequestAtUtc = now;
                await TradeAsync(playerId, request, result, ct);
            }

            Send(OpCode.Game_ShopTradeResult, result.Encode());
        }

        private async Task TradeAsync(long playerId, C2SShopTradeRequest request, S2CShopTradeResult result, CancellationToken ct)
        {
            result.Result = CheckShopAccess(playerId, request.ShopId);
            if (result.Result != ShopResult.Success)
            {
                return;
            }

            ShopTable shops = ShopCatalog.Current;
            TradeOrder order;
            bool isValid = request.IsBuy
                ? shops.TryCreateBuy(request.ShopId, request.ItemId, request.Quantity, out order)
                : shops.TryCreateSell(request.ShopId, request.ItemId, request.Quantity, out order);
            if (!isValid)
            {
                result.Result = ShopResult.NotTradable;
                return;
            }

            // 방금 얻은 골드/아이템은 아직 저장 중일 수 있다 - 저장이 끝난 뒤에 거래한다.
            await _killRewardSaver.WaitForPendingAsync(playerId, TimeSpan.FromSeconds(2), ct);

            Guid tradeId = Guid.NewGuid();
            ShopTradeResult saved = await _mainServerApi.ApplyShopTradeAsync(tradeId, playerId, order, ct);
            if (saved.Status == ShopTradeStatus.Unknown)
            {
                // 반영됐는지 알 수 없다. 같은 id로 한 번 더 보내면 MainServer가 두 번 반영하지 않는다.
                saved = await _mainServerApi.ApplyShopTradeAsync(tradeId, playerId, order, ct);
            }

            switch (saved.Status)
            {
                case ShopTradeStatus.Success:
                    result.QuantityDelta = order.QuantityDelta;
                    result.GoldDelta = order.GoldDelta;
                    break;
                case ShopTradeStatus.Rejected:
                    result.Result = ToShopResult(saved.Reason);
                    break;
                default:
                    Log.LogError("상점 거래 결과를 확인하지 못했습니다 (PlayerId={PlayerId}, TradeId={TradeId}, ItemId={ItemId}, Quantity={Quantity})",
                        playerId, tradeId, order.ItemId, order.QuantityDelta);
                    result.Result = ShopResult.Failed;
                    break;
            }
        }

        // 살아 있고, 지금 맵의 해당 상인 근처인지.
        private ShopResult CheckShopAccess(long playerId, string shopId)
        {
            if (!ShopCatalog.Current.HasShop(shopId))
            {
                return ShopResult.NotTradable;
            }

            if (_room is not { } room || _mapId is not { } mapId || !room.TryGetInfo(playerId, out PlayerInfo? player)
                || !MapDataCatalog.TryGet(mapId, out MapData map))
            {
                return ShopResult.TooFar;
            }

            lock (player)
            {
                return player.CurrentHp > 0 && map.IsNearNpc(shopId, player.X, player.Z) ? ShopResult.Success : ShopResult.TooFar;
            }
        }

        // MainServer의 TradeRejectReason 이름을 클라이언트에 보낼 코드로 바꾼다.
        internal static ShopResult ToShopResult(string reason) => reason switch
        {
            "NotEnoughGold" => ShopResult.NotEnoughGold,
            "NotEnoughItems" => ShopResult.NotEnoughItems,
            "ItemEquipped" => ShopResult.ItemEquipped,
            "StackFull" => ShopResult.StackFull,
            _ => ShopResult.Failed
        };
    }
}
