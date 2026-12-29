using MainServer.CharacterServer.DTOs;

namespace MainServer.CharacterServer.Services
{
    public interface ICharacterService
    {
        Task<IReadOnlyList<CharacterResponse>> GetMyCharactersAsync(long userId);
        Task<CharacterResponse?> GetCharacterAsync(long userId, long characterId);
        Task<CharacterResponse?> GetCharacterForServerAsync(long characterId);
        Task<CharacterResponse> CreateAsync(long userId, CreateCharacterRequest request);
        Task<CharacterResponse?> UpdateCustomizationAsync(long userId, long characterId, UpdateCharacterCustomizationRequest request);
        Task<CharacterResponse?> ApplyKillRewardsAsync(long characterId, ApplyKillRewardsRequest request);
        Task<CharacterResponse?> EquipItemAsync(long userId, long characterId, EquipItemRequest request);
        Task<CharacterResponse?> UnequipItemAsync(long userId, long characterId, string equipSlot);
        Task<CharacterResponse?> ConsumeItemAsync(long characterId, string itemId);

        // 서버 간 API 전용: GameServer가 판정한 상점 거래를 저장한다. 캐릭터가 없으면 null, 거부되면 응답의 _reason에 사유.
        Task<ShopTradeResponse?> ApplyShopTradeAsync(long characterId, ShopTradeRequest request);

        Task<CharacterQuestsResponse?> GetQuestsAsync(long characterId);
        Task<bool> SaveQuestProgressAsync(long characterId, string questId, SaveQuestProgressRequest request);
        Task<CompleteQuestResponse?> CompleteQuestAsync(long characterId, CompleteQuestRequest request);

        // 서버 간 API 전용: 장착하지 않은 itemId를 수량과 상관없이 모두 없앤다. 없어도 성공, 캐릭터가 없으면 false.
        Task<bool> RemoveAllItemAsync(long characterId, string itemId);
        Task<CharacterResponse?> RemoveItemAsync(long userId, long characterId, string itemId);
        Task<CharacterResponse?> TouchLastLoginAsync(long userId, long characterId);
        Task<bool> DeleteCharacterAsync(long userId, long characterId);
        Task<SkillStateResponse?> GetSkillStateAsync(long characterId);
        Task<bool> SaveSkillStateAsync(long characterId, SaveSkillStateRequest request);
    }
}
