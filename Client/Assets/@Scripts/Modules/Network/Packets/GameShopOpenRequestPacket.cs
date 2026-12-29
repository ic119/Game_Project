namespace Incheol.Modules.Networking
{
    // 서버 Shared/Networking/Packets/C2SShopOpenRequest.cs와 형식이 동일해야 한다.
    public class GameShopOpenRequestPacket
    {
        public long PlayerId;
        public string ShopId = string.Empty;

        public byte[] Encode() => GameBinaryPacket.Write(writer =>
        {
            writer.Write(PlayerId);
            writer.Write(ShopId);
        });
    }
}
