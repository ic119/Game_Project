using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Incheol.Controller.Interaction;
using Incheol.Models.Data;
using Incheol.Models.Define;
using Incheol.Models.SO;
using Incheol.Modules;
using Incheol.Modules.Networking;
using Incheol.Utils;
using Incheol.View.UI;
using UnityEngine;

namespace Incheol.Presenter.Scene
{
    /// <summary>
    /// NPC 대화창의 퀘스트 항목을 만들고 GameServer에 수락/완료/대화를 요청한다. 판정과 진행 수량은 서버 값을 쓰고,
    /// 완료 보상(골드/아이템)은 결과의 증감 값을 로컬에 반영한다. 경험치는 Game_ExpGainBroadcast가 처리한다.
    /// </summary>
    public class QuestPresenter
    {
        private const string QuestDatabaseAddress = "QuestDatabaseSO";
        private const string MonsterDatabaseAddress = "MonsterDatabaseSO";
        private const float RefreshIntervalSeconds = 0.25f;
        private const int MaxTrackedQuests = 5;

        private readonly LocalInventory inventory;
        private readonly Func<PlayerCharacterModel> playerProvider;
        private readonly Action refreshInventory;
        private readonly Action<string> notify;

        private QuestDatabaseSO quests;
        private MonsterDatabaseSO monsters;
        private NpcDatabaseSO npcs;
        private UI_QuestTrackerView tracker;
        private UI_QuestJournalView journal;
        private float nextRefreshTime;

        public QuestPresenter(MonoBehaviour owner, LocalInventory inventory, Func<PlayerCharacterModel> playerProvider,
            Action refreshInventory, Action<string> notify)
        {
            this.inventory = inventory;
            this.playerProvider = playerProvider;
            this.refreshInventory = refreshInventory;
            this.notify = notify;

            AddressableDatabaseLoader.Load<MonoBehaviour, QuestDatabaseSO>(owner, QuestDatabaseAddress, loaded =>
            {
                quests = loaded;
                if (loaded.journalViewPrefab != null)
                {
                    journal = UnityEngine.Object.Instantiate(loaded.journalViewPrefab, owner.transform);
                }
                else
                {
                    DebugLogManager.GenerateErrorMessage<GameSceneManager>("QuestDatabaseSO에 퀘스트 창 프리팹이 없습니다.");
                }

                if (loaded.trackerViewPrefab != null)
                {
                    tracker = UnityEngine.Object.Instantiate(loaded.trackerViewPrefab, owner.transform);
                }
                else
                {
                    DebugLogManager.GenerateErrorMessage<GameSceneManager>("QuestDatabaseSO에 퀘스트 목록 프리팹이 없습니다.");
                }
            });
            AddressableDatabaseLoader.Load<MonoBehaviour, MonsterDatabaseSO>(owner, MonsterDatabaseAddress, loaded => monsters = loaded);

            if (GameServerConnectManager.Instance != null)
            {
                GameServerConnectManager.Instance.OnQuestActionResult += HandleActionResult;
            }
        }

        public void Dispose()
        {
            if (GameServerConnectManager.Instance != null)
            {
                GameServerConnectManager.Instance.OnQuestActionResult -= HandleActionResult;
            }
        }

        /// <summary>대화 목표의 NPC 이름을 쓰기 위해 NpcSpawner가 넘겨 준다.</summary>
        public void AttachNpcs(NpcDatabaseSO database) => npcs = database;

        /// <summary>Q키: 퀘스트 창을 열고 닫는다.</summary>
        public void ToggleJournal()
        {
            if (journal == null)
            {
                return;
            }

            if (journal.IsVisible)
            {
                journal.Hide();
                return;
            }

            journal.Show();
            nextRefreshTime = 0f; // 다음 Tick에서 바로 채운다.
        }

        public void CloseJournal()
        {
            if (journal != null)
            {
                journal.Hide();
            }
        }

