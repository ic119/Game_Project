using System.Collections.Generic;

namespace Incheol.Modules.Networking
{
    // 서버 Shared/Networking/Packets/S2CEncounterState.cs의 EncounterPhase와 값이 같아야 한다.
    public enum GameEncounterPhase : byte
    {
        Idle = 0,
        Warning = 1,
        WaveIncoming = 2,
        Fighting = 3,
        Cooldown = 4
    }

    // 서버 Shared/Networking/Packets/S2CEncounterState.cs와 형식이 동일해야 한다.
    public class GameEncounterStatePacket
    {
        public string EncounterId;
        public GameEncounterPhase Phase;
        public byte Wave;
        public byte TotalWaves;
        public int DurationMs;
        public List<(float X, float Z)> SpawnPoints;

        public static GameEncounterStatePacket Decode(byte[] body) => GameBinaryPacket.Read(body, reader =>
        {
            var packet = new GameEncounterStatePacket
            {
                EncounterId = reader.ReadString(),
                Phase = (GameEncounterPhase)reader.ReadByte(),
                Wave = reader.ReadByte(),
                TotalWaves = reader.ReadByte(),
                DurationMs = reader.ReadInt32(),
                SpawnPoints = new List<(float X, float Z)>()
            };

            int count = reader.ReadByte();
            for (int i = 0; i < count; i++)
            {
                packet.SpawnPoints.Add((reader.ReadSingle(), reader.ReadSingle()));
            }

            return packet;
        });
    }
}
