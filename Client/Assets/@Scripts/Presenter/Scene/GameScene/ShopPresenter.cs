using System;
using System.Collections.Generic;
using System.Linq;
using Incheol.Modules;
using Incheol.Modules.Networking;
using Incheol.View.UI;

namespace Incheol.Presenter.Scene
{
    /// <summary>
    /// 상점 창과 GameServer를 잇는다. 목록/가격/거래 판정은 서버가 하며, 여기서는 결과의 증감 값을 로컬 골드/인벤토리에 반영한다.
    /// </summary>
    public class ShopPresenter
    {
        private readonly LocalInventory inventory;
        private readonly Func<PlayerCharacterModel> playerProvider;
        private readonly Action refreshInventory;

        private UI_ShopView view;
        private object owner;
        private string shopId;
        private Action closed;
        private bool selling;
        private List<GameShopPriceEntry> stock = new();
        private readonly Dictionary<string, int> sellPrices = new();

        public ShopPresenter(LocalInventory inventory, Func<PlayerCharacterModel> playerProvider, Action refreshInventory)
        {
            this.inventory = inventory;
            this.playerProvider = playerProvider;
            this.refreshInventory = refreshInventory;

            if (GameServerConnectManager.Instance != null)
            {
                GameServerConnectManager.Instance.OnShopOpened += HandleShopOpened;
                GameServerConnectManager.Instance.OnShopTraded += HandleShopTraded;
            }
        }

        public void Dispose()
        {
            if (GameServerConnectManager.Instance != null)
            {
                GameServerConnectManager.Instance.OnShopOpened -= HandleShopOpened;
                GameServerConnectManager.Instance.OnShopTraded -= HandleShopTraded;
            }
        }

        public void AttachView(UI_ShopView shopView)
        {
            view = shopView;
            view.TradeRequested += HandleTradeRequested;
            view.Closed += HandleViewClosed;
        }

        /// <summary>newOwner(상인)의 구입 또는 판매 창을 연다. 열 수 없으면 바로 onClosed를 부른다.</summary>
        public void Open(object newOwner, string newShopId, string shopName, bool isSelling, Action onClosed)
        {
            if (view == null || view.IsOpen || playerProvider() == null)
            {
                onClosed?.Invoke();
                return;
            }

            owner = newOwner;
            shopId = newShopId;
            closed = onClosed;
            selling = isSelling;
            view.Open(shopName, selling);

            if (GameServerConnectManager.Instance == null || !GameServerConnectManager.Instance.SendShopOpen(shopId))
            {
                view.ShowMessage("서버에 연결돼 있지 않습니다.", true);
            }
        }

        /// <summary>oldOwner가 연 상점이면 닫는다(상인이 사라질 때).</summary>
        public void Close(object oldOwner)
        {
            if (owner != oldOwner || view == null)
            {
                return;
            }

            closed = null;
            view.Close();
        }

        private void HandleViewClosed()
        {
            Action callback = closed;
            owner = null;
            shopId = null;
            closed = null;
            callback?.Invoke();
        }

        private void HandleShopOpened(GameShopOpenResultPacket packet)
        {
            PlayerCharacterModel player = playerProvider();
            if (view == null || !view.IsOpen || packet.ShopId != shopId || player == null)
            {
                return;
            }

            if (packet.Result != GameShopResult.Success)
            {
                view.ShowMessage(Describe(packet.Result), true);
                return;
            }

            stock = packet.Stock;
            sellPrices.Clear();
            foreach (GameShopPriceEntry entry in packet.SellPrices)
            {
                sellPrices[entry.ItemId] = entry.Price;
            }

            view.ShowMessage(string.Empty);
            view.SetGold(player.Gold);
            RefreshList();
        }

