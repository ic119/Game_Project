using GameServer.Items;
using System.Text.Json;

namespace GameServer.Shops
{
    // 거래 한 건의 서버 계산 결과. 수량/골드는 캐릭터 기준 증감이다(구매: 수량 +, 골드 -).
    public readonly record struct TradeOrder(string ItemId, int QuantityDelta, long GoldDelta, int MaxStack);

    // Shops/Shops.json의 내용. 가격과 상점별 판매 목록을 갖는다.
    // 가격을 ItemDefinitions.json이 아니라 여기에 두는 이유: 그 파일은 Unity의 "아이템 정의 서버 JSON 생성"이 통째로 덮어쓴다.
    // 매입은 어느 상점에서나 같은 가격으로 한다. 판매 목록이 비어 있는 상점도 매입은 할 수 있다.
    public sealed class ShopTable
    {
        public const int MaxTradeQuantity = 99;

        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly IReadOnlyDictionary<string, ItemDefinition> _items;
        private readonly Dictionary<string, int> _priceByItemId = new();
        private readonly Dictionary<string, List<string>> _stockByShopId = new();
        private readonly int _sellPercent;

        private ShopTable(ShopFile file, IReadOnlyDictionary<string, ItemDefinition> items)
        {
            _items = items;

            if (file.SellPercent is < 0 or > 100)
                throw new InvalidOperationException($"sellPercent는 0~100이어야 합니다: {file.SellPercent}");
            _sellPercent = file.SellPercent;

            // 장비는 등급별 가격을 기본으로 하고, itemPrices에 적은 아이템은 그 값이 우선한다. 둘 다 없으면 거래할 수 없다.
            foreach (var (itemId, definition) in items)
            {
                if (definition.EquipSlot is not null && definition.Grade is { } grade
                    && file.EquipmentPriceByGrade.TryGetValue(grade, out int gradePrice))
                {
                    AddPrice(itemId, gradePrice);
                }
            }

            foreach (var (itemId, price) in file.ItemPrices)
            {
                if (!items.ContainsKey(itemId))
                    throw new InvalidOperationException($"가격표에 없는 아이템이 있습니다: {itemId}");
                AddPrice(itemId, price);
            }

            foreach (var (shopId, shop) in file.Shops)
            {
                var stock = new List<string>();

                foreach (var (itemId, definition) in items)
                {
                    if (definition.EquipSlot is not null && definition.Grade is { } grade
                        && shop.SellsEquipmentGrades.Contains(grade) && _priceByItemId.ContainsKey(itemId))
                    {
                        stock.Add(itemId);
                    }
                }

                foreach (string itemId in shop.Items)
                {
                    if (!_priceByItemId.ContainsKey(itemId))
                        throw new InvalidOperationException($"'{shopId}' 상점의 '{itemId}'에 가격이 없거나 없는 아이템입니다.");
                    if (!stock.Contains(itemId))
                        stock.Add(itemId);
                }

                _stockByShopId.Add(shopId, stock);
            }
        }

        public static ShopTable Parse(string json, IReadOnlyDictionary<string, ItemDefinition> items)
        {
            ShopFile file = JsonSerializer.Deserialize<ShopFile>(json, JsonOptions)
                ?? throw new InvalidOperationException("상점 정의가 비어 있습니다.");
            return new ShopTable(file, items);
        }

        public IEnumerable<string> ShopIds => _stockByShopId.Keys;

        public bool HasShop(string shopId) => _stockByShopId.ContainsKey(shopId);

        public IReadOnlyList<string> GetStock(string shopId)
            => _stockByShopId.TryGetValue(shopId, out List<string>? stock) ? stock : Array.Empty<string>();

        public bool TryGetBuyPrice(string itemId, out int price) => _priceByItemId.TryGetValue(itemId, out price);

        // 상점이 사 주는 가격. 가격이 있는 아이템은 1 이상이다.
        public bool TryGetSellPrice(string itemId, out int price)
        {
            price = 0;
            if (!_priceByItemId.TryGetValue(itemId, out int buyPrice))
                return false;

            price = (int)Math.Max(1L, (long)buyPrice * _sellPercent / 100);
            return true;
        }

        // 가격이 있는 모든 아이템의 매입가.
        public IEnumerable<(string ItemId, int Price)> GetSellPrices()
        {
            foreach (string itemId in _priceByItemId.Keys)
            {
                TryGetSellPrice(itemId, out int price);
                yield return (itemId, price);
            }
        }

        // 구매: 그 상점의 판매 목록에 있는 아이템만. 한 번에 최대 중첩을 넘는 수량은 거부한다.
        public bool TryCreateBuy(string shopId, string itemId, int quantity, out TradeOrder order)
        {
            order = default;
            if (quantity is < 1 or > MaxTradeQuantity || !GetStock(shopId).Contains(itemId)
                || !TryGetBuyPrice(itemId, out int price) || quantity > _items[itemId].MaxStack)
            {
                return false;
            }

            // 겹쳐 가지는 아이템(물약, 재료)은 이미 가진 수량과 상관없이 살 수 있다. 장비처럼 하나만 가지는 것만 막는다.
            int maxStack = _items[itemId].MaxStack;
            int holdLimit = maxStack > 1 ? int.MaxValue : maxStack;
            order = new TradeOrder(itemId, quantity, -(long)price * quantity, holdLimit);
            return true;
        }

        // 매입: 상점이 있는 NPC라면 어디서든. 가격이 없는 아이템(열쇠 등)은 팔 수 없다.
        public bool TryCreateSell(string shopId, string itemId, int quantity, out TradeOrder order)
        {
            order = default;
            if (quantity is < 1 or > MaxTradeQuantity || !HasShop(shopId) || !TryGetSellPrice(itemId, out int price))
            {
                return false;
            }

            order = new TradeOrder(itemId, -quantity, (long)price * quantity, _items[itemId].MaxStack);
            return true;
        }

        private void AddPrice(string itemId, int price)
        {
            if (price <= 0)
                throw new InvalidOperationException($"가격은 1 이상이어야 합니다: {itemId}");
            if (ItemCatalog.IsKeyItemId(itemId))
                throw new InvalidOperationException($"열쇠는 거래할 수 없습니다: {itemId}");
            _priceByItemId[itemId] = price;
        }

        private sealed class ShopFile
        {
            public int SellPercent { get; init; }
            public Dictionary<string, int> EquipmentPriceByGrade { get; init; } = new();
            public Dictionary<string, int> ItemPrices { get; init; } = new();
            public Dictionary<string, ShopEntry> Shops { get; init; } = new();
        }

        private sealed class ShopEntry
        {
            public List<string> SellsEquipmentGrades { get; init; } = new();
            public List<string> Items { get; init; } = new();
        }
    }
}
