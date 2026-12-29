namespace Shared.Networking.Packets
{
    // 값은 번호로 주고받으므로 기존 값을 바꾸지 말고 끝에 추가한다(클라이언트 GameQuestResult와 같은 번호).
    public enum QuestResult : byte
    {
        Success = 0,
        TooFar = 1,          // NPC 근처가 아니다(사망 상태 포함)
        NotAvailable = 2,    // 없는 퀘스트, 이미 수락/완료, 선행 퀘스트 미완료
        LevelTooLow = 3,
        NotAccepted = 4,
        Incomplete = 5,      // 처치/대화 목표를 다 채우지 못했다
        NotEnoughItems = 6,
        StackFull = 7,       // 보상 장비를 이미 가지고 있다
        Failed = 8,          // 서버 저장 실패
        TooFast = 9
    }

    // C2SQuestActionRequest의 결과(요청자 본인에게만). 완료 성공이면 골드 증가분과 아이템 증감(회수는 음수)이 담긴다.
    // 경험치는 Game_ExpGainBroadcast(MonsterId 0)로, 진행 상태는 Game_QuestLogUpdate로 따로 보낸다.
    public class S2CQuestActionResult
    {
        public QuestAction Action { get; set; }
        public string TargetId { get; set; } = string.Empty;
        public QuestResult Result { get; set; }
        public long GoldDelta { get; set; }
        public List<(string ItemId, int QuantityDelta)> ItemChanges { get; set; } = new();

        public byte[] Encode() => BinaryPacket.Write(writer =>
        {
            writer.Write((byte)Action);
            writer.Write(TargetId);
            writer.Write((byte)Result);
            writer.Write(GoldDelta);
            writer.Write(ItemChanges.Count);
            foreach (var (itemId, delta) in ItemChanges)
            {
                writer.Write(itemId);
                writer.Write(delta);
            }
        });

        public static S2CQuestActionResult Decode(byte[] body) => BinaryPacket.Read(body, reader => new S2CQuestActionResult
        {
            Action = (QuestAction)reader.ReadByte(),
            TargetId = reader.ReadString(),
            Result = (QuestResult)reader.ReadByte(),
            GoldDelta = reader.ReadInt64(),
            ItemChanges = ReadChanges(reader)
        });

        private static List<(string ItemId, int QuantityDelta)> ReadChanges(BinaryReader reader)
        {
            int count = reader.ReadInt32();
            var changes = new List<(string ItemId, int QuantityDelta)>(count);
            for (int i = 0; i < count; i++)
            {
                string itemId = reader.ReadString();
                changes.Add((itemId, reader.ReadInt32()));
            }

            return changes;
        }
    }
}
