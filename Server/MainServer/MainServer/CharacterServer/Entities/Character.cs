using MainServer.AuthServer.Entities;

namespace MainServer.CharacterServer.Entities
{
    public class Character
    {
        public long Id { get; set; }
        public long UserId { get; set; }
        public string Nickname { get; set; } = null!;
        public int HairIndex { get; set; }
        public int EyeIndex { get; set; }
        public int MouthIndex { get; set; }
        public int Str { get; set; }
        public int Agi { get; set; }
        public int Intel { get; set; }
        public int Level { get; set; } = 1;
        public int Exp { get; set; }
        public long Gold { get; set; }

        // 스킬 상태(CharacterSkill 행들)의 저장 버전. GameServer가 상태를 바꿀 때마다 올려 보내고, 이 값 이하의 저장 요청은 무시한다
        // (재시도/지연으로 늦게 도착한 옛 상태가 새 상태를 덮지 않게). 0이면 스킬 트리 전환 후 한 번도 저장하지 않은 캐릭터라
        // GameServer가 예전 레벨 해금 규칙으로 습득 상태를 만들어 저장한다(기존 캐릭터 이전).
        public long SkillRevision { get; set; }
        public DateTime? LastLoginAt { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime UpdatedAt { get; set; }
        public User User { get; set; } = null!;
    }
}
