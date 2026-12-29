using MainServer.CharacterServer.DTOs;
using MainServer.CharacterServer.Filters;
using MainServer.CharacterServer.Services;
using Microsoft.AspNetCore.Mvc;

namespace MainServer.CharacterServer.Controllers
{
    // GameServer만 호출하는 서버 간 API. 사용자 JWT가 아니라 InternalApiKey로 보호되며, 클라이언트는 호출할 수 없다.
    // 캐릭터 소유권 검증은 여기서 하지 않는다 - GameServer가 Game_EnterRequest 시점에 AccessToken으로 이미
    // 소유권을 확인한 세션의 characterId만 넘기기 때문이다(PlayerAuthValidator 참고).
    [ApiController]
    [Route("api/internal/characters")]
    [InternalApiKey]
    public class InternalCharacterController : ControllerBase
    {
        private readonly ICharacterService _characterService;

        public InternalCharacterController(ICharacterService characterService) => _characterService = characterService;

        // GET /api/internal/characters/{characterId} — 캐릭터 조회(GameServer가 장비 변경 후 전투 스탯을 다시 계산할 때)
        [HttpGet("{characterId:long}")]
        public async Task<IActionResult> GetCharacter(long characterId)
        {
            var result = await _characterService.GetCharacterForServerAsync(characterId);
            return result is null
                ? NotFound(new { message = "캐릭터를 찾을 수 없습니다." }) // 404
                : Ok(result); // 200
        }

        // POST /api/internal/characters/{characterId}/kill-rewards — GameServer가 계산한 몬스터 처치 보상(경험치/레벨/골드/아이템) 저장
        [HttpPost("{characterId:long}/kill-rewards")]
        public async Task<IActionResult> ApplyKillRewards(long characterId, [FromBody] ApplyKillRewardsRequest request)
        {
            // 보상 id가 없으면 중복 반영을 막을 수 없다 - 모든 보상이 같은 id(빈 값)로 묶여 첫 보상 이후 전부 무시되기도 한다.
            if (request._rewardId == Guid.Empty)
                return BadRequest(new { message = "보상 id가 없습니다." }); // 400

            var result = await _characterService.ApplyKillRewardsAsync(characterId, request);
            return result is null
                ? NotFound(new { message = "캐릭터를 찾을 수 없습니다." }) // 404
                : NoContent(); // 204 - GameServer는 응답 바디를 쓰지 않는다
        }

        // GET /api/internal/characters/{characterId}/skills — 스킬 상태(습득 노드/등급/레벨/숙련도/핫바)와 저장 버전. GameServer가 입장 시 읽는다.
        [HttpGet("{characterId:long}/skills")]
        public async Task<IActionResult> GetSkillState(long characterId)
        {
            var result = await _characterService.GetSkillStateAsync(characterId);
            return result is null
                ? NotFound(new { message = "캐릭터를 찾을 수 없습니다." }) // 404
                : Ok(result); // 200
        }

