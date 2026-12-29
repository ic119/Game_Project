using GameServer.Logging;
using Microsoft.Extensions.Logging;
using System.Net.Http.Json;
using GameServer.Combat;
using GameServer.Shops;
using GameServer.Skills;
using Microsoft.Extensions.Configuration;

namespace GameServer.Networking
{
    // MainServer의 서버 간 API(api/internal/characters/...)를 호출해 캐릭터 데이터를 직접 바꾼다.
    // 몬스터 처치 보상 저장과 소비 아이템 차감처럼 "클라이언트가 값이나 시점을 정하면 안 되는" 쓰기 작업이 대상이다 -
    // 예전에는 클라이언트가 MainServer에 대신 저장을 요청해 보상 값을 위조하거나, 아이템 차감과 효과(회복)를
    // 따로 처리할 수 있었다. 이제 GameServer가 결과를 계산/적용하면서 이 경로로만 저장하고, 클라이언트는 표시만 한다.
    public class MainServerInternalApi
    {
        private static readonly ILogger Log = GameLog.For<MainServerInternalApi>();

        private const string InternalApiKeyHeader = "X-Internal-Api-Key";

        private readonly HttpClient _httpClient;
        private readonly string _internalApiKey;

        public MainServerInternalApi(IConfiguration configuration)
        {
            string mainServerBaseUrl = configuration["AuthServer:BaseUrl"]
                ?? throw new InvalidOperationException("AuthServer:BaseUrl 설정이 없습니다.");
            _internalApiKey = configuration["InternalApi:Key"] is { Length: > 0 } key
                ? key
                : throw new InvalidOperationException("InternalApi:Key 설정이 없습니다.");
#if !DEBUG
            // 배포 빌드(Release, Docker)에서는 예시 값으로 기동하지 않는다 - 저장소에 공개된 값이라 누구나 내부 API를 호출할 수 있다.
            if (_internalApiKey.Contains("CHANGE_ME", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("예시 InternalApi:Key(CHANGE_ME...)를 쓰고 있습니다. INTERNAL_API_KEY를 실제 랜덤 값으로 설정하세요.");
            }
#endif

            var handler = new HttpClientHandler();
#if DEBUG
            // PlayerAuthValidator와 동일한 이유 - 로컬 개발 MainServer의 자체 서명 인증서를 신뢰하기 위한 우회(Release 제외).
            handler.ServerCertificateCustomValidationCallback = (_, _, _, _) => true;
#endif
            // 호출한 세션이 응답을 기다리므로, MainServer가 응답하지 않을 때 기본값(100초)만큼
            // 그 세션의 패킷 처리가 멈추지 않도록 짧게 제한한다.
            _httpClient = new HttpClient(handler)
            {
                BaseAddress = new Uri(mainServerBaseUrl),
                Timeout = TimeSpan.FromSeconds(5)
            };
        }

        // 몬스터 처치 보상 저장(KillRewardSaver가 호출한다). level/exp는 GameServer가 계산한 최종 값, goldGained/items는
        // 이번 처치로 더할 증가분이다. rewardId가 같은 요청은 MainServer가 한 번만 반영하므로 실패 시 같은 id로 다시 보내도 된다.
        public async Task<InternalApiResult> SaveKillRewardsAsync(Guid rewardId, long characterId, int level, int exp, int goldGained, IReadOnlyList<(string ItemId, int Qty)> items, CancellationToken ct)
        {
            var body = new
            {
                _rewardId = rewardId,
                _level = level,
                _exp = exp,
                _goldGained = (long)goldGained,
                _items = items.Select(item => new { _itemId = item.ItemId, _qty = item.Qty }).ToList()
            };

            int? statusCode = await PostAsync($"/api/internal/characters/{characterId}/kill-rewards", JsonContent.Create(body), "처치 보상 저장", characterId, ct);
            return ToResult(statusCode);
        }

        // 소비 아이템 1개 차감. 보유하지 않은 아이템이면(400) false - 호출측은 효과를 적용하지 않는다.
        public async Task<bool> ConsumeItemAsync(long characterId, string itemId, CancellationToken ct)
        {
            int? statusCode = await PostAsync($"/api/internal/characters/{characterId}/items/{Uri.EscapeDataString(itemId)}/consume", null, "아이템 차감", characterId, ct);
            return statusCode is >= 200 and < 300;
        }

        // 상점 거래 저장. tradeId가 같은 요청은 MainServer가 한 번만 반영하므로, 결과가 Unknown이면 같은 id로 다시 보낸다.
        public async Task<ShopTradeResult> ApplyShopTradeAsync(Guid tradeId, long characterId, TradeOrder order, CancellationToken ct)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/internal/characters/{characterId}/trades")
            {
                Content = JsonContent.Create(new
                {
                    _tradeId = tradeId,
                    _itemId = order.ItemId,
                    _quantityDelta = order.QuantityDelta,
                    _goldDelta = order.GoldDelta,
                    _maxStack = order.MaxStack
                })
            };
            request.Headers.Add(InternalApiKeyHeader, _internalApiKey);

            try
            {
                using HttpResponseMessage response = await _httpClient.SendAsync(request, ct);
                int statusCode = (int)response.StatusCode;

                // 200은 반영, 409는 골드/수량 부족 등으로 거부(사유가 본문에 있다).
                if (statusCode is 200 or 409
                    && await response.Content.ReadFromJsonAsync<ShopTradeBody>(cancellationToken: ct) is { } body)
                {
                    return new ShopTradeResult(statusCode == 200 ? ShopTradeStatus.Success : ShopTradeStatus.Rejected,
                        body._reason, body._gold, body._quantity);
                }

                Log.LogWarning("상점 거래 저장 실패 (CharacterId={CharacterId}) : HTTP {StatusCode}", characterId, statusCode);
                return new ShopTradeResult(statusCode >= 500 ? ShopTradeStatus.Unknown : ShopTradeStatus.Failed, string.Empty, 0, 0);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                Log.LogWarning("상점 거래 저장 실패 (CharacterId={CharacterId}) : {Reason}", characterId, ex.Message);
                return new ShopTradeResult(ShopTradeStatus.Unknown, string.Empty, 0, 0);
            }
        }

