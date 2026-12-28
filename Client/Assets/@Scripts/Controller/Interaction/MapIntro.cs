using UnityEngine;

namespace Incheol.Controller.Interaction
{
    /// <summary>
    /// 맵 프리팹 루트에 붙이면 그 맵에 들어올 때 화면이 어둠에서 밝아지며 맵 이름이 뜬다.
    /// 재생은 GameSceneManager가 로딩 화면을 걷은 뒤에 한다.
    /// </summary>
    public class MapIntro : MonoBehaviour
    {
        [SerializeField] private string title;
        [SerializeField] private string subtitle;

        public string Title => title;
        public string Subtitle => subtitle;
    }
}
