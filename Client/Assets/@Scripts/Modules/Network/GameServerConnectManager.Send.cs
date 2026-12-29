using Incheol.Models.Define;
using Incheol.Modules.Networking;
using System;

namespace Incheol.Modules
{
    /// <summary>
    /// 서버로 보내는 요청 API(이동, 채팅, 공격, 대쉬, 아이템 등) 관리 & 맵 이동 확인 처리 담당
    /// </summary>
    public partial class GameServerConnectManager
    {
        #region Method
        /// <summary>
        /// 자신 캐릭터의 현재 위치 & 회전 정보를 GameServer에 전송(Game_MoveRequest)
        /// </summary>
        public void SendMove(float x, float y, float z, float rotationY)
        {
            if (!isConnected)
            {
                return;
            }

            var request = new GameMoveRequestPacket
            {
                PlayerId = localPlayerId,
                X = x,
                Y = y,
                Z = z,
                RotationY = rotationY,
                Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            };

            _ = SendAsync(GameOpCode.Game_MoveRequest, request.Encode());
        }

        /// <summary>
        /// 채팅 메시지 데이터 GameServer에 전송(Game_ChatRequest). 닉네임은 서버가 룸 등록 정보로 채우므로 미포함
        /// </summary>
        public void SendChat(string message)
        {
            if (!isConnected || string.IsNullOrWhiteSpace(message))
            {
                return;
            }

            var request = new GameChatRequestPacket
            {
                PlayerId = localPlayerId,
                Message = message,
                Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            };

            _ = SendAsync(GameOpCode.Game_ChatRequest, request.Encode());
        }

        /// <summary>서버와 연결돼 있는지(재접속 중이거나 끊겼으면 false).</summary>
        public bool IsConnected => isConnected;

        /// <summary>
        /// 다른 맵으로 이동해도 되는지 GameServer에 요청(Game_MapChangeRequest). 서버가 승인하면 이전 맵 방에서 빼고 새 맵 방에
        /// 등록한 뒤 Game_MapChangeAck(OnMapChangeAcked)를, 거부하면 Game_MapChangeRejected(OnMapChangeRejected)를 돌려준다.
        /// 클라이언트는 이 응답을 받은 뒤에 맵을 교체한다(GameSceneManager.SwapMapAsync) - 요청을 보내는 시점에는 새 맵을
        /// 이미 로드해 두되 교체는 하지 않은 상태다. 서버는 좌표를 참고하지 않고 맵 데이터의 진입 지점으로 도착 위치를 정한다.
        /// 재접속 시 입장할 맵은 서버가 승인한 뒤 ConfirmMapChange로 바꾼다(요청만 보낸 시점에는 바꾸지 않는다).
        /// </summary>
        public void SendMapChange(string mapId, float x, float y, float z, float rotationY)
        {
            if (!isConnected)
            {
                return;
            }

            var request = new GameMapChangeRequestPacket
            {
                PlayerId = localPlayerId,
                MapId = mapId,
                X = x,
                Y = y,
                Z = z,
                RotationY = rotationY
            };

            _ = SendAsync(GameOpCode.Game_MapChangeRequest, request.Encode());
        }

        /// <summary>
        /// 서버의 맵 이동 승인 결과를 참고하여 클라이언트가 맵을 교체했을 시 호출 
        /// </summary>
        public void ConfirmMapChange(string mapId)
        {
            if (lastEnterInfo != null)
            {
                lastEnterInfo.MapId = mapId;
            }
        }

        /// <summary>
        /// 맵 이동 승인(OnMapChangeAcked)에 담겨 온 새 맵 시야 안의 플레이어/몬스터를 스폰 이벤트로 알린다. 맵 교체를 마친 뒤
        /// 호출해야 한다(교체하면서 이전 맵의 원격 개체를 비우기 때문에, 먼저 스폰하면 함께 지워진다).
        /// </summary>
        public void DispatchMapChangeEntities(GameEnterAckPacket ack)
        {
            foreach (GamePlayerInfo player in ack.ExistingPlayers)
            {
                OnPlayerJoined?.Invoke(player);
            }

            foreach (GameMonsterInfo monster in ack.ExistingMonsters)
            {
                OnMonsterSpawned?.Invoke(monster);
            }
        }