        private sealed record ShopTradeBody(string _reason, long _gold, int _quantity);

        // 수락/완료한 퀘스트 조회. 입장 시 호출하며, 실패하면 null.
        public async Task<List<(string QuestId, bool Completed, IReadOnlyList<int> Progress)>?> FetchQuestsAsync(long characterId, CancellationToken ct)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/internal/characters/{characterId}/quests");
            request.Headers.Add(InternalApiKeyHeader, _internalApiKey);

            try
            {
                using HttpResponseMessage response = await _httpClient.SendAsync(request, ct);
                if (!response.IsSuccessStatusCode)
                {
                    Log.LogWarning("퀘스트 상태 조회 실패 (CharacterId={CharacterId}) : HTTP {StatusCode}", characterId, (int)response.StatusCode);
                    return null;
                }

                QuestsBody? body = await response.Content.ReadFromJsonAsync<QuestsBody>(cancellationToken: ct);
                return body?._quests?
                    .Select(q => (q._questId, q._completed, (IReadOnlyList<int>)q._progress))
                    .ToList();
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                Log.LogWarning("퀘스트 상태 조회 실패 (CharacterId={CharacterId}) : {Reason}", characterId, ex.Message);
                return null;
            }
        }

        // 퀘스트 수락/진행 저장. 목표마다 큰 값이 남으므로 실패하면 그대로 다시 보내도 된다.
        public async Task<InternalApiResult> SaveQuestProgressAsync(long characterId, string questId, int[] progress, CancellationToken ct)
        {
            int? statusCode = await SendAsync(HttpMethod.Put, $"/api/internal/characters/{characterId}/quests/{Uri.EscapeDataString(questId)}",
                JsonContent.Create(new { _progress = progress }), "퀘스트 진행 저장", characterId, ct);
            return ToResult(statusCode);
        }

