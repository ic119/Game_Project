namespace MainServer.CharacterServer.Entities
{
    // 캐릭터가 수락한 퀘스트 하나. 행이 없으면 아직 수락하지 않은 퀘스트다. 퀘스트 정의는 GameServer만 안다.
    public class CharacterQuest
    {
        public long CharacterId { get; set; }
        public string QuestId { get; set; } = null!;
        public bool Completed { get; set; }

        // 목표 순서대로의 진행 수량을 쉼표로 이은 값(예: "3,0").
        public string Progress { get; set; } = string.Empty;
        public DateTime AcceptedAt { get; set; }
        public DateTime? CompletedAt { get; set; }

        public Character Character { get; set; } = null!;
    }
}
