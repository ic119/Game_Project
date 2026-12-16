namespace Shared.Networking.Packets
{
    // 스킬 트리 노드 습득 요청(C2S). 비용은 없고, 서버가 "노드가 있는지, 이미 습득했는지, 선행 노드가 요구 단계(ParentMinStep)에 도달했는지"를
    // 판정해 결과를 Game_SkillLearnResult로, 바뀐 습득 목록을 Game_SkillBookNotify로 돌려준다.
    public class C2SSkillLearnRequest
    {
        public long PlayerId { get; set; }
        public string SkillId { get; set; } = string.Empty;

        public byte[] Encode() => BinaryPacket.Write(writer =>
        {
            writer.Write(PlayerId);
            writer.Write(SkillId);
        });

        public static C2SSkillLearnRequest Decode(byte[] body) => BinaryPacket.Read(body, reader => new C2SSkillLearnRequest
        {
            PlayerId = reader.ReadInt64(),
            SkillId = reader.ReadString()
        });
    }
}
