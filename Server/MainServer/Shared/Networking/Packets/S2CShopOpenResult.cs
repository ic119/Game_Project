namespace Shared.Networking.Packets
{
    // 상점 요청의 결과 코드. 값은 번호로 주고받으므로 기존 값을 바꾸지 말고 끝에 추가한다(클라이언트 GameShopResult와 같은 번호).
    public enum ShopResult : byte
    {
        Success = 0,
        TooFar = 1,          // 상인 근처가 아니다(사망 상태 포함)
        NotTradable = 2,     // 팔지 않는 물건이거나 거래할 수 없는 아이템/수량
        NotEnoughGold = 3,
        NotEnoughItems = 4,
        ItemEquipped = 5,
        StackFull = 6,       // 더 가질 수 없다(장비는 종류당 1개)
        Failed = 7,          // 서버 저장 실패
        TooFast = 8          // 요청 간격이 너무 짧다
    }

    // C2SShopOpenRequest의 결과(요청자 본인에게만). 성공이면 이 상점이 파는 목록과, 상점이 사 주는 가격 전체가 담긴다.
    public class S2CShopOpenResult
    {
        public string ShopId { get; set; } = string.Empty;
        public ShopResult Result { get; set; }
        public List<(string ItemId, int Price)> Stock { get; set; } = new();
        public List<(string ItemId, int Price)> SellPrices { get; set; } = new();

        public byte[] Encode() => BinaryPacket.Write(writer =>
        {
            writer.Write(ShopId);
            writer.Write((byte)Result);
            WritePrices(writer, Stock);
            WritePrices(writer, SellPrices);
        });

        public static S2CShopOpenResult Decode(byte[] body) => BinaryPacket.Read(body, reader => new S2CShopOpenResult
        {
            ShopId = reader.ReadString(),
            Result = (ShopResult)reader.ReadByte(),
            Stock = ReadPrices(reader),
            SellPrices = ReadPrices(reader)
        });

        private static void WritePrices(BinaryWriter writer, List<(string ItemId, int Price)> prices)
        {
            writer.Write(prices.Count);
            foreach (var (itemId, price) in prices)
            {
                writer.Write(itemId);
                writer.Write(price);
            }
        }

        private static List<(string ItemId, int Price)> ReadPrices(BinaryReader reader)
        {
            int count = reader.ReadInt32();
            var prices = new List<(string ItemId, int Price)>(count);
            for (int i = 0; i < count; i++)
            {
                string itemId = reader.ReadString();
                int price = reader.ReadInt32();
                prices.Add((itemId, price));
            }

            return prices;
        }
    }
}
