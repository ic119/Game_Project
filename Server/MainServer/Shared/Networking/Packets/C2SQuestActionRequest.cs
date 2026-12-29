namespace Shared.Networking.Packets
{
    // 값은 번호로 주고받으므로 기존 값을 바꾸지 말고 끝에 추가한다(클라이언트 GameQuestAction과 같은 번호).
    public enum QuestAction : byte
    {
        Accept = 0,  // TargetId = questId
        TurnIn = 1,  // TargetId = questId
        Talk = 2     // TargetId = NPC 종류 이름
    }

    // 퀘스트 수락/완료 보고/대화. 조건과 보상은 서버가 Quests.json으로 정한다.
    public class C2SQuestActionRequest
    {
        public long PlayerId { get; set; }
        public QuestAction Action { get; set; }
        public string TargetId { get; set; } = string.Empty;

        public byte[] Encode() => BinaryPacket.Write(writer =>
        {
            writer.Write(PlayerId);
            writer.Write((byte)Action);
            writer.Write(TargetId);
        });

        public static C2SQuestActionRequest Decode(byte[] body) => BinaryPacket.Read(body, reader => new C2SQuestActionRequest
        {
            PlayerId = reader.ReadInt64(),
            Action = (QuestAction)reader.ReadByte(),
            TargetId = reader.ReadString()
        });
    }
}
