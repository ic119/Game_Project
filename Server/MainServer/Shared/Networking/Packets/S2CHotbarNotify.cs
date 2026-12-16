namespace Shared.Networking.Packets
{
    // 서버가 가진 핫바(숫자 1~4) 상태를 본인에게 알린다(S2C). 입장 직후와 핫바 배정 요청(Game_HotbarSetRequest)의 결과로 온다.
    // 클라이언트는 이 목록에 있는 스킬만 시전을 요청해야 한다(서버가 핫바에 없는 스킬은 NotOnHotbar로 거부한다). 빈 칸은 빈 문자열.
    public class S2CHotbarNotify
    {
        public List<string> SkillIds { get; set; } = new();

        public byte[] Encode() => BinaryPacket.Write(writer =>
        {
            writer.Write(SkillIds.Count);
            foreach (string id in SkillIds)
            {
                writer.Write(id);
            }
        });

        public static S2CHotbarNotify Decode(byte[] body) => BinaryPacket.Read(body, reader =>
        {
            var notify = new S2CHotbarNotify();
            int count = reader.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                notify.SkillIds.Add(reader.ReadString());
            }

            return notify;
        });
    }
}