        // 퀘스트 완료 저장. completionId가 같은 요청은 MainServer가 한 번만 반영하므로, 결과가 Unknown이면 같은 id로 다시 보낸다.
        public async Task<QuestCompletionResult> CompleteQuestAsync(Guid completionId, long characterId, string questId, int gold,
            IReadOnlyList<QuestItemChange> consume, IReadOnlyList<QuestItemChange> items, CancellationToken ct)
        {
            static object ToBody(QuestItemChange item) => new { _itemId = item.ItemId, _qty = item.Quantity, _maxStack = item.MaxStack };

            using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/internal/characters/{characterId}/quest-completions")
            {
                Content = JsonContent.Create(new
                {
                    _completionId = completionId,
                    _questId = questId,
                    _gold = (long)gold,
                    _consume = consume.Select(ToBody).ToList(),
                    _items = items.Select(ToBody).ToList()
                })
            };
            request.Headers.Add(InternalApiKeyHeader, _internalApiKey);

            try
            {
                using HttpResponseMessage response = await _httpClient.SendAsync(request, ct);
                int statusCode = (int)response.StatusCode;

                if (statusCode is 200 or 409
                    && await response.Content.ReadFromJsonAsync<QuestCompletionBody>(cancellationToken: ct) is { } body)
                {
                    return new QuestCompletionResult(statusCode == 200 ? QuestCompletionStatus.Success : QuestCompletionStatus.Rejected, body._reason);
                }

                Log.LogWarning("퀘스트 완료 저장 실패 (CharacterId={CharacterId}) : HTTP {StatusCode}", characterId, statusCode);
                return new QuestCompletionResult(statusCode >= 500 ? QuestCompletionStatus.Unknown : QuestCompletionStatus.Failed, string.Empty);
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                Log.LogWarning("퀘스트 완료 저장 실패 (CharacterId={CharacterId}) : {Reason}", characterId, ex.Message);
                return new QuestCompletionResult(QuestCompletionStatus.Unknown, string.Empty);
            }
        }

        private sealed record QuestBody(string _questId, bool _completed, List<int> _progress);

        private sealed record QuestsBody(List<QuestBody> _quests);

        private sealed record QuestCompletionBody(string _reason);

        // 아이템을 수량과 상관없이 모두 삭제(던전 열쇠 회수). 없어도 성공이다.
        public async Task<InternalApiResult> RemoveAllItemAsync(long characterId, string itemId, CancellationToken ct)
        {
            int? statusCode = await SendAsync(HttpMethod.Delete, $"/api/internal/characters/{characterId}/items/{Uri.EscapeDataString(itemId)}", null, "아이템 회수", characterId, ct);
            return ToResult(statusCode);
        }

        // 캐릭터 원본 데이터 조회(장비 변경 후 전투 스탯 재계산용). 사용자 AccessToken은 30분이면 만료되므로 입장 이후의
        // 재조회는 이 서버 간 경로로 한다. 실패하면 null(호출측은 이전 값을 유지한다).
        public async Task<CharacterSnapshot?> FetchCharacterAsync(long characterId, CancellationToken ct)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/internal/characters/{characterId}");
            request.Headers.Add(InternalApiKeyHeader, _internalApiKey);

