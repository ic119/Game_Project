namespace Shared.Networking.Packets
{
    // 서버가 계산한 본인의 방어력을 본인에게만 알린다(레벨업, 장비 변경, 패시브 습득/승급). 클라이언트는 패시브 방어력 보정을
    // 알지 못해 자체 계산(StatGrowth + 장비)이 서버 값과 어긋나므로, 표시는 이 값으로 맞춘다. 전투 판정은 항상 서버 값을 쓴다.
    public class S2CPlayerDefenseUpdate
    {
        public long PlayerId { get; set; }
        public int Defense { get; set; }

        public byte[] Encode() => BinaryPacket.Write(writer =>
        {
            writer.Write(PlayerId);
            writer.Write(Defense);
        });

        public static S2CPlayerDefenseUpdate Decode(byte[] body) => BinaryPacket.Read(body, reader => new S2CPlayerDefenseUpdate
        {
            PlayerId = reader.ReadInt64(),
            Defense = reader.ReadInt32()
        });
    }
}
