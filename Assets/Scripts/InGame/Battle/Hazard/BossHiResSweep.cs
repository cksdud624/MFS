using System.Threading;
using Common;
using Cysharp.Threading.Tasks;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle.Hazard
{
    /// <summary>
    /// 압축 패턴(P2-02)에서 결투자 대신 화면을 가로지르는 고화질 그림. 압축 공간 가운데를 기준으로 한 월드 고정 경로로 한쪽 화면 밖에서 반대쪽 화면 밖까지 지나간다.
    /// 높이 = 시작할 때 화면 높이 × ViewHeight (1보다 크면 화면을 넘쳐 카메라를 가린다). 폴더의 스프라이트를 이름순으로 돌린다(한 장이면 정지 그림).
    /// 위치, 크기, 밝기, 방향, 속도는 설정 에셋(BossCompressSweepSettings)에서 고친다
    /// </summary>
    public static class BossHiResSweep
    {
        #region Public
        /// <summary>
        /// 그 폴더(Addressables 주소의 앞부분)의 컷들을 이름순으로 읽는다. 다 쓰면 ReleaseFrames로 놓는다.
        /// 그림은 Editor/BossHiResTextureImport가 스프라이트로 가져오므로 텍스처를 스프라이트로 바꾸지 않는다
        /// </summary>
        public static async UniTask<Sprite[]> LoadFrames(AssetManager assets, string folder)
        {
#if UNITY_EDITOR
            //작업 도구가 넣어 둔 그림이 있으면 그것을 쓴다 (내보내기 전 러프를 바로 본다)
            var toolFrames = BossCompressSweepSettings.ToolFrames?.Invoke(folder);
            if (toolFrames != null && toolFrames.Length > 0) return toolFrames;
#endif
            var sprites = await assets.LoadAllAsync<Sprite>(folder);
            return sprites.ToArray();
        }

        /// <summary>LoadFrames로 읽은 그 폴더의 그림을 놓는다. 작업 도구가 넣어 준 그림은 Addressables로 읽은 것이 아니라서 놓을 것이 없다</summary>
        public static void ReleaseFrames(AssetManager assets, string folder) => assets.ReleaseFolder(folder);

        /// <summary>
        /// 그림 한 번을 지나가게 하고 다 지나가면 끝난다. spaceCenter는 압축 공간 가운데(월드), direction은 지나가는 쪽(+1 오른쪽으로, -1 왼쪽으로)이다.
        /// 크기와 기본 경로 길이는 시작할 때의 화면 크기로 한 번 정한다(근경이 화면을 가리는 크기). 그림 순서와 재질은 reference(결투자 몸 그림)를 따른다
        /// </summary>
        public static async UniTask Play(Sprite[] frames, Vector2 spaceCenter, float direction, BossCompressSweepSettings.Image look, SpriteRenderer reference,
            int orderOffset, float fps, float duration, CancellationToken cancellationToken)
        {
            var go = new GameObject("Boss HiRes Sweep");
            try
            {
                var renderer = go.AddComponent<SpriteRenderer>();
                renderer.sprite = frames[0];
                //그림이 보는 쪽과 지나가는 쪽이 다르면 뒤집는다
                renderer.flipX = look.FacesRight ? direction < 0f : direction > 0f;
                int baseOrder = 0;
                if (reference != null)
                {
                    renderer.sortingLayerID = reference.sortingLayerID;
                    renderer.sharedMaterial = reference.sharedMaterial;
                    baseOrder = reference.sortingOrder;
                }
                renderer.sortingOrder = baseOrder + orderOffset;
                renderer.color = new Color(look.Brightness, look.Brightness, look.Brightness, 1f);
                //레이어 프리팹: 압축 패턴 그림도 캐릭터와 같은 장치로 따로 그릴 레이어를 띄운다 (2026/12/02 킷 레이어 프리팹 · 프로그래머 확인 전)
                go.AddComponent<InGame.Component.SpriteLayerFollower>().Init();

                var anchor = new Vector2(spaceCenter.x, spaceCenter.y + look.OffsetY);
                var view = GetViewRect();
                Vector2 spriteSize = frames[0] != null ? (Vector2)frames[0].bounds.size : Vector2.one;
                float scale = view.height * look.ViewHeight / Mathf.Max(0.01f, spriteSize.y);
                float halfWidth = spriteSize.x * scale * 0.5f;
                //화면 밖에서 시작해 화면 밖에서 끝난다. 카메라가 기준점에서 비켜 있어도 보이는 곳에서 시작하지 않게 그만큼 더 간다
                float halfTravel = view.width * 0.5f + Mathf.Abs(view.center.x - anchor.x) + halfWidth;
                float from = anchor.x - direction * halfTravel + direction * look.StartOffset;
                float to = anchor.x + direction * halfTravel + direction * look.EndOffset;
                go.transform.localScale = new Vector3(scale, scale, 1f);

                float begin = Time.time;
                duration = Mathf.Max(0.05f, duration);
                while (true)
                {
                    float t = Mathf.Clamp01((Time.time - begin) / duration);
                    //이동 커브(가속, 감속)를 따른다. 커브가 1을 넘었다 돌아오는 모양도 그대로 쓴다
                    go.transform.position = new Vector3(Mathf.LerpUnclamped(from, to, look.Progress(t)), anchor.y, 0f);
                    if (frames.Length > 1)
                        renderer.sprite = frames[Mathf.FloorToInt((Time.time - begin) * Mathf.Max(1f, fps)) % frames.Length];
                    if (t >= 1f) break;
                    await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken);
                }
            }
            finally
            {
                if (go != null) UnityEngine.Object.Destroy(go);
            }
        }
        #endregion

        #region Private
        //지금 카메라에 보이는 월드 영역(게임 평면 z = 0 기준). 게임 카메라는 원근이라 거리와 화각으로 잰다. 카메라가 없으면 결투장 크기 기본값
        private static Rect GetViewRect()
        {
            var camera = Camera.main;
            if (camera == null) return BossHiResFallbackView;
            Vector3 position = camera.transform.position;
            float height;
            if (camera.orthographic) height = camera.orthographicSize * 2f;
            else
            {
                float distance = Mathf.Max(0.1f, Mathf.Abs(position.z));
                height = 2f * distance * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            }
            float width = height * camera.aspect;
            return new Rect(position.x - width * 0.5f, position.y - height * 0.5f, width, height);
        }
        #endregion
    }
}