        /// <summary>
        /// 진행 목록과 NPC 머리 위 표시를 갱신한다. 진행/인벤토리/레벨/맵이 각각 바뀌므로 일정 간격으로 다시 계산한다.
        /// </summary>
        public void Tick()
        {
            if (Time.unscaledTime < nextRefreshTime)
            {
                return;
            }

            nextRefreshTime = Time.unscaledTime + RefreshIntervalSeconds;

            GameQuestLogUpdatePacket log = GameServerConnectManager.Instance != null ? GameServerConnectManager.Instance.QuestLog : null;
            PlayerCharacterModel player = playerProvider();
            if (log == null || quests == null || player == null)
            {
                if (tracker != null)
                {
                    tracker.SetText(string.Empty);
                }

                return;
            }

            Dictionary<string, IReadOnlyList<int>> active = ActiveProgress(log);
            foreach (NpcInteractionController npc in NpcInteractionController.Active)
            {
                npc.SetQuestMarker(QuestDialogueRules.MarkerFor(quests.quests, npc.Type, player.Level, active, log.Completed, OwnedCount));
            }

            if (tracker != null)
            {
                tracker.SetText(BuildTrackerText(active));
            }

            if (journal != null && journal.IsVisible)
            {
                journal.SetEntries(
                    quests.quests.Where(quest => active.ContainsKey(quest.questId))
                        .Select(quest => ActiveEntry(quest, active[quest.questId])).ToList(),
                    quests.quests.Where(quest => QuestDialogueRules.CanOffer(quest, player.Level, active, log.Completed))
                        .Select(AvailableEntry).ToList());
            }
        }

        private string BuildTrackerText(Dictionary<string, IReadOnlyList<int>> active)
        {
            List<QuestData> tracked = quests.quests.Where(quest => active.ContainsKey(quest.questId)).ToList();
            var text = new StringBuilder();

            foreach (QuestData quest in tracked.Take(MaxTrackedQuests))
            {
                IReadOnlyList<int> progress = active[quest.questId];
                text.Append($"<color=#FFD24A>{quest.title}</color>\n");

                if (QuestDialogueRules.IsReady(quest, NpcType.None, progress, OwnedCount))
                {
                    text.Append($"  <color=#8CE68C>{NpcName(quest.turnInNpc)}에게 보고</color>\n");
                    continue;
                }

                for (int i = 0; i < quest.objectives.Count; i++)
                {
                    text.Append($"  {Describe(quest.objectives[i], QuestNpcState.InProgress, progress, i)}\n");
                }
            }

            if (tracked.Count > MaxTrackedQuests)
            {
                text.Append($"외 {tracked.Count - MaxTrackedQuests}개");
            }

            return text.ToString().TrimEnd();
        }

        private static Dictionary<string, IReadOnlyList<int>> ActiveProgress(GameQuestLogUpdatePacket log) =>
            log.Active.ToDictionary(entry => entry.QuestId, entry => (IReadOnlyList<int>)entry.Progress);

        /// <summary>
        /// NPC에게 말을 걸 때 부른다. 대화 목표가 있으면 서버에 알리고, 대화창에 보여줄 퀘스트 버튼을 돌려준다.
        /// </summary>
        /// <param name="openQuest">퀘스트를 골랐을 때 그 대사와 버튼으로 대화창을 다시 여는 함수</param>
        /// <param name="closed">수락/거절/완료 버튼을 누른 뒤에 부른다.</param>
        public List<DialogueChoice> Talk(NpcType npc, Action<IReadOnlyList<string>, IReadOnlyList<DialogueChoice>> openQuest, Action closed)
        {
            var choices = new List<DialogueChoice>();
            GameServerConnectManager server = GameServerConnectManager.Instance;
            PlayerCharacterModel player = playerProvider();
            if (server == null || server.QuestLog == null || quests == null || player == null)
            {
                return choices;
            }

            Dictionary<string, IReadOnlyList<int>> active = ActiveProgress(server.QuestLog);

            if (QuestDialogueRules.HasPendingTalk(quests.quests, npc, active))
            {
                server.SendQuestAction(GameQuestAction.Talk, npc.ToString());
            }

            var entries = QuestDialogueRules.ForNpc(quests.quests, npc, player.Level, active, server.QuestLog.Completed, OwnedCount);
            foreach ((QuestData quest, QuestNpcState state) in entries)
            {
                string tag = state == QuestNpcState.Offer ? "수락 가능" : state == QuestNpcState.TurnIn ? "완료" : "진행 중";
                IReadOnlyList<int> progress = active.TryGetValue(quest.questId, out IReadOnlyList<int> found) ? found : null;
                choices.Add(new DialogueChoice($"[{tag}] {quest.title}",
                    () => openQuest(BuildLines(quest, state, progress), BuildButtons(quest, state, closed))));
            }

            return choices;
        }

