namespace Shared.Networking.Packets
{
    // 본인의 퀘스트 상태 전체. 입장 직후와 바뀔 때마다 보낸다.
    public class S2CQuestLogUpdate
    {
        public List<(string QuestId, List<int> Progress)> Active { get; set; } = new();
        public List<string> Completed { get; set; } = new();

        public byte[] Encode() => BinaryPacket.Write(writer =>
        {
            writer.Write(Active.Count);
            foreach (var (questId, progress) in Active)
            {
                writer.Write(questId);
                writer.Write(progress.Count);
                foreach (int value in progress)
                {
                    writer.Write(value);
                }
            }

            writer.Write(Completed.Count);
            foreach (string questId in Completed)
            {
                writer.Write(questId);
            }
        });

        public static S2CQuestLogUpdate Decode(byte[] body) => BinaryPacket.Read(body, reader => new S2CQuestLogUpdate
        {
            Active = ReadActive(reader),
            Completed = ReadCompleted(reader)
        });

        private static List<(string QuestId, List<int> Progress)> ReadActive(BinaryReader reader)
        {
            int count = reader.ReadInt32();
            var active = new List<(string QuestId, List<int> Progress)>(count);
            for (int i = 0; i < count; i++)
            {
                string questId = reader.ReadString();
                int progressCount = reader.ReadInt32();
                var progress = new List<int>(progressCount);
                for (int j = 0; j < progressCount; j++)
                {
                    progress.Add(reader.ReadInt32());
                }

                active.Add((questId, progress));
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
