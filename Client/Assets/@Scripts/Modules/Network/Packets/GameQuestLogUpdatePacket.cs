using System.Collections.Generic;
using System.IO;

namespace Incheol.Modules.Networking
{
    public class GameQuestProgressEntry
    {
        public string QuestId;
        public List<int> Progress = new();
    }

    // 서버 Shared/Networking/Packets/S2CQuestLogUpdate.cs와 형식이 동일해야 한다.
    public class GameQuestLogUpdatePacket
    {
        public List<GameQuestProgressEntry> Active = new();
        public List<string> Completed = new();

        public static GameQuestLogUpdatePacket Decode(byte[] body) => GameBinaryPacket.Read(body, reader => new GameQuestLogUpdatePacket
        {
            Active = ReadActive(reader),
            Completed = ReadCompleted(reader)
        });

        private static List<GameQuestProgressEntry> ReadActive(BinaryReader reader)
        {
            int count = reader.ReadInt32();
            var active = new List<GameQuestProgressEntry>(count);
            for (int i = 0; i < count; i++)
            {
                var entry = new GameQuestProgressEntry { QuestId = reader.ReadString() };
                int progressCount = reader.ReadInt32();
                for (int j = 0; j < progressCount; j++)
                {
                    entry.Progress.Add(reader.ReadInt32());
                }

                active.Add(entry);
            }

            return active;
        }

        private static List<string> ReadCompleted(BinaryReader reader)
        {
            int count = reader.ReadInt32();
            var completed = new List<string>(count);
            for (int i = 0; i < count; i++)
            {
                completed.Add(reader.ReadString());
            }

            return completed;
        }
    }
}
