using System.Collections.Generic;
using System.IO;

namespace Incheol.Modules.Networking
{
    // 서버 Shared/Networking/Packets/S2CSkillBookNotify.cs의 SkillProgressInfo와 필드 순서가 반드시 일치해야 한다.
    // Grade는 1 초급, 2 중급, 3 고급. Level은 등급 안의 1~10. Proficiency는 현재 레벨에서 쌓은 숙련도,
    // PromotionProgress는 지금 등급에서 승급 조건을 채운 횟수(액티브만)다.
    public class GameSkillProgressInfo
    {
        public string SkillId = string.Empty;
        public byte Grade;
        public byte Level;
        public int Proficiency;
        public int PromotionProgress;

        public static GameSkillProgressInfo ReadFrom(BinaryReader reader)
        {
            return new GameSkillProgressInfo
            {
                SkillId = reader.ReadString(),
                Grade = reader.ReadByte(),
                Level = reader.ReadByte(),
                Proficiency = reader.ReadInt32(),
                PromotionProgress = reader.ReadInt32()
            };
        }
    }

    // 서버 Shared/Networking/Packets/S2CSkillBookNotify.cs와 형식이 동일해야 한다.
    // 본인의 스킬 진행도 전체(습득한 노드와 등급/레벨/숙련도). 입장 직후와 습득 직후에 온다.
    public class GameSkillBookNotifyPacket
    {
        public List<GameSkillProgressInfo> Skills = new List<GameSkillProgressInfo>();

        public static GameSkillBookNotifyPacket Decode(byte[] body) => GameBinaryPacket.Read(body, reader =>
        {
            var notify = new GameSkillBookNotifyPacket();
            int count = reader.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                notify.Skills.Add(GameSkillProgressInfo.ReadFrom(reader));
            }

            return notify;
        });
    }
}