        /// <summary>
        /// 공격 의사 정보를 GameServer에 전송(Game_AttackRequest)
        /// </summary>
        // 데미지 수치는 보내지 않는다 - 서버가 Game_EnterRequest 때 등록된 자신의 AttackPower를 사용해 그대로 중계하고, 방어력 차감은
        // 각 클라이언트가 target의 로컬 Defense로 직접 계산한다. 
        public void SendAttack(long targetId)
        {
            if (!isConnected)
            {
                return;
            }

            var request = new GameAttackRequestPacket
            {
                AttackerId = localPlayerId,
                TargetId = targetId,
                Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            };

            _ = SendAsync(GameOpCode.Game_AttackRequest, request.Encode());
        }

        /// <summary>
        /// 대쉬 시작을 GameServer에 전송(Game_DashRequest) 
        /// </summary>
        // 서버가 쿨다운을 검증한 뒤 짧은 무적 구간을 기록하고,
        // 그 구간(또는 선딜 도중 대쉬해 사거리를 벗어난 경우)에 도착한 몬스터 공격을 회피로 판정한다.
        // 대쉬 이동 자체는 클라이언트가 하고, 이 알림은 무적 판정의 근거와 다른 플레이어 화면의 대쉬 모션(Game_DashBroadcast)에 쓰인다.
        // isBackward는 어떤 모션(전방/후방)을 보여줄지 정하는 연출용 값이다.

        public void SendDash(bool isBackward)
        {
            if (!isConnected)
            {
                return;
            }

            var request = new GameDashRequestPacket { PlayerId = localPlayerId, IsBackward = isBackward };
            _ = SendAsync(GameOpCode.Game_DashRequest, request.Encode());
        }

        /// <summary>
        /// 사망 후 부활 방식을 GameServer에 전송(Game_ReviveRequest) 
        /// </summary>
        // inPlace가 true면 쓰러진 자리에서, false면 마을(맵의 RespawnPoint)에서 부활한다.
        // 실제 부활과 위치는 서버가 정하며 결과는 Game_PlayerRevived로 온다. 제한 시간 안에 보내지 않으면 서버가 마을 부활로 처리한다.
        public void SendRevive(bool inPlace)
        {
            if (!isConnected)
            {
                return;
            }

            var request = new GameReviveRequestPacket { PlayerId = localPlayerId, InPlace = inPlace };
            _ = SendAsync(GameOpCode.Game_ReviveRequest, request.Encode());
        }

        /// <summary>
        /// 공격 모션을 GameServer에 전송(Game_AttackAnimationRequest)
        /// </summary>
        // SendAttack/SendMonsterAttack과 달리
        // 대상 유무와 무관하게 콤보 타수마다(허공 스윙 포함) 매번 호출해야 한다 - 근처 다른 플레이어가
        // 내 스윙 모션 자체를 볼 수 있어야 하기 때문이다. 데미지 판정에는 전혀 쓰이지 않는 순수 연출용이다.
        // weaponType은 현재 장착 무기(WeaponType enum 값)를 그대로 담아 보낸다 - 서버는 해석하지 않고
        // 그대로 중계하며, 받는 쪽(RemoteCharacterController)이 이 값으로 무기별 애니메이션을 고른다.
        public void SendAttackAnimation(int comboStage, WeaponType weaponType, AttackTargetKind targetKind = AttackTargetKind.None, long targetId = 0)
        {
            if (!isConnected)
            {
                return;
            }

            var request = new GameAttackAnimationRequestPacket
            {
                AttackerId = localPlayerId,
                ComboStage = comboStage,
                WeaponType = (int)weaponType,
                TargetType = (byte)targetKind,
                TargetId = targetId
            };

            _ = SendAsync(GameOpCode.Game_AttackAnimationRequest, request.Encode());
        }