        // 퀘스트 대사 뒤에 목표/보상 쪽을 덧붙인다.
        private List<string> BuildLines(QuestData quest, QuestNpcState state, IReadOnlyList<int> progress)
        {
            List<string> source = state switch
            {
                QuestNpcState.Offer => quest.offerLines,
                QuestNpcState.TurnIn => quest.completeLines,
                _ => quest.progressLines
            };

            var lines = new List<string>(source);
            string objectives = string.Join(", ", quest.objectives.Select((objective, i) => Describe(objective, state, progress, i)));
            lines.Add($"목표 : {objectives}\n보상 : {DescribeRewards(quest)}");
            return lines;
        }

        private static string DescribeRewards(QuestData quest)
        {
            var rewards = new List<string>();
            if (quest.rewards.gold > 0) rewards.Add($"골드 {quest.rewards.gold}");
            if (quest.rewards.exp > 0) rewards.Add($"경험치 {quest.rewards.exp}");
            rewards.AddRange(quest.rewards.items.Select(item => $"{ItemName(item.itemId)} {item.count}개"));
            return rewards.Count > 0 ? string.Join(", ", rewards) : "없음";
        }

        private QuestJournalEntry ActiveEntry(QuestData quest, IReadOnlyList<int> progress)
        {
            bool ready = QuestDialogueRules.IsReady(quest, NpcType.None, progress, OwnedCount);
            string status = ready
                ? $"<color=#8CE68C>{NpcName(quest.turnInNpc)}에게 보고하세요.</color>"
                : $"보고할 곳 : {NpcName(quest.turnInNpc)}";
            return new QuestJournalEntry(quest.questId, quest.title, BuildDetail(quest, QuestNpcState.InProgress, progress, status));
        }

        private QuestJournalEntry AvailableEntry(QuestData quest) => new(quest.questId, quest.title,
            BuildDetail(quest, QuestNpcState.Offer, null, $"{NpcName(quest.giverNpc)}에게 말을 걸어 수락하세요."));

        private string BuildDetail(QuestData quest, QuestNpcState state, IReadOnlyList<int> progress, string status)
        {
            string objectives = string.Join("\n", quest.objectives.Select((objective, i) => $"  {Describe(objective, state, progress, i)}"));
            return $"<size=130%><color=#FFD24A>{quest.title}</color></size>\n{status}\n\n목표\n{objectives}\n\n보상\n  {DescribeRewards(quest)}";
        }

        private IReadOnlyList<DialogueChoice> BuildButtons(QuestData quest, QuestNpcState state, Action closed)
        {
            switch (state)
            {
                case QuestNpcState.Offer:
                    return new[]
                    {
                        new DialogueChoice("수락", () => Request(GameQuestAction.Accept, quest.questId, closed), lastLineOnly: true),
                        new DialogueChoice("거절", closed, lastLineOnly: true)
                    };
                case QuestNpcState.TurnIn:
                    return new[] { new DialogueChoice("완료하기", () => Request(GameQuestAction.TurnIn, quest.questId, closed), lastLineOnly: true) };
                default:
                    return Array.Empty<DialogueChoice>();
            }
        }

        private void Request(GameQuestAction action, string questId, Action closed)
        {
            if (GameServerConnectManager.Instance == null || !GameServerConnectManager.Instance.SendQuestAction(action, questId))
            {
                notify("서버에 연결돼 있지 않습니다.");
            }

            closed?.Invoke();
        }

