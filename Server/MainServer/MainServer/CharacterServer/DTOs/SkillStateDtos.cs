namespace MainServer.CharacterServer.DTOs
{
    // GameServer(TCP)와 주고받는 캐릭터 스킬 상태(서버 간 API 전용). 저장은 항상 "전체 상태"를 보내 통째로 바꾼다 -
    // 같은 요청이 두 번 와도 결과가 같고(멱등), _revision이 이미 저장된 값 이하면 무시해 늦게 도착한 옛 상태가 새 상태를 덮지 않는다.
    // _grade는 1 초급, 2 중급, 3 고급. _hotbarSlot은 숫자 키 1~4 또는 null(핫바에 없음).
    public record CharacterSkillDto(string _skillId, int _grade, int _level, int _proficiency, int _promotionProgress, int? _hotbarSlot);

    public record SkillStateResponse(long _revision, List<CharacterSkillDto> _skills);

    public record SaveSkillStateRequest(long _revision, List<CharacterSkillDto> _skills);
}
