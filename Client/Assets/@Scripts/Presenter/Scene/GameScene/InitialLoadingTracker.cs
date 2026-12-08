using Incheol.Modules;
using Incheol.Utils;
using UnityEngine;

namespace Incheol.Presenter.Scene
{
    /// <summary>
    /// 로비에서 시작 버튼으로 들어오면 SceneLoadManager가 프리로드와 씬 로드로 HandoffProgress(70%)까지 채운 뒤 로딩바를
    /// 넘겨준다. 맵/UI/플레이어 생성과 서버 입장은 GameScene에서 이어지므로, 이 클래스는 단계별로 제목과 나머지 진행률을 채우고
    /// 서버 입장이 확인되면(또는 타임아웃/연결 실패 시) 숨기는 책임을 진다. GameScene을 에디터에서 바로 실행하는 등 로딩바가
    /// 없으면 모든 메서드가 아무 일도 하지 않는다.
    /// </summary>
    public class InitialLoadingTracker
    {
        // 입장 응답이 오지 않는 등 예상 밖의 이유로 로딩바가 화면을 영원히 가리지 않도록 하는 안전장치.
        private const float TimeoutSeconds = 30f;

        private readonly MonoBehaviour owner;
        private readonly System.Action<string> onFailed;
        private bool isActive;

        // 타임아웃이 났을 때 어느 단계에서 멈췄는지 알려 주기 위해 마지막으로 보고된 단계를 기억한다.
        private string lastStage = "최초 로딩 시작";

        // 화면에 표시 중인 진행률(0~1)과, 현재 단계가 응답을 기다리는 동안 천천히 다가갈 상한.
        // 서버 응답처럼 길이를 알 수 없는 단계에서도 바가 멈춰 보이지 않도록 상한을 향해 조금씩 채우되, 상한은 넘지 않는다.
        private float displayedProgress;
        private float stageCeiling;

        // 현재 단계 상한까지 남은 거리 중 초당 얼마를 채울지. 남은 거리에 비례하므로 상한에 가까워질수록 느려진다.
        private const float CreepRatePerSecond = 0.6f;

        /// <summary>최초 로딩 중이라 이 트래커가 로딩바를 숨길 책임을 지고 있으면 true.</summary>
        public bool IsActive => isActive;

        /// <param name="onFailed">타임아웃 등으로 최초 로딩이 끝내 끝나지 않았을 때 사유와 함께 호출된다. 호출 시점에는 아직 IsActive가 true이며,
        /// 받는 쪽이 Abandon()으로 로딩바를 정리해야 한다. null이면 로딩바만 숨긴다.</param>
        public InitialLoadingTracker(MonoBehaviour owner, System.Action<string> onFailed = null)
        {
            this.owner = owner;
            this.onFailed = onFailed;
        }

        private enum LoadingBarViewState
        {
            Missing,
            Hidden,
            Visible
        }

        /// <summary>
        /// 이전 씬에서 이어받은 로딩바가 떠 있으면 이 씬이 숨길 책임을 진다. 입장 응답(OnEntered)이 끝내 오지 않는 경우를 대비해 타임아웃을 건다.
        /// </summary>
        public void Begin()
        {
            LoadingBarViewState state = GameManager.Instance != null && GameManager.Instance.LoadingBarView != null
                ? (GameManager.Instance.LoadingBarView.gameObject.activeInHierarchy ? LoadingBarViewState.Visible : LoadingBarViewState.Hidden)
                : LoadingBarViewState.Missing;

            isActive = state == LoadingBarViewState.Visible;

            if (isActive)
            {
                // SceneLoadManager는 로딩바를 넘길 때 HandoffProgress까지만 채운다. 나머지는 이 트래커가 단계별로 채운다.
                displayedProgress = SceneLoadManager.HandoffProgress;
                stageCeiling = SceneLoadManager.HandoffProgress;
                GameManager.Instance?.LoadingBarView?.UpdateProgress(displayedProgress);

                _ = TimeoutAsync();
                _ = CreepAsync();
            }
        }