        /// <summary>
        /// 액티브 스킬 사용을 GameServer에 요청한다(Game_SkillRequest). 스킬 id와 시전 방향(yaw, 도)만 보낸다 - 습득/핫바 등록/무기 조건,
        /// 마나, 쿨다운, 범위, 피해는 모두 서버가 판정하고 결과는 OnSkillResultReceived로 돌아온다. 접속 전이면 false를 반환한다.
        /// </summary>
        public bool SendSkill(string skillId, float rotationY)
        {
            if (!isConnected || string.IsNullOrEmpty(skillId))
            {
                return false;
            }

            var request = new GameSkillRequestPacket { PlayerId = localPlayerId, SkillId = skillId, RotationY = rotationY };
            _ = SendAsync(GameOpCode.Game_SkillRequest, request.Encode());
            return true;
        }

        /// <summary>
        /// 핫바(숫자 1~4) 배정을 GameServer에 요청한다(Game_HotbarSetRequest). 4칸의 스킬 id(빈 칸은 빈 문자열)를 한 번에 보낸다.
        /// 서버가 습득 여부/중복을 검증하고, 결과로 서버의 현재 핫바가 OnHotbarReceived로 온다. 접속 전이면 false를 반환한다.
        /// </summary>
        public bool SendHotbarSet(System.Collections.Generic.IReadOnlyList<string> skillIds)
        {
            if (!isConnected || skillIds == null)
            {
                return false;
            }

            var request = new GameHotbarSetRequestPacket { PlayerId = localPlayerId };
            foreach (string id in skillIds)
            {
                request.SkillIds.Add(id ?? string.Empty);
            }

            _ = SendAsync(GameOpCode.Game_HotbarSetRequest, request.Encode());
            return true;
        }

        /// <summary>
        /// 스킬 트리 노드 습득을 GameServer에 요청한다(Game_SkillLearnRequest). 선행 노드 단계 검증은 서버가 하고, 결과는 OnSkillLearnResultReceived,
        /// 바뀐 진행도는 OnSkillBookReceived로 온다. 접속 전이면 false를 반환한다.
        /// </summary>
        public bool SendSkillLearn(string skillId)
        {
            if (!isConnected || string.IsNullOrEmpty(skillId))
            {
                return false;
            }

            var request = new GameSkillLearnRequestPacket { PlayerId = localPlayerId, SkillId = skillId };
            _ = SendAsync(GameOpCode.Game_SkillLearnRequest, request.Encode());
            return true;
        }

        /// <summary>
        /// 보물상자 개봉을 GameServer에 요청한다(Game_ChestOpenRequest). chestId는 MapData/{mapId}.json의
        /// chests[].id와 정확히 일치해야 한다(TreasureChestInteractionController.chestId, MapDataExporter가 내보낸 값).
        /// 결과는 즉시 돌아오지 않고 OnChestOpened(성공 시) 또는 아무 반응 없음(실패 시 - 이미 열렸거나 사거리 밖)으로 온다.
        /// </summary>
        public void SendChestOpenRequest(string chestId)
        {
            if (!isConnected || string.IsNullOrEmpty(chestId))
            {
                return;
            }

            var request = new GameChestOpenRequestPacket { ChestId = chestId };
            _ = SendAsync(GameOpCode.Game_ChestOpenRequest, request.Encode());
        }

        /// <summary>
        /// 몬스터에 대한 공격 의사를 GameServer에 보낸다(Game_MonsterAttackRequest). 플레이어 공격(SendAttack)과
        /// 달리 데미지 계산은 서버가 직접 수행한다 - 몬스터는 소유 클라이언트가 없어 로컬 Defense로 계산할
        /// 대상이 없기 때문이다. 결과는 OnMonsterDamaged(RemainingHp 포함)로 돌아온다.
        /// </summary>
        public void SendMonsterAttack(long monsterId)
        {
            if (!isConnected)
            {
                return;
            }

            var request = new GameMonsterAttackRequestPacket
            {
                AttackerId = localPlayerId,
                MonsterId = monsterId,
                Timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()
            };

            _ = SendAsync(GameOpCode.Game_MonsterAttackRequest, request.Encode());
        }

