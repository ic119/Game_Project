namespace MainServer.CharacterServer.DTOs
{
    public record CharacterQuestDto(string _questId, bool _completed, List<int> _progress);

    public record CharacterQuestsResponse(List<CharacterQuestDto> _quests);

    public record SaveQuestProgressRequest(List<int> _progress);

    public record QuestItemDto(string _itemId, int _qty, int _maxStack);

    // GameServer가 판정한 퀘스트 완료. _consume은 가져갈 수집 아이템, _items는 보상 아이템이다.
    public record CompleteQuestRequest(Guid _completionId, string _questId, long _gold, List<QuestItemDto> _consume, List<QuestItemDto> _items);

    public record CompleteQuestResponse(string _reason);
}