        /// <summary>
        /// 최초 로딩 중일 때만 로딩바의 제목과 진행률을 갱신한다. 진행률은 _stageStart로 즉시 올리고(이미 더 높으면 유지),
        /// 다음 Report까지 _stageEnd를 향해 천천히 채운다. 진행률은 절대 되돌아가지 않는다.
        /// </summary>
        public void Report(string title, float _stageStart, float _stageEnd)
        {
            if (!isActive)
            {
                return;
            }

            lastStage = title;
            GameManager.Instance?.LoadingBarView?.UpdateTitle(title);

            stageCeiling = Mathf.Max(stageCeiling, _stageEnd);
            SetDisplayedProgress(_stageStart);
        }

        /// <summary>서버 입장이 확인되면 100%를 잠깐 보여준 뒤 로딩바를 숨긴다.</summary>
        public async Awaitable CompleteAsync()
        {
            if (!isActive)
            {
                return;
            }

            Report("입장 완료", 1f, 1f);
            await Awaitable.WaitForSecondsAsync(0.2f);

            if (owner == null)
            {
                return;
            }

            Hide();
        }

        /// <summary>이어받은 최초 로딩바를 숨긴다. 여러 번 불러도 한 번만 동작한다(맵 이동/재접속 로딩바와 섞이지 않는다).</summary>
        public void Hide()
        {
            if (!isActive)
            {
                return;
            }

            isActive = false;
            ClearAndHideLoadingBar();
        }

        /// <summary>
        /// 최초 로딩 여부와 무관하게 로딩바를 숨기고 추적을 끝낸다. 접속이 끝내 실패해 로비로 돌아갈 때 쓴다 -
        /// 재접속 안내 로딩바가 떠 있을 수 있어 Hide와 달리 항상 숨긴다.
        /// </summary>
        public void Abandon()
        {
            isActive = false;
            ClearAndHideLoadingBar();
        }

        private async Awaitable TimeoutAsync()
        {
            await Awaitable.WaitForSecondsAsync(TimeoutSeconds);

            if (owner == null || !isActive)
            {
                return;
            }

            string reason = $"게임 입장이 {TimeoutSeconds:0}초 안에 끝나지 않았습니다. (마지막 단계 : {lastStage})";
            DebugLogManager.GenerateErrorMessage<InitialLoadingTracker>(reason);

            // 로딩바만 숨기면 서버에 입장하지 못한 채 맵에 덩그러니 남는다 - 실패로 알리고 정리는 받는 쪽에 맡긴다.
            if (onFailed != null)
            {
                onFailed(reason);
                return;
            }

            Hide();
        }

        private void SetDisplayedProgress(float _progress)
        {
            if (_progress <= displayedProgress)
            {
                return;
            }

            displayedProgress = Mathf.Min(_progress, 1f);
            GameManager.Instance?.LoadingBarView?.UpdateProgress(displayedProgress);
        }

        /// <summary>최초 로딩이 끝날 때까지 매 프레임 현재 단계 상한을 향해 진행률을 조금씩 올린다.</summary>
        private async Awaitable CreepAsync()
        {
            while (owner != null && isActive)
            {
                float remaining = stageCeiling - displayedProgress;
                if (remaining > 0.0005f)
                {
                    SetDisplayedProgress(displayedProgress + remaining * Mathf.Min(1f, CreepRatePerSecond * Time.unscaledDeltaTime));
                }

                await Awaitable.NextFrameAsync();
            }
        }

        private static void ClearAndHideLoadingBar()
        {
            // LoadingBarView는 풀에서 재사용되는 인스턴스라 다음 사용처에 이 문구가 남지 않게 비운다.
            GameManager.Instance?.LoadingBarView?.UpdateTitle(string.Empty);
            GameManager.Instance?.HideLoadingBar();
        }
    }
}
