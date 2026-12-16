namespace Shared.Networking.Packets
{
    // 핫바(숫자 1~4) 배정 요청(C2S). 4칸의 스킬 id를 한 번에 보낸다(빈 칸은 빈 문자열). 서버는 칸마다 "습득한 액티브 스킬인지,
    // 중복이 없는지"를 확인해 모두 맞을 때만 바꾸고, 결과(바뀌었든 아니든 서버가 가진 현재 핫바)를 Game_HotbarNotify로 돌려준다.
    public class C2SHotbarSetRequest
    {
        // 한 요청에 담을 수 있는 칸 수 상한(디코드 시 과도한 할당 방지). 서버는 정확히 4칸만 받아들인다.
        public const int MaxSlots = 8;

        public long PlayerId { get; set; }
        public List<string> SkillIds { get; set; } = new();

        public byte[] Encode() => BinaryPacket.Write(writer =>
        {
            writer.Write(PlayerId);
            writer.Write(SkillIds.Count);
            foreach (string id in SkillIds)
            {
                writer.Write(id);
            }
        });

        public static C2SHotbarSetRequest Decode(byte[] body) => BinaryPacket.Read(body, reader =>
        {
            var request = new C2SHotbarSetRequest { PlayerId = reader.ReadInt64() };
            int count = reader.ReadInt32();
            if (count < 0 || count > MaxSlots)
            {
                throw new InvalidDataException($"핫바 칸 수가 잘못됐습니다: {count}");
            }

            for (int i = 0; i < count; i++)
            {
                request.SkillIds.Add(reader.ReadString());
            }

            return request;
        });
    }
}
