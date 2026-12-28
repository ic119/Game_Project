using Incheol.Utils;
using UnityEngine;

namespace Incheol.Modules
{
    /// <summary>
    /// 서버가 후보 id로 알려주는 오브젝트(보물상자, 던전 게이트)를 후보 마커 위치에 생성한다.
    /// </summary>
    public static class CandidateMarkerSpawner
    {
        /// <summary>
        /// 후보 마커가 부모면 마커의 위치/회전을 그대로 따른다. 맵 프리팹 안에 있어 맵과 함께 정리되기도 한다.
        /// 못 찾으면(맵 데이터와 프리팹이 어긋난 경우) 서버가 알려준 좌표에 fallbackParent 밑으로 만든다.
        /// </summary>
        /// <param name="label">마커를 못 찾았을 때 로그에 넣을 대상 이름.</param>
        public static GameObject Spawn<TMarker, TOwner>(GameObject prefab, string id, Transform fallbackParent, Vector3 fallbackPosition, string label, bool logMissingMarker = true)
            where TMarker : Component
        {
            Transform marker = FindMarker<TMarker>(id);
            GameObject instance;
            if (marker != null)
            {
                instance = AddressableAssetManager.Instance.InstantiatePrefab(prefab, marker);
                instance.transform.localPosition = Vector3.zero;
                instance.transform.localRotation = Quaternion.identity;
            }
            else
            {
                if (logMissingMarker)
                {
                    DebugLogManager.GenerateErrorMessage<TOwner>($"{label} 후보 '{id}'에 해당하는 마커를 씬에서 찾을 수 없어 서버 좌표에 생성합니다.");
                }

                instance = AddressableAssetManager.Instance.InstantiatePrefab(prefab, fallbackParent);
                instance.transform.position = fallbackPosition;
            }

            return instance;
        }

        // id와 이름이 같은 마커 오브젝트를 현재 씬에서 찾는다(MapDataExporter가 마커 이름을 그대로 후보 id로 내보냈다). 못 찾으면 null.
        private static Transform FindMarker<TMarker>(string id) where TMarker : Component
        {
            foreach (TMarker marker in Object.FindObjectsByType<TMarker>(FindObjectsInactive.Include))
            {
                if (marker.gameObject.name == id)
                {
                    return marker.transform;
                }
            }

            return null;
        }
    }
}
