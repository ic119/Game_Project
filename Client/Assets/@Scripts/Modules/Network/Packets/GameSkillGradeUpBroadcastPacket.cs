namespace Incheol.Modules.Networking
{
    // 서버 Shared/Networking/Packets/S2CSkillGradeUpBroadcast.cs와 형식이 동일해야 한다.
    // 스킬 등급 승급. 본인과 그 플레이어를 보고 있는 사람에게 온다 - 캐릭터 주변 이펙트는 모두, 팝업은 PlayerId가 자신일 때만 띄운다.
    // Grade는 오른 뒤의 등급(2 중급, 3 고급)이다.
    public class GameSkillGradeUpBroadcastPacket
    {
        public long PlayerId;
        public string SkillId = string.Empty;
        public byte Grade;

        public static GameSkillGradeUpBroadcastPacket Decode(byte[] body) => GameBinaryPacket.Read(body, reader => new GameSkillGradeUpBroadcastPacket
        {
            PlayerId = reader.ReadInt64(),
            SkillId = reader.ReadString(),
            Grade = reader.ReadByte()
        });
    }
}