using GameServer.Items;
using GameServer.Maps;
using GameServer.Quests;
using Microsoft.Extensions.Logging;
using Shared.Networking;
using Shared.Networking.Packets;

namespace GameServer.Networking
{
    // 퀘스트 수락/완료 보고/대화와 처치 진행. NPC 근처인지와 조건, 보상은 서버가 정한다.
    public partial class ClientSession
    {
        private readonly RequestRateLimiter _questRateLimiter = new(capacity: 5, refillPerSecond: 2);

        private PlayerQuestLog? _questLog;

        private async Task HandleQuestActionRequestAsync(byte[] body, CancellationToken ct)
        {
            var request = C2SQuestActionRequest.Decode(body);

            if (_playerId is not { } playerId || request.PlayerId != playerId || _questLog is not { } log)
            {
                return;
            }

            var result = new S2CQuestActionResult { Action = request.Action, TargetId = request.TargetId };

            if (!_questRateLimiter.TryAcquire())
            {
                result.Result = QuestResult.TooFast;
            }
            else
            {
                switch (request.Action)
                {
                    case QuestAction.Accept:
                        result.Result = await AcceptQuestAsync(playerId, log, request.TargetId, ct);
                        break;
                    case QuestAction.TurnIn:
                        await TurnInQuestAsync(playerId, log, request.TargetId, result, ct);
                        break;
                    case QuestAction.Talk:
                        result.Result = CheckNpcAccess(playerId, request.TargetId);
                        if (result.Result == QuestResult.Success)
                        {
                            RecordQuestProgress(playerId, QuestObjectiveType.Talk, request.TargetId);
                        }

                        break;
                    default:
                        return;
                }
            }

            Send(OpCode.Game_QuestActionResult, result.Encode());
        }

        private async Task<QuestResult> AcceptQuestAsync(long playerId, PlayerQuestLog log, string questId, CancellationToken ct)
        {
            if (!QuestCatalog.Current.TryGet(questId, out QuestDefinition quest))
            {
                return QuestResult.NotAvailable;
            }

            QuestResult access = CheckNpcAccess(playerId, quest.GiverNpc);
            if (access != QuestResult.Success)
            {
                return access;
            }

            if (_room is not { } room || !room.TryGetInfo(playerId, out PlayerInfo? player))
            {
                return QuestResult.TooFar;
            }

            QuestCheck check = log.CheckAccept(quest, player.Level);
            if (check != QuestCheck.Ok)
            {
                return ToQuestResult(check);
            }

            // 저장된 것을 확인한 뒤에 수락으로 본다.
            InternalApiResult saved = await _mainServerApi.SaveQuestProgressAsync(playerId, questId, new int[quest.Objectives.Count], ct);
            if (saved != InternalApiResult.Success)
            {
                return QuestResult.Failed;
            }

            log.Accept(quest);
            SendQuestLog();
            return QuestResult.Success;
        }

