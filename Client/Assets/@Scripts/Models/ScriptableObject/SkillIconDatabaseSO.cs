using System;
using System.Collections.Generic;
using UnityEngine;

namespace Incheol.Models.SO
{
    /// <summary>
    /// 스킬 id(SkillTreeTable.Node.Id)별 아이콘. 스킬 바(UI_SkillBarView)와 스킬 트리(UI_SkillTreeView)가 함께 참조한다.
    /// </summary>
    [CreateAssetMenu(fileName = "SkillIconDatabaseSO", menuName = "Scriptable Objects/SkillIconDatabaseSO")]
    public class SkillIconDatabaseSO : ScriptableObject
    {
        [Serializable]
        public class Entry
        {
            public string skillId;
            public Sprite icon;
        }

        [SerializeField] private List<Entry> entries = new List<Entry>();

        private Dictionary<string, Sprite> lookup;

        private void OnEnable() => lookup = null;

        private void OnValidate() => lookup = null;

        /// <summary>등록된 아이콘을 돌려준다. 없으면 null.</summary>
        public Sprite GetIcon(string skillId)
        {
            if (string.IsNullOrEmpty(skillId))
            {
                return null;
            }

            if (lookup == null)
            {
                lookup = new Dictionary<string, Sprite>();
                foreach (Entry entry in entries)
                {
                    if (entry != null && !string.IsNullOrEmpty(entry.skillId))
                    {
                        lookup[entry.skillId] = entry.icon;
                    }
                }
            }

            return lookup.TryGetValue(skillId, out Sprite sprite) ? sprite : null;
        }
    }
}
