using System.Collections.Generic;

namespace Incheol.Modules.Networking
{
    // 서버 Shared/Networking/Packets/S2CSkillProgressNotify.cs와 형식이 동일해야 한다.
    // 본인의 스킬 진행도 중 바뀐 노드만. 숙련을 인정한 시전/피격 때마다 온다 - 같은 id의 진행도를 이 값으로 바꾼다
    // (전체 목록은 입장/습득 때 Game_SkillBookNotify로 온다).
    public class GameSkillProgressNotifyPacket
    {
        public List<GameSkillProgressInfo> Skills = new List<GameSkillProgressInfo>();

        public static GameSkillProgressNotifyPacket Decode(byte[] body) => GameBinaryPacket.Read(body, reader =>
        {
            var notify = new GameSkillProgressNotifyPacket();
            int count = reader.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                notify.Skills.Add(GameSkillProgressInfo.ReadFrom(reader));
            }

            return notify;
        });
    }
}