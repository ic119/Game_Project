namespace Incheol.Modules.Networking
{
    // 서버 Shared/Networking/Packets/S2CShopTradeResult.cs와 형식이 동일해야 한다.
    // 성공이면 QuantityDelta/GoldDelta를 로컬 인벤토리/골드에 더한다(실패면 둘 다 0).
    public class GameShopTradeResultPacket
    {
        public string ShopId;
        public string ItemId;
        public GameShopResult Result;
        public int QuantityDelta;
        public long GoldDelta;

        public static GameShopTradeResultPacket Decode(byte[] body) => GameBinaryPacket.Read(body, reader => new GameShopTradeResultPacket
        {
            ShopId = reader.ReadString(),
            ItemId = reader.ReadString(),
            Result = (GameShopResult)reader.ReadByte(),
            QuantityDelta = reader.ReadInt32(),
            GoldDelta = reader.ReadInt64()
        });
    }
}
