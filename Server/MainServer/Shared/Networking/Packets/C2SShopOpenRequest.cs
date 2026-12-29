namespace Shared.Networking.Packets
{
    // 상점 목록 요청. ShopId는 상인의 NPC 종류 이름(클라이언트 NpcType, 예: "BlackSmith")이다.
    public class C2SShopOpenRequest
    {
        public long PlayerId { get; set; }
        public string ShopId { get; set; } = string.Empty;

        public byte[] Encode() => BinaryPacket.Write(writer =>
        {
            writer.Write(PlayerId);
            writer.Write(ShopId);
        });

        public static C2SShopOpenRequest Decode(byte[] body) => BinaryPacket.Read(body, reader => new C2SShopOpenRequest
        {
            PlayerId = reader.ReadInt64(),
            ShopId = reader.ReadString()
        });
    }
}
