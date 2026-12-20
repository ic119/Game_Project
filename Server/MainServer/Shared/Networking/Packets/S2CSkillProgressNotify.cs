namespace Shared.Networking.Packets
{
    // 본인의 스킬 진행도 중 바뀐 노드만(S2C). 숙련을 인정한 시전/피격 때마다 온다. 클라이언트는 같은 id의 진행도를 이 값으로 바꾼다
    // (전체 목록은 입장/습득 때 S2CSkillBookNotify로 온다). 등급이 올랐으면 Game_SkillGradeUpBroadcast가 따로 온다.
    public class S2CSkillProgressNotify
    {
        public List<SkillProgressInfo> Skills { get; set; } = new();

        public byte[] Encode() => BinaryPacket.Write(writer =>
        {
            writer.Write(Skills.Count);
            foreach (SkillProgressInfo skill in Skills)
            {
                skill.WriteTo(writer);
            }
        });

        public static S2CSkillProgressNotify Decode(byte[] body) => BinaryPacket.Read(body, reader =>
        {
            var notify = new S2CSkillProgressNotify();
            int count = reader.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                notify.Skills.Add(SkillProgressInfo.ReadFrom(reader));
            }

            return notify;
        });
    }
}
