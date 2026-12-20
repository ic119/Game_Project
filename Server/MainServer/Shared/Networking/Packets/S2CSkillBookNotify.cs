namespace Shared.Networking.Packets
{
    // 습득한 노드 하나의 진행도(S2CSkillBookNotify/S2CSkillProgressNotify 안에 들어간다). Grade는 1 초급, 2 중급, 3 고급. Level은 등급 안의 1~10.
    // Proficiency는 현재 레벨에서 쌓은 숙련도, PromotionProgress는 지금 등급에서 승급 조건을 채운 횟수(액티브만, 패시브는 0)다.
    public class SkillProgressInfo
    {
        public string SkillId { get; set; } = string.Empty;
        public byte Grade { get; set; }
        public byte Level { get; set; }
        public int Proficiency { get; set; }
        public int PromotionProgress { get; set; }

        public void WriteTo(BinaryWriter writer)
        {
            writer.Write(SkillId);
            writer.Write(Grade);
            writer.Write(Level);
            writer.Write(Proficiency);
            writer.Write(PromotionProgress);
        }

        public static SkillProgressInfo ReadFrom(BinaryReader reader) => new()
        {
            SkillId = reader.ReadString(),
            Grade = reader.ReadByte(),
            Level = reader.ReadByte(),
            Proficiency = reader.ReadInt32(),
            PromotionProgress = reader.ReadInt32()
        };
    }

    // 본인의 스킬 진행도 전체(S2C). 입장 직후와 습득 직후에 온다. PlayerInfo를 키우지 않고 따로 보낸다 - PlayerInfo는 주변 플레이어에게도
    // 브로드캐스트되는 구조라 남의 스킬 진행도까지 실어 보낼 필요가 없다. 핫바는 Game_HotbarNotify로 따로 온다.
    public class S2CSkillBookNotify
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

        public static S2CSkillBookNotify Decode(byte[] body) => BinaryPacket.Read(body, reader =>
        {
            var notify = new S2CSkillBookNotify();
            int count = reader.ReadInt32();
            for (int i = 0; i < count; i++)
            {
                notify.Skills.Add(SkillProgressInfo.ReadFrom(reader));
            }

            return notify;
        });
    }
}
