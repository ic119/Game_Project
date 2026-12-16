namespace Incheol.Modules.Networking
{
    // 서버 Shared/Networking/Packets/C2SSkillRequest.cs와 형식이 동일해야 한다.
    // 액티브 스킬 사용 요청. 스킬 id와 시전 방향(yaw, 도)만 보낸다 - 습득/핫바/무기/쿨다운/마나 판정은 모두 서버가 한다.
    public class GameSkillRequestPacket
    {
        public long PlayerId;
        public string SkillId = string.Empty;
        public float RotationY;

        public byte[] Encode() => GameBinaryPacket.Write(writer =>
        {
            writer.Write(PlayerId);
            writer.Write(SkillId);
            writer.Write(RotationY);
        });
    }
}
