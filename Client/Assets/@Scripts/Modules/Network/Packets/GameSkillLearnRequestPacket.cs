namespace Incheol.Modules.Networking
{
    // 서버 Shared/Networking/Packets/C2SSkillLearnRequest.cs와 형식이 동일해야 한다.
    // 스킬 트리 노드 습득 요청(비용 없음). 선행 노드 단계 검증은 서버가 하고, 결과는 Game_SkillLearnResult로 온다.
    public class GameSkillLearnRequestPacket
    {
        public long PlayerId;
        public string SkillId = string.Empty;

        public byte[] Encode() => GameBinaryPacket.Write(writer =>
        {
            writer.Write(PlayerId);
            writer.Write(SkillId);
        });
    }
}
