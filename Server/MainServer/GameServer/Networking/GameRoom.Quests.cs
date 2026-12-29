using Shared;
using Shared.Networking.Packets;

namespace GameServer.Networking
{
    public partial class GameRoom
    {
        // 퀘스트 보상 경험치를 적용한다. 방에 없거나 만렙이면 null. 저장은 호출측이 한다.
        public S2CExpGainBroadcast? GrantExp(long playerId, int amount)
        {
            if (!_players.TryGetValue(playerId, out var entry))
            {
                return null;
            }

            PlayerInfo player = entry.Info;
            int previousLevel;
            int level;
            int exp;
            int expToNextLevel;
            lock (player)
            {
                previousLevel = level = player.Level;
                exp = player.Exp;
                if (!ExpTable.TryApplyExp(ref level, ref exp, amount, out expToNextLevel))
                {
                    return null;
                }

                player.Level = level;
                player.Exp = exp;
            }

            if (level != previousLevel)
            {
                ApplyLevelUp(player, previousLevel);
            }

            return new S2CExpGainBroadcast
            {
                MonsterId = 0,
                GainedExp = amount,
                TotalExp = exp,
                Level = level,
                DidLevelUp = level != previousLevel,
                ExpToNextLevel = expToNextLevel
            };
        }
    }
}
