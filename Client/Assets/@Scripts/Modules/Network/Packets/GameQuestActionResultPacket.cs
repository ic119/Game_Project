using System.Collections.Generic;
using System.IO;

namespace Incheol.Modules.Networking
{
    // 서버 Shared/Networking/Packets/S2CQuestActionResult.cs의 QuestResult와 같은 번호를 써야 한다.
    public enum GameQuestResult : byte
    {
        Success = 0,
        TooFar = 1,
        NotAvailable = 2,
        LevelTooLow = 3,
        NotAccepted = 4,
        Incomplete = 5,
        NotEnoughItems = 6,
        StackFull = 7,
        Failed = 8,
        TooFast = 9
    }

    public class GameQuestItemChange
    {
        public string ItemId;
        public int QuantityDelta;
    }

    // 서버 Shared/Networking/Packets/S2CQuestActionResult.cs와 형식이 동일해야 한다.
    public class GameQuestActionResultPacket
    {
        public GameQuestAction Action;
        public string TargetId;
        public GameQuestResult Result;
        public long GoldDelta;
        public List<GameQuestItemChange> ItemChanges = new();

        public static GameQuestActionResultPacket Decode(byte[] body) => GameBinaryPacket.Read(body, reader => new GameQuestActionResultPacket
        {
            Action = (GameQuestAction)reader.ReadByte(),
            TargetId = reader.ReadString(),
            Result = (GameQuestResult)reader.ReadByte(),
            GoldDelta = reader.ReadInt64(),
            ItemChanges = ReadChanges(reader)
        });

        private static List<GameQuestItemChange> ReadChanges(BinaryReader reader)
        {
            int count = reader.ReadInt32();
            var changes = new List<GameQuestItemChange>(count);
            for (int i = 0; i < count; i++)
            {
                changes.Add(new GameQuestItemChange { ItemId = reader.ReadString(), QuantityDelta = reader.ReadInt32() });
            }

            return changes;
        }
    }
}
