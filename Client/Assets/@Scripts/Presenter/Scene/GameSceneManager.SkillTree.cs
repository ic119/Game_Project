using System.Collections.Generic;
using Incheol.Controller;
using Incheol.Models.Define;
using Incheol.Modules;
using Incheol.Modules.Networking;
using Incheol.Utils;
using Incheol.View.UI;
using UnityEngine;

namespace Incheol.Presenter.Scene
{
    // 스킬 트리 창(K키), 습득/핫바 배정 요청, 스킬 등급 상승 연출(캐릭터 주변 이펙트 + 팝업).
    // 습득/등급/핫바는 서버가 판정하고, 여기서는 요청을 보내고 서버가 돌려준 결과를 표시만 한다.
    public partial class GameSceneManager
    {
        #region Variable
        private UI_SkillTreeView skillTreeView;
        private bool isSkillTreeLoading;
        private UI_SkillGradeUpPopupView skillGradeUpPopupView;
        #endregion

        #region Method
        /// <summary>
        /// K키로 스킬 트리를 열고 닫는다. 창(UI_SkillPopup 프리팹)은 처음 열 때 불러와 만든다.
        /// </summary>
        private void ToggleSkillTree()
        {
            if (GameServerConnectManager.Instance == null)
            {
                return;
            }

            if (skillTreeView != null)
            {
                skillTreeView.Toggle();
                return;
            }

            SpawnSkillTreeView();
        }

        // 불러오는 중에 K키를 다시 눌러도 창이 두 개 생기지 않게 한다.
        private void SpawnSkillTreeView()
        {
            if (isSkillTreeLoading)
            {
                return;
            }

            if (AddressableAssetManager.Instance == null)
            {
                DebugLogManager.GenerateErrorMessage<GameSceneManager>("AddressableAssetManager.Instance가 null입니다.");
                return;
            }

            isSkillTreeLoading = true;
            string key = AddressableAssetKey.UI_SkillPopup.ToString();
            AddressableAssetManager.Instance.LoadPrefabAddress<GameObject>(key, prefab =>
            {
                if (this == null)
                {
                    return;
                }

                isSkillTreeLoading = false;
                if (prefab == null || GameServerConnectManager.Instance == null)
                {
                    DebugLogManager.GenerateErrorMessage<GameSceneManager>($"스킬창 로드 실패 Key : {key}");
                    return;
                }

                GameObject instance = AddressableAssetManager.Instance.InstantiatePrefab(prefab, transform);
                if (!instance.TryGetComponent(out skillTreeView))
                {
                    DebugLogManager.GenerateErrorMessage<GameSceneManager>($"{key} 프리팹에 UI_SkillTreeView가 없습니다.");
                    Destroy(instance);
                    return;
                }

                skillTreeView.Bind(GameServerConnectManager.Instance.Skills);
                skillTreeView.LearnRequested += HandleSkillLearnRequested;
                skillTreeView.HotbarChangeRequested += HandleHotbarChangeRequested;
                skillTreeView.Show();
            }, () =>
            {
                isSkillTreeLoading = false;
                DebugLogManager.GenerateErrorMessage<GameSceneManager>($"스킬창 로드 실패 Key : {key}");
            });
        }

        private void EnsureSkillGradeUpPopup()
        {
            if (skillGradeUpPopupView != null)
            {
                return;
            }

            var go = new GameObject("UI_SkillGradeUpPopup", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            skillGradeUpPopupView = go.AddComponent<UI_SkillGradeUpPopupView>();
        }

        private void HandleSkillLearnRequested(string skillId)
        {
            GameServerConnectManager.Instance?.SendSkillLearn(skillId);
        }

        private void HandleHotbarChangeRequested(IReadOnlyList<string> skillIds)
        {
            GameServerConnectManager.Instance?.SendHotbarSet(skillIds);
        }

        // 습득 요청의 결과. 성공하면 바뀐 진행도가 스킬북 패킷으로 뒤이어 와서 트리가 저절로 다시 그려진다.
        private void HandleSkillLearnResult(GameSkillLearnResultPacket packet)
        {
            if (skillTreeView == null)
            {
                return;
            }

            string skillName = SkillTreeTable.TryGet(packet.SkillId, out SkillTreeTable.Node node) ? node.Name : packet.SkillId;
            switch (packet.Status)
            {
                case GameSkillLearnStatus.Learned:
                    skillTreeView.ShowMessage($"{skillName}을(를) 습득했습니다");
                    break;

                case GameSkillLearnStatus.AlreadyLearned:
                    skillTreeView.ShowMessage("이미 습득한 스킬입니다", isWarning: true);
                    break;

                case GameSkillLearnStatus.ParentNotReady:
                    skillTreeView.ShowMessage("선행 스킬 단계가 부족합니다", isWarning: true);
                    break;

                default:
                    skillTreeView.ShowMessage("습득할 수 없는 스킬입니다", isWarning: true);
                    break;
            }
        }

        // 스킬 등급 상승(본인과 주변 플레이어). 캐릭터 주변 이펙트는 모두에게, 팝업은 내 승급일 때만 띄운다.
        private void HandleSkillGradeUp(GameSkillGradeUpBroadcastPacket packet)
        {
            GameServerConnectManager connection = GameServerConnectManager.Instance;
            bool isLocal = connection != null && packet.PlayerId == connection.LocalPlayerId;

            Transform anchor = null;
            if (isLocal)
            {
                anchor = localPlayerInstance != null ? localPlayerInstance.transform.Find("EffectBone") : null;
            }
            else if (RemotePlayerManager.Instance != null
                && RemotePlayerManager.Instance.TryGetRemotePlayer(packet.PlayerId, out RemoteCharacterController remote) && remote != null)
            {
                anchor = remote.transform.Find("EffectBone");
            }

            CharacterVfxManager.Instance?.PlaySkillGradeUpEffect(anchor);

            if (isLocal)
            {
                EnsureSkillGradeUpPopup();
                string skillName = SkillTreeTable.TryGet(packet.SkillId, out SkillTreeTable.Node node) ? node.Name : packet.SkillId;
                skillGradeUpPopupView.Show(skillName, packet.Grade);
            }
        }
        #endregion
    }
}
