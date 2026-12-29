using System.Collections.Generic;
using System.IO;

namespace Incheol.Modules.Networking
{
    // 서버 Shared/Networking/Packets/S2CShopOpenResult.cs의 ShopResult와 같은 번호를 써야 한다.
    public enum GameShopResult : byte
    {
        Success = 0,
        TooFar = 1,
        NotTradable = 2,
        NotEnoughGold = 3,
        NotEnoughItems = 4,
        ItemEquipped = 5,
        StackFull = 6,
        Failed = 7,
        TooFast = 8
    }

    public class GameShopPriceEntry
    {
        public string ItemId;
        public int Price;
    }

    // 서버 Shared/Networking/Packets/S2CShopOpenResult.cs와 형식이 동일해야 한다.
    // Stock은 이 상점이 파는 목록(구매가), SellPrices는 상점이 사 주는 가격(매입가)이다.
    public class GameShopOpenResultPacket
    {
        public string ShopId;
        public GameShopResult Result;
        public List<GameShopPriceEntry> Stock = new();
        public List<GameShopPriceEntry> SellPrices = new();

        public static GameShopOpenResultPacket Decode(byte[] body) => GameBinaryPacket.Read(body, reader => new GameShopOpenResultPacket
        {
            ShopId = reader.ReadString(),
            Result = (GameShopResult)reader.ReadByte(),
            Stock = ReadPrices(reader),
            SellPrices = ReadPrices(reader)
        });

        private static List<GameShopPriceEntry> ReadPrices(BinaryReader reader)
        {
            int count = reader.ReadInt32();
            var prices = new List<GameShopPriceEntry>(count);
            for (int i = 0; i < count; i++)
            {
                prices.Add(new GameShopPriceEntry { ItemId = reader.ReadString(), Price = reader.ReadInt32() });
            }

            return prices;
        }
    }
}
