using System;
using System.Collections.Generic;
using UnityEngine;

namespace Incheol.Controller
{
    /// <summary>
    /// 맵 프리팹 루트에 두는 가림 처리. 카메라와 플레이어(와 그 주변 바닥) 사이에 있는 벽/아치/샹들리에를 반투명하게 만든다.
    /// 콜라이더 없이 렌더러 bounds로 판정하므로 장식처럼 콜라이더가 없는 오브젝트도 대상이 된다.
    /// </summary>
    public class MapOccluderFader : MonoBehaviour
    {
        [Serializable]
        private struct FadeMaterialPair
        {
            public Material opaque;
            public Material faded;
        }

        private sealed class Occluder
        {
            public Renderer Renderer;
            public Material[] Opaque;
            public Material[] Faded;
            public float Alpha = 1f;
            public bool Blocking;
        }

        #region Variable
        [Tooltip("원본 머티리얼과, 가릴 때 대신 쓸 반투명 머티리얼의 짝. 여기에 없는 머티리얼을 쓰는 렌더러는 건드리지 않는다.")]
        [SerializeField] private FadeMaterialPair[] materials;

        [Tooltip("가릴 때의 불투명도.")]
        [SerializeField, Range(0f, 1f)] private float fadedAlpha = 0.25f;

        [Tooltip("불투명도가 1초에 바뀌는 양.")]
        [SerializeField, Min(0.1f)] private float fadeSpeed = 4f;

        [Tooltip("플레이어 주변 이 반경(m)의 바닥을 가리는 것도 흐리게 해서 길과 입구가 보이게 한다.")]
        [SerializeField, Min(0f)] private float revealRadius = 2.5f;

        [Tooltip("윗면이 플레이어 발보다 이 높이(m) 이상인 렌더러만 흐리게 한다. 바닥과 낮은 소품을 제외하기 위한 값.")]
        [SerializeField, Min(0f)] private float minOccluderHeight = 1.2f;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private readonly List<Occluder> occluders = new();
        private readonly Vector3[] samples = new Vector3[6];
        private MaterialPropertyBlock block;
        #endregion

        #region LifeCycle
        private void Awake()
        {
            block = new MaterialPropertyBlock();

            var fadedByOpaque = new Dictionary<Material, Material>();
            foreach (FadeMaterialPair pair in materials)
            {
                if (pair.opaque != null && pair.faded != null)
                {
                    fadedByOpaque[pair.opaque] = pair.faded;
                }
            }

            foreach (MeshRenderer meshRenderer in GetComponentsInChildren<MeshRenderer>(true))
            {
                Material[] opaque = meshRenderer.sharedMaterials;
                var faded = new Material[opaque.Length];
                bool hasFaded = false;

                for (int i = 0; i < opaque.Length; i++)
                {
                    faded[i] = opaque[i];
                    if (opaque[i] != null && fadedByOpaque.TryGetValue(opaque[i], out Material replacement))
                    {
                        faded[i] = replacement;
                        hasFaded = true;
                    }
                }

                if (hasFaded)
                {
                    occluders.Add(new Occluder { Renderer = meshRenderer, Opaque = opaque, Faded = faded });
                }
            }
        }

        private void LateUpdate()
        {
            Transform target = CameraOrbitController.Instance != null ? CameraOrbitController.Instance.FollowTarget : null;
            Camera mainCamera = Camera.main;
            if (target == null || mainCamera == null)
            {
                return;
            }

            UpdateSamples(target.position, mainCamera.transform);

            float minTop = target.position.y + minOccluderHeight;
            Vector3 cameraPosition = mainCamera.transform.position;
            foreach (Occluder occluder in occluders)
            {
                occluder.Blocking = IsBlocking(occluder.Renderer.bounds, cameraPosition, minTop);
                Apply(occluder);
            }
        }

        private void OnDisable()
        {
            foreach (Occluder occluder in occluders)
            {
                if (occluder.Renderer != null && occluder.Alpha < 1f)
                {
                    occluder.Alpha = 1f;
                    Restore(occluder);
                }
            }
        }
        #endregion

        #region Method
        // 몸통, 머리, 그리고 화면 기준 앞/뒤/좌/우 바닥.
        private void UpdateSamples(Vector3 feet, Transform cameraTransform)
        {
            Vector3 right = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized * revealRadius;
            Vector3 forward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized * revealRadius;
            Vector3 low = feet + Vector3.up * 0.5f;

            samples[0] = feet + Vector3.up;
            samples[1] = feet + Vector3.up * 1.8f;
            samples[2] = low + right;
            samples[3] = low - right;
            samples[4] = low + forward;
            samples[5] = low - forward;
        }

        private bool IsBlocking(Bounds bounds, Vector3 cameraPosition, float minTop)
        {
            if (bounds.max.y < minTop)
            {
                return false;
            }

            foreach (Vector3 sample in samples)
            {
                Vector3 toCamera = cameraPosition - sample;
                var ray = new Ray(sample, toCamera);

                // 거리가 0에 가까우면 그 지점을 감싸는 큰 메시(계단 등)이므로 가림으로 보지 않는다.
                if (bounds.IntersectRay(ray, out float distance) && distance > 0.3f && distance < toCamera.magnitude)
                {
                    return true;
                }
            }

            return false;
        }

        private void Apply(Occluder occluder)
        {
            float goal = occluder.Blocking ? fadedAlpha : 1f;
            if (Mathf.Approximately(occluder.Alpha, goal))
            {
                return;
            }

            bool wasOpaque = occluder.Alpha >= 1f;
            occluder.Alpha = Mathf.MoveTowards(occluder.Alpha, goal, fadeSpeed * Time.deltaTime);

            if (occluder.Alpha >= 1f)
            {
                Restore(occluder);
                return;
            }

            if (wasOpaque)
            {
                occluder.Renderer.sharedMaterials = occluder.Faded;
            }

            Color color = occluder.Faded[0].HasProperty(BaseColorId) ? occluder.Faded[0].GetColor(BaseColorId) : Color.white;
            color.a = occluder.Alpha;
            block.SetColor(BaseColorId, color);
            occluder.Renderer.SetPropertyBlock(block);
        }

        private static void Restore(Occluder occluder)
        {
            occluder.Renderer.sharedMaterials = occluder.Opaque;
            occluder.Renderer.SetPropertyBlock(null);
        }
        #endregion
    }
}