        private void RefreshList()
        {
            // 판매 목록은 장착하지 않은 보유 아이템 중 상점이 사 주는 것(열쇠처럼 값이 없는 것은 빠진다).
            IEnumerable<ShopItemView> source = selling
                ? inventory.Items
                    .Where(stack => string.IsNullOrEmpty(stack.equipSlot) && sellPrices.ContainsKey(stack.itemId))
                    .Select(stack => new ShopItemView(stack.itemId, sellPrices[stack.itemId], FindItem(stack.itemId)))
                : stock.Select(entry => new ShopItemView(entry.ItemId, entry.Price, FindItem(entry.ItemId)));

            // 무기/갑옷/투구끼리 모으고, 그 안에서는 등급과 가격 순으로 보여준다.
            List<ShopItemView> items = source
                .OrderBy(item => item.Data != null ? (int)item.Data.equipSlotType : int.MaxValue)
                .ThenBy(item => item.Data != null ? (int)item.Data.itemGrade : int.MaxValue)
                .ThenBy(item => item.Price)
                .ToList();

            view.SetItems(items, OwnedCount, BuildEffectLine);
            if (!view.HasItems)
            {
                view.ShowMessage(selling ? "팔 수 있는 물건이 없습니다." : "지금은 팔고 있는 물건이 없습니다.");
            }
        }

        private void HandleTradeRequested(string itemId, int quantity)
        {
            if (GameServerConnectManager.Instance != null && GameServerConnectManager.Instance.SendShopTrade(shopId, itemId, quantity, isBuy: !selling))
            {
                view.SetPending(true);
            }
            else
            {
                view.ShowMessage("서버에 연결돼 있지 않습니다.", true);
            }
        }

        // 창을 닫은 뒤에 도착한 결과도 반영한다 - 서버에는 이미 저장됐다.
        private void HandleShopTraded(GameShopTradeResultPacket packet)
        {
            PlayerCharacterModel player = playerProvider();
            bool success = packet.Result == GameShopResult.Success;

            if (success && player != null)
            {
                player.ApplyGold(player.Gold + packet.GoldDelta);
                if (packet.QuantityDelta > 0)
                {
                    inventory.AddOrMerge(packet.ItemId, packet.QuantityDelta);
                }
                else
                {
                    inventory.RemoveQuantity(packet.ItemId, -packet.QuantityDelta);
                }

                refreshInventory();
            }

            if (view == null || !view.IsOpen || packet.ShopId != shopId)
            {
                return;
            }

            if (success)
            {
                ItemData data = FindItem(packet.ItemId);
                string itemName = data != null ? data.itemName : packet.ItemId;
                if (selling)
                {
                    RefreshList();
                }

                view.ShowMessage($"{itemName} {Math.Abs(packet.QuantityDelta)}개를 {(packet.QuantityDelta > 0 ? "샀습니다" : "팔았습니다")}.");
            }
            else
            {
                view.ShowMessage(Describe(packet.Result), true);
            }

            view.SetPending(false);
            if (player != null)
            {
                view.SetGold(player.Gold);
            }
        }

        // 구입 창은 가진 전부(장착 중 포함), 판매 창은 팔 수 있는 미장착 수량.
        private int OwnedCount(string itemId)
        {
            return inventory.Items
                .Where(stack => stack.itemId == itemId && (!selling || string.IsNullOrEmpty(stack.equipSlot)))
                .Sum(stack => stack.count);
        }

        // 같은 슬롯에 장착 중인 장비와 비교한 능력치 줄.
        private string BuildEffectLine(ItemData data)
        {
            InventoryItemStack equipped = data.itemType == ItemType.Eqiupment
                ? inventory.EquippedStacks().FirstOrDefault(stack => stack.equipSlot == data.equipSlotType.ToString())
                : null;

            PlayerCharacterModel player = playerProvider();
            return ItemDetailTextBuilder.BuildEffectLine(data, equipped != null ? FindItem(equipped.itemId) : null, player != null ? player.MaxHp : 0);
        }

        private static ItemData FindItem(string itemId)
        {
            return ItemDatabaseManager.Instance != null ? ItemDatabaseManager.Instance.FindById(itemId) : null;
        }

        private static string Describe(GameShopResult result)
        {
            return result switch
            {
                GameShopResult.TooFar => "상인에게 더 가까이 가야 합니다.",
                GameShopResult.NotTradable => "거래할 수 없는 물건입니다.",
                GameShopResult.NotEnoughGold => "골드가 부족합니다.",
                GameShopResult.NotEnoughItems => "보유 수량이 부족합니다.",
                GameShopResult.ItemEquipped => "장착 중인 장비입니다.",
                GameShopResult.StackFull => "더 가질 수 없습니다.",
                GameShopResult.TooFast => "잠시 후 다시 시도하세요.",
                _ => "거래에 실패했습니다. 잠시 후 다시 시도하세요."
            };
        }
    }
}
