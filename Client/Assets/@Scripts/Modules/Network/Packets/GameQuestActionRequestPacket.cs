namespace Incheol.Modules.Networking
{
    // 서버 Shared/Networking/Packets/C2SQuestActionRequest.cs의 QuestAction과 같은 번호를 써야 한다.
    public enum GameQuestAction : byte
    {
        Accept = 0,
        TurnIn = 1,
        Talk = 2
    }

    // 서버 Shared/Networking/Packets/C2SQuestActionRequest.cs와 형식이 동일해야 한다.
    public class GameQuestActionRequestPacket
    {
        public long PlayerId;
        public GameQuestAction Action;
        public string TargetId = string.Empty;

        public byte[] Encode() => GameBinaryPacket.Write(writer =>
        {
            writer.Write(PlayerId);
            writer.Write((byte)Action);
            writer.Write(TargetId);
        });
    }
}