        private async Task TurnInQuestAsync(long playerId, PlayerQuestLog log, string questId, S2CQuestActionResult result, CancellationToken ct)
        {
            if (!QuestCatalog.Current.TryGet(questId, out QuestDefinition quest))
            {
                result.Result = QuestResult.NotAvailable;
                return;
            }

            result.Result = CheckNpcAccess(playerId, quest.TurnInNpc);
            if (result.Result != QuestResult.Success)
            {
                return;
            }

            result.Result = ToQuestResult(log.CheckTurnIn(quest));
            if (result.Result != QuestResult.Success)
            {
                return;
            }

            // 방금 얻은 수집 아이템은 아직 저장 중일 수 있다 - 저장이 끝난 뒤에 확인한다.
            await _killRewardSaver.WaitForPendingAsync(playerId, TimeSpan.FromSeconds(2), ct);

            List<QuestItemChange> consume = quest.Objectives
                .Where(objective => objective.Type == QuestObjectiveType.Collect)
                .GroupBy(objective => objective.TargetId)
                .Select(group => ToItemChange(group.Key, group.Sum(objective => objective.Count)))
                .ToList();
            List<QuestItemChange> rewards = quest.Rewards.Items
                .GroupBy(item => item.ItemId)
                .Select(group => ToItemChange(group.Key, group.Sum(item => item.Count)))
                .ToList();

            Guid completionId = Guid.NewGuid();
            QuestCompletionResult saved = await _mainServerApi.CompleteQuestAsync(completionId, playerId, questId, quest.Rewards.Gold, consume, rewards, ct);
            if (saved.Status == QuestCompletionStatus.Unknown)
            {
                // 반영됐는지 알 수 없다. 같은 id로 한 번 더 보내면 MainServer가 두 번 반영하지 않는다.
                saved = await _mainServerApi.CompleteQuestAsync(completionId, playerId, questId, quest.Rewards.Gold, consume, rewards, ct);
            }

            if (saved.Status != QuestCompletionStatus.Success)
            {
                result.Result = saved.Reason switch
                {
                    "NotEnoughItems" => QuestResult.NotEnoughItems,
                    "StackFull" => QuestResult.StackFull,
                    "NotAccepted" => QuestResult.NotAccepted,
                    "AlreadyCompleted" => QuestResult.NotAvailable,
                    _ => QuestResult.Failed
                };

                if (saved.Reason == "AlreadyCompleted")
                {
                    log.Complete(questId);
                    SendQuestLog();
                }
                else if (saved.Status != QuestCompletionStatus.Rejected)
                {
                    Log.LogError("퀘스트 완료 결과를 확인하지 못했습니다 (PlayerId={PlayerId}, QuestId={QuestId}, CompletionId={CompletionId})",
                        playerId, questId, completionId);
                }

                return;
            }

            log.Complete(questId);
            result.GoldDelta = quest.Rewards.Gold;
            result.ItemChanges.AddRange(consume.Select(item => (item.ItemId, -item.Quantity)));
            result.ItemChanges.AddRange(rewards.Select(item => (item.ItemId, item.Quantity)));
            GrantQuestExp(playerId, quest.Rewards.Exp);
            SendQuestLog();
        }

        private static QuestItemChange ToItemChange(string itemId, int quantity) =>
            new(itemId, quantity, ItemCatalog.TryGet(itemId, out ItemDefinition definition) ? definition.MaxStack : 1);

        // 경험치/레벨은 처치 보상과 같은 경로(최종 값)로 저장한다.
        private void GrantQuestExp(long playerId, int amount)
        {
            if (amount <= 0 || _room is not { } room || room.GrantExp(playerId, amount) is not { } gain)
            {
                return;
            }

            _killRewardSaver.Enqueue(playerId, gain.Level, gain.TotalExp, 0, Array.Empty<(string ItemId, int Qty)>());
            Send(OpCode.Game_ExpGainBroadcast, gain.Encode());
        }

        // 처치/대화 진행을 올리고, 바뀌었으면 저장하고 알린다.
        private void RecordQuestProgress(long playerId, QuestObjectiveType type, string targetId)
        {
            if (_questLog is not { } log)
            {
                return;
            }

            var changed = log.Record(QuestCatalog.Current, type, targetId);
            foreach (var (questId, progress) in changed)
            {
                _killRewardSaver.EnqueueQuestProgress(playerId, questId, progress);
            }

            if (changed.Count > 0)
            {
                SendQuestLog();
            }
        }

        private void SendQuestLog()
        {
            if (_questLog is not { } log)
            {
                return;
            }

            var (active, completed) = log.Snapshot();
            var update = new S2CQuestLogUpdate
            {
                Active = active.Select(quest => (quest.QuestId, quest.Progress.ToList())).ToList(),
                Completed = completed
            };
            Send(OpCode.Game_QuestLogUpdate, update.Encode());
        }

        // 살아 있고, 지금 맵의 해당 NPC 근처인지.
        private QuestResult CheckNpcAccess(long playerId, string npcType)
        {
            if (_room is not { } room || _mapId is not { } mapId || !room.TryGetInfo(playerId, out PlayerInfo? player)
                || !MapDataCatalog.TryGet(mapId, out MapData map))
            {
                return QuestResult.TooFar;
            }

            lock (player)
            {
                return player.CurrentHp > 0 && map.IsNearNpc(npcType, player.X, player.Z) ? QuestResult.Success : QuestResult.TooFar;
            }
        }

        private static QuestResult ToQuestResult(QuestCheck check) => check switch
        {
            QuestCheck.Ok => QuestResult.Success,
            QuestCheck.LevelTooLow => QuestResult.LevelTooLow,
            QuestCheck.NotAccepted => QuestResult.NotAccepted,
            QuestCheck.Incomplete => QuestResult.Incomplete,
            _ => QuestResult.NotAvailable
        };
    }
}
