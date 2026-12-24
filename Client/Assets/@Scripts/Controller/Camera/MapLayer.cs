using UnityEngine;

namespace Incheol.Controller
{
    /// <summary>
    /// 맵 지형 전용 레이어("Map"). 미니맵 카메라가 지형만 그리도록 맵 인스턴스를 이 레이어로 옮긴다.
    /// 캐릭터/몬스터/이펙트는 Default에 남으므로 미니맵에 보이지 않는다.
    /// </summary>
    public static class MapLayer
    {
        private const string LayerName = "Map";

        public static int Index => LayerMask.NameToLayer(LayerName);

        public static int Mask => 1 << Index;

        /// <summary>
        /// 맵을 생성한 직후 호출한다. 메시와 지형만 옮기고 맵에 배치된 파티클 등은 Default에 남긴다.
        /// </summary>
        public static void Assign(GameObject mapRoot)
        {
            int layer = Index;
            foreach (MeshRenderer meshRenderer in mapRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                meshRenderer.gameObject.layer = layer;
            }

            foreach (Terrain terrain in mapRoot.GetComponentsInChildren<Terrain>(true))
            {
                terrain.gameObject.layer = layer;
            }
        }
    }
}
