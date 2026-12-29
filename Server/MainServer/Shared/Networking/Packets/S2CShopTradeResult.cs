namespace Shared.Networking.Packets
{
    // C2SShopTradeRequest의 결과(요청자 본인에게만). 성공일 때만 QuantityDelta/GoldDelta가 0이 아니며, 클라이언트는 그 값을
    // 자기 인벤토리/골드에 더한다. 절대값이 아닌 증감으로 보내는 이유: 저장 대기 중인 처치 보상은 클라이언트에 이미 반영돼 있다.
    public class S2CShopTradeResult
    {
        public string ShopId { get; set; } = string.Empty;
        public string ItemId { get; set; } = string.Empty;
        public ShopResult Result { get; set; }
        public int QuantityDelta { get; set; }
        public long GoldDelta { get; set; }

        public byte[] Encode() => BinaryPacket.Write(writer =>
        {
            writer.Write(ShopId);
            writer.Write(ItemId);
            writer.Write((byte)Result);
            writer.Write(QuantityDelta);
            writer.Write(GoldDelta);
        });

        public static S2CShopTradeResult Decode(byte[] body) => BinaryPacket.Read(body, reader => new S2CShopTradeResult
        {
            ShopId = reader.ReadString(),
            ItemId = reader.ReadString(),
            Result = (ShopResult)reader.ReadByte(),
            QuantityDelta = reader.ReadInt32(),
            GoldDelta = reader.ReadInt64()
        });
    }
}
