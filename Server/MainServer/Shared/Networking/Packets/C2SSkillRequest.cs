namespace Shared.Networking.Packets
{
    // 액티브 스킬 사용 요청(C2S). 시전할 스킬 id와 시전 방향만 보낸다. 서버는 "이 캐릭터가 습득했고, 핫바에 올려 두었고, 무기 조건을
    // 만족하는가"를 id로 판정하며, 쿨다운/마나/범위/피해도 모두 서버가 정한다. 위치도 보내지 않는다(서버가 아는 최신 위치 기준).
    // RotationY는 Unity yaw(도)이며, 범위 판정의 방향으로 쓰인다.
    public class C2SSkillRequest
    {
        public long PlayerId { get; set; }
        public string SkillId { get; set; } = string.Empty;
        public float RotationY { get; set; }

        public byte[] Encode() => BinaryPacket.Write(writer =>
        {
            writer.Write(PlayerId);
            writer.Write(SkillId);
            writer.Write(RotationY);
        });

        public static C2SSkillRequest Decode(byte[] body) => BinaryPacket.Read(body, reader => new C2SSkillRequest
        {
            PlayerId = reader.ReadInt64(),
            SkillId = reader.ReadString(),
            RotationY = reader.ReadSingle()
        });
    }
}
