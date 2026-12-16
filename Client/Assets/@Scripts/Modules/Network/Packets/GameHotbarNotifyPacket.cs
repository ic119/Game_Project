using System.Collections.Generic;

namespace Incheol.Modules.Networking
{
    // 서버 Shared/Networking/Packets/S2CHotbarNotify.cs와 형식이 동일해야 한다.
    // 서버가 가진 핫바(숫자 1~4) 상태. 입장 직후와 핫바 배정 요청의 결과로 온다. 빈 칸은 빈 문자열.
    public class GameHotbarNotifyPacket
    {
        public List<string> SkillIds = new List<string>();

        public static GameHotbarNotifyPacket Decode(byte[] body) => GameBinaryPacket.Read(body, reader =>
        {
            var notify = new GameHotbarNotifyPacket();
            int count = reader.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                notify.SkillIds.Add(reader.ReadString());
            }

            return notify;
        });
    }
}
