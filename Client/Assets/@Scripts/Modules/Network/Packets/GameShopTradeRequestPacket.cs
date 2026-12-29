namespace Incheol.Modules.Networking
{
    // 서버 Shared/Networking/Packets/C2SShopTradeRequest.cs와 형식이 동일해야 한다.
    public class GameShopTradeRequestPacket
    {
        public long PlayerId;
        public string ShopId = string.Empty;
        public string ItemId = string.Empty;
        public int Quantity;
        public bool IsBuy;

        public byte[] Encode() => GameBinaryPacket.Write(writer =>
        {
            writer.Write(PlayerId);
            writer.Write(ShopId);
            writer.Write(ItemId);
            writer.Write(Quantity);
            writer.Write(IsBuy);
        });
    }
}