        // PUT /api/internal/characters/{characterId}/skills — GameServer가 판정한 스킬 상태 전체를 저장한다. 저장된 버전 이하의 요청은
        // 반영하지 않고 성공(204)으로 응답한다 - 재시도한 요청이 이미 반영된 뒤일 수 있으므로 같은 결과로 취급한다.
        [HttpPut("{characterId:long}/skills")]
        public async Task<IActionResult> SaveSkillState(long characterId, [FromBody] SaveSkillStateRequest request)
        {
            try
            {
                return await _characterService.SaveSkillStateAsync(characterId, request)
                    ? NoContent() // 204
                    : NotFound(new { message = "캐릭터를 찾을 수 없습니다." }); // 404
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message }); // 400
            }
        }

        // POST /api/internal/characters/{characterId}/trades — GameServer가 판정한 상점 거래 저장. 골드/수량이 모자라는 등
        // 적용할 수 없으면 409와 사유를 돌려준다.
        [HttpPost("{characterId:long}/trades")]
        public async Task<IActionResult> ApplyShopTrade(long characterId, [FromBody] ShopTradeRequest request)
        {
            if (request._tradeId == Guid.Empty || string.IsNullOrEmpty(request._itemId))
                return BadRequest(new { message = "거래 정보가 없습니다." }); // 400

            var result = await _characterService.ApplyShopTradeAsync(characterId, request);
            if (result is null)
                return NotFound(new { message = "캐릭터를 찾을 수 없습니다." }); // 404

            return result._reason == nameof(TradeRejectReason.None)
                ? Ok(result) // 200
                : Conflict(result); // 409
        }

        // GET /api/internal/characters/{characterId}/quests — 수락/완료한 퀘스트와 진행 수량. GameServer가 입장 시 읽는다.
        [HttpGet("{characterId:long}/quests")]
        public async Task<IActionResult> GetQuests(long characterId)
        {
            var result = await _characterService.GetQuestsAsync(characterId);
            return result is null
                ? NotFound(new { message = "캐릭터를 찾을 수 없습니다." }) // 404
                : Ok(result); // 200
        }

        // PUT /api/internal/characters/{characterId}/quests/{questId} — 퀘스트 수락과 진행 저장.
        [HttpPut("{characterId:long}/quests/{questId}")]
        public async Task<IActionResult> SaveQuestProgress(long characterId, string questId, [FromBody] SaveQuestProgressRequest request)
        {
            if (questId.Length > 64 || request._progress is null || request._progress.Count is 0 or > 8)
                return BadRequest(new { message = "퀘스트 정보가 잘못됐습니다." }); // 400

            return await _characterService.SaveQuestProgressAsync(characterId, questId, request)
                ? NoContent() // 204
                : NotFound(new { message = "캐릭터를 찾을 수 없습니다." }); // 404
        }

        // POST /api/internal/characters/{characterId}/quest-completions — 퀘스트 완료와 보상 저장. 받을 수 없으면 409와 사유.
        [HttpPost("{characterId:long}/quest-completions")]
        public async Task<IActionResult> CompleteQuest(long characterId, [FromBody] CompleteQuestRequest request)
        {
            if (request._completionId == Guid.Empty || string.IsNullOrEmpty(request._questId))
                return BadRequest(new { message = "퀘스트 정보가 없습니다." }); // 400

            var result = await _characterService.CompleteQuestAsync(characterId, request);
            if (result is null)
                return NotFound(new { message = "캐릭터를 찾을 수 없습니다." }); // 404

            return result._reason == nameof(QuestRejectReason.None)
                ? Ok(result) // 200
                : Conflict(result); // 409
        }

        // DELETE /api/internal/characters/{characterId}/items/{itemId} — 아이템을 수량과 상관없이 모두 삭제(던전 열쇠 회수).
        [HttpDelete("{characterId:long}/items/{itemId}")]
        public async Task<IActionResult> RemoveAllItem(long characterId, string itemId)
        {
            return await _characterService.RemoveAllItemAsync(characterId, itemId)
                ? NoContent() // 204
                : NotFound(new { message = "캐릭터를 찾을 수 없습니다." }); // 404
        }

        // POST /api/internal/characters/{characterId}/items/{itemId}/consume — 소비 아이템(물약 등) 1개 차감.
        // GameServer가 효과(회복)를 적용하기 직전에 호출한다. 보유하지 않은 아이템이면 400.
        [HttpPost("{characterId:long}/items/{itemId}/consume")]
        public async Task<IActionResult> ConsumeItem(long characterId, string itemId)
        {
            try
            {
                var result = await _characterService.ConsumeItemAsync(characterId, itemId);
                return result is null
                    ? NotFound(new { message = "캐릭터를 찾을 수 없습니다." }) // 404
                    : NoContent(); // 204
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message }); // 400
            }
        }
    }
}