            try
            {
                using HttpResponseMessage response = await _httpClient.SendAsync(request, ct);
                if (!response.IsSuccessStatusCode)
                {
                    Log.LogWarning("캐릭터 조회 실패 (CharacterId={CharacterId}) : HTTP {StatusCode}", characterId, (int)response.StatusCode);
                    return null;
                }

                return CharacterSnapshot.FromCharacterResponseJson(await response.Content.ReadAsStringAsync(ct));
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                Log.LogWarning("캐릭터 조회 실패 (CharacterId={CharacterId}) : {Reason}", characterId, ex.Message);
                return null;
            }
        }

        // 스킬 상태(습득 노드/등급/레벨/숙련도/핫바)와 저장 버전 조회. 입장 시 호출한다. 실패하면 null - 호출측은 입장을 거부해야 한다
        // (빈 상태로 시작해 저장하면 DB의 진행도를 덮어쓰게 된다).
        public async Task<SkillSaveData?> FetchSkillStateAsync(long characterId, CancellationToken ct)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/internal/characters/{characterId}/skills");
            request.Headers.Add(InternalApiKeyHeader, _internalApiKey);

            try
            {
                using HttpResponseMessage response = await _httpClient.SendAsync(request, ct);
                if (!response.IsSuccessStatusCode)
                {
                    Log.LogWarning("스킬 상태 조회 실패 (CharacterId={CharacterId}) : HTTP {StatusCode}", characterId, (int)response.StatusCode);
                    return null;
                }

                SkillStateBody? body = await response.Content.ReadFromJsonAsync<SkillStateBody>(cancellationToken: ct);
                if (body?._skills is null)
                {
                    return null;
                }

                return new SkillSaveData(body._revision, body._skills
                    .Select(s => new SkillSaveEntry(s._skillId, s._grade, s._level, s._proficiency, s._promotionProgress, s._hotbarSlot))
                    .ToList());
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                Log.LogWarning("스킬 상태 조회 실패 (CharacterId={CharacterId}) : {Reason}", characterId, ex.Message);
                return null;
            }
        }

        // 스킬 상태 전체 저장(KillRewardSaver의 캐릭터별 저장 큐가 호출한다). 같은 상태를 다시 보내도 결과가 같고, MainServer는
        // 저장된 버전 이하의 요청을 무시하므로 실패 시 그대로 다시 보내도 된다.
        public async Task<InternalApiResult> SaveSkillStateAsync(long characterId, SkillSaveData data, CancellationToken ct)
        {
            var body = new SkillStateBody(data.Revision, data.Skills
                .Select(s => new SkillEntryBody(s.SkillId, s.Grade, s.Level, s.Proficiency, s.PromotionProgress, s.HotbarSlot))
                .ToList());

            int? statusCode = await SendAsync(HttpMethod.Put, $"/api/internal/characters/{characterId}/skills", JsonContent.Create(body), "스킬 상태 저장", characterId, ct);
            return ToResult(statusCode);
        }

        // MainServer CharacterServer/DTOs/SkillStateDtos.cs와 같은 JSON 형식.
        private sealed record SkillEntryBody(string _skillId, int _grade, int _level, int _proficiency, int _promotionProgress, int? _hotbarSlot);

        private sealed record SkillStateBody(long _revision, List<SkillEntryBody> _skills);

        private static InternalApiResult ToResult(int? statusCode) => statusCode switch
        {
            >= 200 and < 300 => InternalApiResult.Success,
            // 응답 없음(연결 실패/타임아웃), 서버 오류, 과부하는 잠시 뒤 다시 보내면 될 수 있다.
            null or >= 500 or 408 or 429 => InternalApiResult.RetryableFailure,
            // 그 밖의 4xx(캐릭터 삭제됨, 잘못된 요청, 내부 키 불일치)는 다시 보내도 같은 결과다.
            _ => InternalApiResult.PermanentFailure
        };

        // 응답 상태 코드를 반환하고, 응답을 받지 못했으면(연결 실패/타임아웃) null을 반환한다. 실패해도 예외를 던지지 않는다 -
        // MainServer 호출 실패로 게임 세션 자체가 끊기면 안 되기 때문이다.
        private Task<int?> PostAsync(string path, HttpContent? content, string actionName, long characterId, CancellationToken ct)
            => SendAsync(HttpMethod.Post, path, content, actionName, characterId, ct);

        private async Task<int?> SendAsync(HttpMethod method, string path, HttpContent? content, string actionName, long characterId, CancellationToken ct)
        {
            using var request = new HttpRequestMessage(method, path) { Content = content };
            request.Headers.Add(InternalApiKeyHeader, _internalApiKey);

            try
            {
                using HttpResponseMessage response = await _httpClient.SendAsync(request, ct);
                if (!response.IsSuccessStatusCode)
                {
                    Log.LogWarning("{Action} 실패 (CharacterId={CharacterId}) : HTTP {StatusCode}", actionName, characterId, (int)response.StatusCode);
                }

                return (int)response.StatusCode;
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !ct.IsCancellationRequested)
            {
                // MainServer 연결 실패/타임아웃(HttpClient 타임아웃은 TaskCanceledException으로 온다) - 서버 종료로 인한
                // 취소만 호출측으로 흘려보내고, 나머지는 로그만 남긴다.
                Log.LogWarning("{Action} 실패 (CharacterId={CharacterId}) : {Reason}", actionName, characterId, ex.Message);
                return null;
            }
        }
    }

    public enum ShopTradeStatus
    {
        Success,
        Rejected,
        Failed,
        Unknown // 응답을 받지 못했거나 서버 오류 - 반영됐는지 알 수 없다.
    }

    public readonly record struct ShopTradeResult(ShopTradeStatus Status, string Reason, long Gold, int Quantity);

    public readonly record struct QuestItemChange(string ItemId, int Quantity, int MaxStack);

    public enum QuestCompletionStatus
    {
        Success,
        Rejected,
        Failed,
        Unknown // 응답을 받지 못했거나 서버 오류 - 반영됐는지 알 수 없다.
    }

    public readonly record struct QuestCompletionResult(QuestCompletionStatus Status, string Reason);

    public enum InternalApiResult
    {
        Success,
        RetryableFailure,
        PermanentFailure
    }
}
