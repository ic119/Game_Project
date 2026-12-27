namespace Shared.Networking.Packets
{
    // 방 봉쇄 전투의 단계. WaveIncoming/Fighting 동안 방이 봉쇄된다.
    public enum EncounterPhase : byte
    {
        Idle = 0,
        Warning = 1,
        WaveIncoming = 2,
        Fighting = 3,
        Cooldown = 4
    }

    // 방 봉쇄 전투의 현재 상태. 단계가 바뀔 때 방 전체에, 그리고 새로 입장한 세션에게 보낸다.
    // Wave는 1부터 센다. SpawnPoints는 WaveIncoming일 때만 채워지며(소환 예고 위치), DurationMs는 그 단계의 남은 시간이다.
    public class S2CEncounterState
    {
        public string EncounterId { get; set; } = string.Empty;
        public EncounterPhase Phase { get; set; }
        public byte Wave { get; set; }
        public byte TotalWaves { get; set; }
        public int DurationMs { get; set; }
        public List<(float X, float Z)> SpawnPoints { get; set; } = new();

        public byte[] Encode() => BinaryPacket.Write(writer =>
        {
            writer.Write(EncounterId);
            writer.Write((byte)Phase);
            writer.Write(Wave);
            writer.Write(TotalWaves);
            writer.Write(DurationMs);
            writer.Write((byte)SpawnPoints.Count);
            foreach ((float x, float z) in SpawnPoints)
            {
                writer.Write(x);
                writer.Write(z);
            }
        });

        public static S2CEncounterState Decode(byte[] body) => BinaryPacket.Read(body, reader =>
        {
            var state = new S2CEncounterState
            {
                EncounterId = reader.ReadString(),
                Phase = (EncounterPhase)reader.ReadByte(),
                Wave = reader.ReadByte(),
                TotalWaves = reader.ReadByte(),
                DurationMs = reader.ReadInt32()
            };

            int count = reader.ReadByte();
            for (int i = 0; i < count; i++)
            {
                state.SpawnPoints.Add((reader.ReadSingle(), reader.ReadSingle()));
            }

            return state;
        });
    }
}