        /// <summary>
        /// 인벤토리에서 장비를 장착/해제했음을 GameServer에 알린다(Game_StatUpdateRequest).
        /// 서버는 실린 값을 쓰지 않고 MainServer에서 다시 조회해 재계산한다(바뀐 외형은 Game_EquipmentChangedBroadcast로 돌아온다).
        /// 접속 전이면(아직 GameScene 진입 전, 또는 이미 끊긴 상태) 아무 것도 하지 않는다 - 그 경우 최신 값은
        /// 다음 Game_EnterRequest(재접속)에 자연히 실려 간다.
        /// </summary>
        public void SendStatUpdate(int attackPower, int defense)
        {
            if (!isConnected)
            {
                return;
            }

            var request = new GameStatUpdateRequestPacket
            {
                PlayerId = localPlayerId,
                AttackPower = attackPower,
                Defense = defense
            };

            _ = SendAsync(GameOpCode.Game_StatUpdateRequest, request.Encode());
        }

        /// <summary>
        /// 상인의 판매 목록과 매입가를 요청한다(Game_ShopOpenRequest). shopId는 상인의 NpcType 이름이다.
        /// 결과는 OnShopOpened로 돌아온다. 접속 전이면 보내지 않고 false를 반환한다.
        /// </summary>
        public bool SendShopOpen(string shopId)
        {
            if (!isConnected)
            {
                return false;
            }

            var request = new GameShopOpenRequestPacket { PlayerId = localPlayerId, ShopId = shopId };
            _ = SendAsync(GameOpCode.Game_ShopOpenRequest, request.Encode());
            return true;
        }

        /// <summary>
        /// 구매(isBuy) 또는 매입을 요청한다(Game_ShopTradeRequest). 가격 계산과 골드/아이템 변경은 서버가 하고,
        /// 결과는 OnShopTraded로 돌아온다. 접속 전이면 보내지 않고 false를 반환한다.
        /// </summary>
        public bool SendShopTrade(string shopId, string itemId, int quantity, bool isBuy)
        {
            if (!isConnected)
            {
                return false;
            }

            var request = new GameShopTradeRequestPacket { PlayerId = localPlayerId, ShopId = shopId, ItemId = itemId, Quantity = quantity, IsBuy = isBuy };
            _ = SendAsync(GameOpCode.Game_ShopTradeRequest, request.Encode());
            return true;
        }

        /// <summary>
        /// 퀘스트 수락/완료 보고(targetId = questId) 또는 대화(targetId = NPC 종류 이름)를 요청한다(Game_QuestActionRequest).
        /// 결과는 OnQuestActionResult, 진행 상태는 OnQuestLogUpdated로 돌아온다. 접속 전이면 보내지 않고 false를 반환한다.
        /// </summary>
        public bool SendQuestAction(GameQuestAction action, string targetId)
        {
            if (!isConnected)
            {
                return false;
            }

            var request = new GameQuestActionRequestPacket { PlayerId = localPlayerId, Action = action, TargetId = targetId };
            _ = SendAsync(GameOpCode.Game_QuestActionRequest, request.Encode());
            return true;
        }

        /// <summary>
        /// 소비 아이템(물약 등) 사용을 GameServer에 요청한다(Game_UseItemRequest). 회복과 아이템 차감은 서버가 하고,
        /// 결과는 OnUseItemResult(차감 여부), 회복된 체력은 OnPlayerHpChanged로 돌아온다.
        /// 접속 전이면 보내지 않고 false를 반환한다 - 호출측이 응답을 기다리는 상태로 남지 않게 하기 위함이다.
        /// </summary>
        public bool SendUseItem(string itemId)
        {
            if (!isConnected)
            {
                return false;
            }

            var request = new GameUseItemRequestPacket { PlayerId = localPlayerId, ItemId = itemId };
            _ = SendAsync(GameOpCode.Game_UseItemRequest, request.Encode());
            return true;
        }
        #endregion
    }
}
