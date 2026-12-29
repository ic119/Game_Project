namespace MainServer.CharacterServer.Services
{
    public enum QuestRejectReason
    {
        None,
        NotAccepted,
        AlreadyCompleted,
        NotEnoughItems,
        StackFull
    }

    // 퀘스트 완료를 캐릭터의 현재 보유 수량에 적용해도 되는지 판정한다. DB를 모르는 순수 함수다
    // (GameServer.Tests가 이 파일을 직접 컴파일해 검증한다).
    public static class QuestCompletionRules
    {
        // consume: (필요 수량, 장착하지 않은 보유 수량). rewards: (지급 수량, 보유 수량, 최대 중첩).
        public static QuestRejectReason Check(IEnumerable<(int Need, int Owned)> consume, IEnumerable<(int Quantity, int Owned, int MaxStack)> rewards)
        {
            if (consume.Any(item => item.Owned < item.Need))
                return QuestRejectReason.NotEnoughItems;

            // 겹쳐 가지는 아이템은 보유 제한이 없고, 하나만 가지는 것(장비)은 이미 있으면 받을 수 없다.
            return rewards.Any(item => item.MaxStack <= 1 && item.Owned + item.Quantity > item.MaxStack)
                ? QuestRejectReason.StackFull
                : QuestRejectReason.None;
        }
    }
}