        private string Describe(QuestObjective objective, QuestNpcState state, IReadOnlyList<int> progress, int index)
        {
            int required = QuestDialogueRules.RequiredCount(objective);
            int current = objective.type == QuestObjectiveType.Collect
                ? OwnedCount(objective.itemId)
                : progress != null && index < progress.Count ? progress[index] : 0;
            // 수락 전에는 필요한 수량만, 진행 중에는 현재 수량도 보여준다.
            string count = state == QuestNpcState.InProgress ? $" ({Math.Min(current, required)}/{required})" : string.Empty;

            return objective.type switch
            {
                QuestObjectiveType.Kill => $"{MonsterName(objective.monster)} {required}마리 처치{count}",
                QuestObjectiveType.Collect => $"{ItemName(objective.itemId)} {required}개 수집{count}",
                _ => $"{NpcName(objective.npc)}와(과) 대화{count}"
            };
        }

        private int OwnedCount(string itemId) =>
            inventory.Items.Where(stack => stack.itemId == itemId && string.IsNullOrEmpty(stack.equipSlot)).Sum(stack => stack.count);

        private string MonsterName(MonsterType type)
        {
            MonsterData data = monsters != null ? monsters.monsters.Find(monster => monster.monsterType == type) : null;
            return data != null && !string.IsNullOrEmpty(data.displayName) ? data.displayName : type.ToString();
        }

        private string NpcName(NpcType type) =>
            npcs != null && npcs.TryGetByType(type, out NpcData data) ? data.displayName : type.ToString();

        private static string ItemName(string itemId)
        {
            ItemData data = ItemDatabaseManager.Instance != null ? ItemDatabaseManager.Instance.FindById(itemId) : null;
            return data != null ? data.itemName : itemId;
        }

        private void HandleActionResult(GameQuestActionResultPacket packet)
        {
            // 대화 진행은 조용히 처리한다.
            if (packet.Action == GameQuestAction.Talk)
            {
                return;
            }

            QuestData quest = quests != null ? quests.quests.Find(data => data.questId == packet.TargetId) : null;
            string title = quest != null ? quest.title : packet.TargetId;

            if (packet.Result != GameQuestResult.Success)
            {
                notify(DescribeFailure(packet.Result));
                return;
            }

            if (packet.Action == GameQuestAction.Accept)
            {
                notify($"퀘스트를 수락했습니다: {title}");
                return;
            }

            PlayerCharacterModel player = playerProvider();
            if (player != null)
            {
                player.ApplyGold(player.Gold + packet.GoldDelta);
            }

            foreach (GameQuestItemChange change in packet.ItemChanges)
            {
                if (change.QuantityDelta > 0)
                {
                    inventory.AddOrMerge(change.ItemId, change.QuantityDelta);
                }
                else
                {
                    inventory.RemoveQuantity(change.ItemId, -change.QuantityDelta);
                }
            }

            refreshInventory();
            notify($"퀘스트를 완료했습니다: {title}");
        }

        private static string DescribeFailure(GameQuestResult result) => result switch
        {
            GameQuestResult.TooFar => "NPC와 너무 멉니다.",
            GameQuestResult.NotAvailable => "받을 수 없는 퀘스트입니다.",
            GameQuestResult.LevelTooLow => "레벨이 부족합니다.",
            GameQuestResult.NotAccepted => "수락하지 않은 퀘스트입니다.",
            GameQuestResult.Incomplete => "아직 목표를 다 채우지 못했습니다.",
            GameQuestResult.NotEnoughItems => "필요한 아이템이 부족합니다.",
            GameQuestResult.StackFull => "보상 장비를 이미 가지고 있어 받을 수 없습니다.",
            GameQuestResult.TooFast => "잠시 후 다시 시도해 주세요.",
            _ => "퀘스트를 처리하지 못했습니다. 잠시 후 다시 시도해 주세요."
        };
    }
}
