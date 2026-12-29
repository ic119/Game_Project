namespace GameServer.Quests
{
    // 캐릭터 하나의 퀘스트 상태. 입장 시 MainServer에서 읽고, 이후에는 이 값을 기준으로 판정한 뒤 저장한다.
    // 처치는 스킬 타격 경로에서도 들어오므로 잠근다. 정의에서 사라진 퀘스트의 저장 기록은 무시한다.
    public sealed class PlayerQuestLog
    {
        private readonly object _lock = new();
        private readonly Dictionary<string, int[]> _active = new();
        private readonly HashSet<string> _completed = new();

        public PlayerQuestLog(QuestTable table, IEnumerable<(string QuestId, bool Completed, IReadOnlyList<int> Progress)> saved)
        {
            foreach (var (questId, completed, progress) in saved)
            {
                if (!table.TryGet(questId, out QuestDefinition quest))
                    continue;

                if (completed)
                {
                    _completed.Add(questId);
                    continue;
                }

                // 저장한 뒤에 목표가 바뀌었을 수 있어 지금 정의의 목표 수에 맞춘다.
                _active[questId] = quest.Objectives
                    .Select((objective, index) => index < progress.Count ? Math.Clamp(progress[index], 0, objective.Count) : 0)
                    .ToArray();
            }
        }

        public QuestCheck CheckAccept(QuestDefinition quest, int level)
        {
            lock (_lock)
            {
                if (_active.ContainsKey(quest.QuestId) || _completed.Contains(quest.QuestId)
                    || !quest.PrerequisiteQuestIds.All(_completed.Contains))
                {
                    return QuestCheck.NotAvailable;
                }

                return level < quest.RequiredLevel ? QuestCheck.LevelTooLow : QuestCheck.Ok;
            }
        }

        public void Accept(QuestDefinition quest)
        {
            lock (_lock)
            {
                _active.TryAdd(quest.QuestId, new int[quest.Objectives.Count]);
            }
        }

        // 처치/대화 목표를 다 채웠는지 본다. 수집 목표는 보고할 때 MainServer가 인벤토리로 확인한다.
        public QuestCheck CheckTurnIn(QuestDefinition quest)
        {
            lock (_lock)
            {
                if (!_active.TryGetValue(quest.QuestId, out int[]? progress))
                    return QuestCheck.NotAccepted;

                bool done = quest.Objectives
                    .Select((objective, index) => objective.Type == QuestObjectiveType.Collect || progress[index] >= objective.Count)
                    .All(met => met);
                return done ? QuestCheck.Ok : QuestCheck.Incomplete;
            }
        }

        public void Complete(string questId)
        {
            lock (_lock)
            {
                _active.Remove(questId);
                _completed.Add(questId);
            }
        }

        // 진행이 바뀐 퀘스트와 그 새 진행 수량을 돌려준다(저장용 복사본).
        public List<(string QuestId, int[] Progress)> Record(QuestTable table, QuestObjectiveType type, string targetId)
        {
            var changed = new List<(string, int[])>();
            lock (_lock)
            {
                foreach (var (questId, progress) in _active)
                {
                    if (!table.TryGet(questId, out QuestDefinition quest))
                        continue;

                    bool updated = false;
                    for (int i = 0; i < quest.Objectives.Count; i++)
                    {
                        QuestObjectiveDefinition objective = quest.Objectives[i];
                        if (objective.Type == type && objective.TargetId == targetId && progress[i] < objective.Count)
                        {
                            progress[i]++;
                            updated = true;
                        }
                    }

                    if (updated)
                        changed.Add((questId, (int[])progress.Clone()));
                }
            }

            return changed;
        }

        public (List<(string QuestId, int[] Progress)> Active, List<string> Completed) Snapshot()
        {
            lock (_lock)
            {
                return (_active.Select(pair => (pair.Key, (int[])pair.Value.Clone())).ToList(), _completed.ToList());
            }
        }
    }

    public enum QuestCheck
    {
        Ok,
        NotAvailable,
        LevelTooLow,
        NotAccepted,
        Incomplete
    }
}
