using MainServer.CharacterServer.DTOs;
using MainServer.CharacterServer.Entities;
using Microsoft.EntityFrameworkCore;

namespace MainServer.CharacterServer.Services
{
    // 퀘스트 진행 저장과 완료. 서버 간 API 전용이라 userId 소유권 검증을 하지 않는다.
    public partial class CharacterService
    {
        public async Task<CharacterQuestsResponse?> GetQuestsAsync(long characterId)
        {
            if (!await _db.Characters.AnyAsync(c => c.Id == characterId))
                return null;

            var quests = await _db.CharacterQuests.AsNoTracking().Where(q => q.CharacterId == characterId).ToListAsync();
            return new CharacterQuestsResponse(quests
                .Select(q => new CharacterQuestDto(q.QuestId, q.Completed, ParseProgress(q.Progress)))
                .ToList());
        }

        // 수락(행 추가)과 진행 저장을 함께 맡는다. 목표마다 큰 값을 남기므로 같은 요청을 다시 보내거나 늦게 도착해도 진행이 줄지 않는다.
        public async Task<bool> SaveQuestProgressAsync(long characterId, string questId, SaveQuestProgressRequest request)
        {
            await using var transaction = await BeginCharacterLockAsync(characterId);

            if (!await _db.Characters.AnyAsync(c => c.Id == characterId))
                return false;

            var quest = await _db.CharacterQuests.FirstOrDefaultAsync(q => q.CharacterId == characterId && q.QuestId == questId);
            if (quest is null)
            {
                quest = new CharacterQuest { CharacterId = characterId, QuestId = questId, AcceptedAt = DateTime.UtcNow };
                _db.CharacterQuests.Add(quest);
            }

            if (!quest.Completed)
            {
                var saved = ParseProgress(quest.Progress);
                quest.Progress = string.Join(',', request._progress
                    .Select((value, index) => Math.Max(value, index < saved.Count ? saved[index] : 0)));
            }

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();
            return true;
        }

        // 완료 표시, 수집 아이템 회수, 골드/아이템 보상을 한 트랜잭션으로 저장한다. 같은 _completionId는 한 번만 반영하며,
        // 중복 기록은 처치 보상과 같은 수령 기록 테이블을 함께 쓴다. 경험치/레벨은 GameServer가 처치 보상 경로로 저장한다.
        public async Task<CompleteQuestResponse?> CompleteQuestAsync(long characterId, CompleteQuestRequest request)
        {
            await using var transaction = await BeginCharacterLockAsync(characterId);

            var character = await _db.Characters.FirstOrDefaultAsync(c => c.Id == characterId);
            if (character is null)
                return null;

            if (await _db.KillRewardReceipts.AnyAsync(r => r.Id == request._completionId))
                return Result(QuestRejectReason.None);

            var quest = await _db.CharacterQuests.FirstOrDefaultAsync(q => q.CharacterId == characterId && q.QuestId == request._questId);
            if (quest is null)
                return Result(QuestRejectReason.NotAccepted);
            if (quest.Completed)
                return Result(QuestRejectReason.AlreadyCompleted);

            var itemIds = request._consume.Concat(request._items).Select(item => item._itemId).ToList();
            var stacks = await _db.CharacterItems
                .Where(ci => ci.CharacterId == characterId && itemIds.Contains(ci.ItemId))
                .ToDictionaryAsync(ci => ci.ItemId);

            var reason = QuestCompletionRules.Check(
                request._consume.Select(item => (item._qty,
                    stacks.TryGetValue(item._itemId, out var stack) && stack.EquipSlot is null ? stack.Quantity : 0)),
                request._items.Select(item => (item._qty,
                    stacks.TryGetValue(item._itemId, out var stack) ? stack.Quantity : 0, item._maxStack)));
            if (reason != QuestRejectReason.None)
                return Result(reason);

            foreach (var item in request._consume)
                stacks[item._itemId].Quantity -= item._qty;

            foreach (var item in request._items)
            {
                if (stacks.TryGetValue(item._itemId, out var stack))
                {
                    stack.Quantity += item._qty;
                }
                else
                {
                    var added = new CharacterItem { CharacterId = characterId, ItemId = item._itemId, Quantity = item._qty };
                    stacks.Add(item._itemId, added);
                    _db.CharacterItems.Add(added);
                }
            }

            _db.CharacterItems.RemoveRange(stacks.Values.Where(stack => stack.Quantity <= 0));

            character.Gold += request._gold;
            character.UpdatedAt = DateTime.UtcNow;
            quest.Completed = true;
            quest.CompletedAt = DateTime.UtcNow;
            _db.KillRewardReceipts.Add(new KillRewardReceipt { Id = request._completionId, CharacterId = characterId, CreatedAt = DateTime.UtcNow });

            await _db.SaveChangesAsync();
            await transaction.CommitAsync();

            return Result(QuestRejectReason.None);

            static CompleteQuestResponse Result(QuestRejectReason reason) => new(reason.ToString());
        }

        private static List<int> ParseProgress(string progress) =>
            progress.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(int.Parse).ToList();
    }
}
