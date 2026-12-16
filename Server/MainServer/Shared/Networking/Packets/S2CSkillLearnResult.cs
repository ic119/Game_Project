namespace Shared.Networking.Packets
{
    // 스킬 습득 요청의 결과. 값은 바이트로 오가므로 번호를 바꾸지 않는다.
    public enum SkillLearnStatus : byte
    {
        Learned = 0,

        // 없는 노드, 또는 루트(처음부터 습득한 상태라 따로 습득하지 않는다).
        NoSkill = 1,

        AlreadyLearned = 2,

        // 선행 노드를 습득하지 않았거나 요구 단계(ParentMinStep)에 아직 도달하지 않았다.
        ParentNotReady = 3,

        InvalidRequest = 4
    }

    // 스킬 습득 요청의 결과(S2C, 본인에게만). 습득했으면 바뀐 습득 목록이 Game_SkillBookNotify로 뒤이어 온다.
    public class S2CSkillLearnResult
    {
        public string SkillId { get; set; } = string.Empty;
        public SkillLearnStatus Status { get; set; }

        public byte[] Encode() => BinaryPacket.Write(writer =>
        {
            writer.Write(SkillId);
            writer.Write((byte)Status);
        });

        public static S2CSkillLearnResult Decode(byte[] body) => BinaryPacket.Read(body, reader => new S2CSkillLearnResult
        {
            SkillId = reader.ReadString(),
            Status = (SkillLearnStatus)reader.ReadByte()
        });
    }
}
