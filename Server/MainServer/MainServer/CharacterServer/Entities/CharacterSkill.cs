namespace MainServer.CharacterServer.Entities
{
    // 캐릭터가 습득한 스킬 트리 노드 하나(액티브/패시브/루트). 노드 정의(이름, 선행 노드, 수치)는 GameServer의 Skills/SkillDefinitions.json에 있고,
    // 여기에는 "누가 어느 노드를 어느 등급/레벨까지 올렸는지"만 저장한다. 습득/성장 판정은 GameServer가 하고 이 표는 그 결과를 통째로 받아 저장한다
    // (CharacterService.SaveSkillStateAsync). HotbarSlot은 숫자 키 1~4 중 이 스킬을 올린 칸이고, 핫바에 없으면 null이다.
    public class CharacterSkill
    {
        public long Id { get; set; }
        public long CharacterId { get; set; }
        public string SkillId { get; set; } = null!;

        // 등급(1 초급, 2 중급, 3 고급)과 등급 안의 레벨(1~10).
        public int Grade { get; set; } = 1;
        public int Level { get; set; } = 1;

        // 현재 레벨에서 쌓은 숙련도와, 승급 조건(마무리 처치 등)을 채운 횟수.
        public int Proficiency { get; set; }
        public int PromotionProgress { get; set; }

        public int? HotbarSlot { get; set; }
        public DateTime UpdatedAt { get; set; }

        public Character Character { get; set; } = null!;
    }
}
