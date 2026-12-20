namespace Shared.Networking.Packets
{
    // 스킬 등급 승급(S2C). 서버가 승급을 판정한 순간 본인과 그 플레이어를 보고 있는 사람에게 보낸다 - 캐릭터 주변 이펙트는 모두가 보고,
    // "어떤 스킬이 어떤 등급으로 올랐는지" 팝업은 본인(PlayerId가 자신)만 띄운다. Grade는 오른 뒤의 등급(2 중급, 3 고급)이다.
    public class S2CSkillGradeUpBroadcast
    {
        public long PlayerId { get; set; }
        public string SkillId { get; set; } = string.Empty;
        public byte Grade { get; set; }

        public byte[] Encode() => BinaryPacket.Write(writer =>
        {
            writer.Write(PlayerId);
            writer.Write(SkillId);
            writer.Write(Grade);
        });

        public static S2CSkillGradeUpBroadcast Decode(byte[] body) => BinaryPacket.Read(body, reader => new S2CSkillGradeUpBroadcast
        {
            PlayerId = reader.ReadInt64(),
            SkillId = reader.ReadString(),
            Grade = reader.ReadByte()
        });
    }
}
