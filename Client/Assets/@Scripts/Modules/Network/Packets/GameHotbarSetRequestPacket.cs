using System.Collections.Generic;

namespace Incheol.Modules.Networking
{
    // 서버 Shared/Networking/Packets/C2SHotbarSetRequest.cs와 형식이 동일해야 한다.
    // 핫바(숫자 1~4) 배정 요청. 4칸의 스킬 id를 한 번에 보낸다(빈 칸은 빈 문자열). 결과는 Game_HotbarNotify로 온다.
    public class GameHotbarSetRequestPacket
    {
        public long PlayerId;
        public List<string> SkillIds = new List<string>();

        public byte[] Encode() => GameBinaryPacket.Write(writer =>
        {
            writer.Write(PlayerId);
            writer.Write(SkillIds.Count);
            foreach (string id in SkillIds)
            {
                writer.Write(id ?? string.Empty);
            }
        });
    }
}
