namespace Incheol.Modules.Networking
{
    // 서버 Shared/Networking/Packets/S2CPlayerDefenseUpdate.cs와 형식이 동일해야 한다.
    // 서버가 계산한 내 방어력(패시브/장비/레벨 반영)이 바뀌었을 때 본인에게만 온다.
    public class GamePlayerDefenseUpdatePacket
    {
        public long PlayerId;
        public int Defense;

        public static GamePlayerDefenseUpdatePacket Decode(byte[] body) => GameBinaryPacket.Read(body, reader => new GamePlayerDefenseUpdatePacket
        {
            PlayerId = reader.ReadInt64(),
            Defense = reader.ReadInt32()
        });
    }
}
