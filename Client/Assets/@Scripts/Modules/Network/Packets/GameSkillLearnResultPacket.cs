namespace Incheol.Modules.Networking
{
    // 서버 Shared/Networking/Packets/S2CSkillLearnResult.cs의 SkillLearnStatus와 값이 같아야 한다.
    public enum GameSkillLearnStatus : byte
    {
        Learned = 0,
        NoSkill = 1,
        AlreadyLearned = 2,
        ParentNotReady = 3,
        InvalidRequest = 4
    }

    // 서버 Shared/Networking/Packets/S2CSkillLearnResult.cs와 형식이 동일해야 한다.
    // 스킬 습득 요청의 결과(본인에게만). 습득했으면 바뀐 진행도가 Game_SkillBookNotify로 뒤이어 온다.
    public class GameSkillLearnResultPacket
    {
        public string SkillId = string.Empty;
        public GameSkillLearnStatus Status;

        public static GameSkillLearnResultPacket Decode(byte[] body) => GameBinaryPacket.Read(body, reader => new GameSkillLearnResultPacket
        {
            SkillId = reader.ReadString(),
            Status = (GameSkillLearnStatus)reader.ReadByte()
        });
    }
}
