namespace Shared.Networking.Packets
{
    // 구매/매입 요청. 가격은 보내지 않는다 - 서버가 Shops.json으로 계산한다.
    public class C2SShopTradeRequest
    {
        public long PlayerId { get; set; }
        public string ShopId { get; set; } = string.Empty;
        public string ItemId { get; set; } = string.Empty;
        public int Quantity { get; set; }
        public bool IsBuy { get; set; }

        public byte[] Encode() => BinaryPacket.Write(writer =>
        {
            writer.Write(PlayerId);
            writer.Write(ShopId);
            writer.Write(ItemId);
            writer.Write(Quantity);
            writer.Write(IsBuy);
        });

        public static C2SShopTradeRequest Decode(byte[] body) => BinaryPacket.Read(body, reader => new C2SShopTradeRequest
        {
            PlayerId = reader.ReadInt64(),
            ShopId = reader.ReadString(),
            ItemId = reader.ReadString(),
            Quantity = reader.ReadInt32(),
            IsBuy = reader.ReadBoolean()
        });
    }
}
