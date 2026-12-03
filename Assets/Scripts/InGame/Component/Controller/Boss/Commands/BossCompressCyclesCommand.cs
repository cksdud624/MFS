using System.Threading;
using Common;
using Cysharp.Threading.Tasks;
using InGame.Battle.Feel;
using InGame.Battle.Hazard;
using InGame.Fx;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Component.Controller.Boss.Commands
{
    /// <summary>
    /// P2-02 천장 · 바닥 압축과 데미지 기둥 ("CompressCycles"). 앞 줄의 Squeeze Both가 압축을 시작한 뒤 결투자가 맵 구석으로 간다.
    ///  · 한 사이클 = 다음 마디 0박부터 2 · 4 · 6 · 8 · 10박에 데미지 기둥 5회 (위 · 아래 무작위, 결투자 쪽 끝에서 반대쪽으로). 발사 SpecCompressLeadBeats 전부터 지나갈 줄이 깜빡인다
    ///  · 사이클을 SpecCompressCycles(3)번, 사이클마다 왼쪽 · 오른쪽을 바꾼다. 옮겨 갈 때는 플레이어를 가로질러 지나간다 (그동안 무적, 맞히지 않는다)
    ///  · 옮겨 갈 때 고화질 그림(BossHiResSweep)이 압축 공간을 가로지르고, 그동안 몸은 숨긴 채 도착 구석에 옮겨 둔다. 그림이 빠져나가면 다음 박에 몸이 다시 나타난다.
    ///    어느 사이클에 근경, 원경을 쓸지와 위치, 속도는 설정 에셋(BossCompressSweepSettings)이 정한다. 그림이 없으면 몸을 키우거나 줄이며 날아간다(원근: 원경은 작고 어둡게, 근경은 크게)
    ///  · 일방적으로 피하는 패턴이라 패턴 내내 결투자를 때릴 수 없고, 지형에 걸려 갇히지 않게 몸을 키네마틱으로 바꿔 지형을 통과한다
    /// 앞에 Sync 4와 Squeeze Both(유지 박은 사이클을 다 덮게)를 둔다. Param 없음
    /// </summary>
    public class BossCompressCyclesCommand : BossCommand
    {
        #region Public
        public override async UniTask Run(ControllerBossAI boss, CancellationToken cancellationToken)
        {
            var context = boss.Context;
            var arena = boss.Arena;
            var target = boss.Target;
            if (arena.width <= 4f || target == null) return;
            var renderers = boss.GetComponentsInChildren<SpriteRenderer>();
            var scales = new Vector3[renderers.Length];
            var orders = new int[renderers.Length];
            var colors = new Color[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            {
                scales[i] = renderers[i].transform.localScale;
                orders[i] = renderers[i].sortingOrder;
                colors[i] = renderers[i].color;
            }
            float side = boss.transform.position.x >= arena.center.x ? 1f : -1f;
            boss.StopMove();
            context.BeginScriptedMotion(0f);
            //구석으로, 플레이어를 가로질러 날 때 지형(계단, 기둥, 솟은 바닥)에 걸려 갇히지 않게 이 패턴 동안은 몸이 지형을 통과한다
            var body = boss.GetComponent<Rigidbody2D>();
            var bodyType = body != null ? body.bodyType : RigidbodyType2D.Dynamic;
            if (body != null) body.bodyType = RigidbodyType2D.Kinematic;
            //일방적으로 피하는 패턴이라 패턴 내내 결투자를 때릴 수 없다 (공격하는 모습만 보인다)
            context.SetInvincible(true);
            //고화질 그림이 지나가는 동안 숨겨 둔 몸 그림이 원래 켜져 있었는지. 끝나면 되돌린다
            bool[] hiddenRenderers = null;
            try
            {
                for (int cycle = 0; cycle < SpecCompressCycles; cycle++)
                {
                    var corner = Corner(boss, side);
                    //플레이 중 인스펙터에서 고친 값이 다음 사이클부터 바로 보이게 사이클마다 다시 읽는다
                    var settings = BossCompressSweepSettings.Current;
                    bool front = settings.KindAt(cycle) == BossCompressSweepSettings.Kind.Front;
                    string sweepFolder = front ? SpecCompressFrontImagePath : SpecCompressBackImagePath;
                    var look = front ? settings.Front : settings.Back;
                    //그림 설정에 화면 연출(그림 + 규칙)을 정해 두었으면 고화질 그림 대신 화면 연출로 간다. 없거나 못 읽으면 고화질 그림을 그대로 쓴다
                    var cut = await LoadCut(look);
                    var sweepFrames = cut != null ? System.Array.Empty<Sprite>() : await BossHiResSweep.LoadFrames(Global.Instance.AssetManager, sweepFolder);
                    if (cut != null || sweepFrames.Length > 0)
                    {
                        //그림이 지나가는 동안 몸은 숨기고 맵 안의 도착 구석으로 바로 옮겨 둔다. 맵 밖으로 날려 보내면 지형에 갇힐 수 있다
                        hiddenRenderers = HideRenderers(renderers);
                        Teleport(boss, corner);
                        float travel = Mathf.Max(SpecCompressMinTravelBeats, look.TravelBeats) * BeatSeconds;
                        //그림이 길게 지나가도 좁힌 맵이 먼저 풀리지 않게 유지를 늘린다.
                        //화면 연출은 운반체가 화면에 들어온 뒤부터 재생하므로 재생 길이만큼 더 늘린다
                        float cutDuration = cut?.Duration ?? 0f;
                        boss.Battle.ExtendSqueezeHold(Time.time + travel + cutDuration + SpecCompressHoldMarginBeats * BeatSeconds, BossAirMotion.Beats(BossSqueezeLeadBeats));
                        try
                        {
                            if (cut != null) await BossScreenCutSweep.Play(cut.Rule, cut.Art, boss.Battle.SpriteLayers, GetSpaceCenter(boss), side, look, travel, cancellationToken);
                            else
                                await BossHiResSweep.Play(sweepFrames, GetSpaceCenter(boss), side, look, renderers.Length > 0 ? renderers[0] : null, boss.Battle.SpriteLayers,
                                    front ? SpecCompressSortOffset : -SpecCompressSortOffset, settings.Fps, travel, cancellationToken);
                        }
                        finally
                        {
                            if (cut != null) cut.Release(Global.Instance.AssetManager);
                            else BossHiResSweep.ReleaseFrames(Global.Instance.AssetManager, sweepFolder);
                        }
                        //그림이 화면 밖으로 다 나간 뒤 다음 박에 맞춰 도트 결투자가 들어온다. 박 중간에 끝나도 리듬이 어긋나지 않게 한다
                        float enterAt = boss.Battle.Beat.TimeOf(System.Math.Ceiling(boss.Battle.Beat.Now - 1e-6));
                        while (Time.time < enterAt) await UniTask.WaitForFixedUpdate(cancellationToken);
                        ShowRenderers(renderers, hiddenRenderers);
                        hiddenRenderers = null;
                        boss.Battle.RequestRing((Vector2)boss.transform.position + context.ColliderOffset, StageColorCounter, 4f, 30f, 0.3f, 3f);
                    }
                    else if (cycle == 0)
                    {
                        await Fly(boss, corner, SpecCompressFirstMoveBeats * BeatSeconds, null, cancellationToken);
                    }
                    else
                    {
                        //그림이 없으면 몸을 키우거나 줄이며 플레이어를 가로질러 반대쪽 구석으로 간다 (원근: 원경은 뒤로 작게, 근경은 앞으로 크게)
                        float peak = front ? SpecCompressFrontScale : SpecCompressBackScale;
                        int order = front ? SpecCompressSortOffset : -SpecCompressSortOffset;
                        float dim = front ? 1f : 0.55f;
                        await Fly(boss, corner, SpecCompressTravelBeats * BeatSeconds, t =>
                        {
                            float k = Mathf.Sin(Mathf.Clamp01(t) * Mathf.PI);
                            for (int i = 0; i < renderers.Length; i++)
                            {
                                if (renderers[i] == null) continue;
                                renderers[i].transform.localScale = scales[i] * Mathf.Lerp(1f, peak, k);
                                renderers[i].sortingOrder = orders[i] + (k > 0.05f ? order : 0);
                                var c = colors[i];
                                renderers[i].color = new Color(c.r * Mathf.Lerp(1f, dim, k), c.g * Mathf.Lerp(1f, dim, k), c.b * Mathf.Lerp(1f, dim, k), c.a);
                            }
                        }, cancellationToken);
                        Restore(renderers, scales, orders, colors);
                    }
                    boss.FaceTarget();

                    //사이클: 다음 마디 0박부터 2 · 4 · 6 · 8 · 10박
                    double origin = System.Math.Ceiling(boss.Battle.Beat.Now / 4.0 - 1e-6) * 4.0;
                    //그림 때문에 사이클이 밀려도 이 사이클의 마지막 기둥까지는 맵이 좁혀져 있게 한다
                    boss.Battle.ExtendSqueezeHold(boss.Battle.Beat.TimeOf(origin + SpecCompressShots * 2 + 1), BossAirMotion.Beats(BossSqueezeLeadBeats));
                    for (int shot = 1; shot <= SpecCompressShots; shot++)
                    {
                        float arm = boss.Battle.Beat.TimeOf(origin + shot * 2);
                        float spawn = arm - SpecCompressLeadBeats * BeatSeconds;
                        while (Time.time < spawn)
                        {
                            Hover(boss, corner);
                            await UniTask.WaitForFixedUpdate(cancellationToken);
                        }
                        Shoot(boss, side, arm);
                    }
                    float last = boss.Battle.Beat.TimeOf(origin + SpecCompressShots * 2);
                    while (Time.time < last)
                    {
                        Hover(boss, corner);
                        await UniTask.WaitForFixedUpdate(cancellationToken);
                    }
                    side = -side;
                }
            }
            finally
            {
                if (hiddenRenderers != null) ShowRenderers(renderers, hiddenRenderers);
                Restore(renderers, scales, orders, colors);
                if (!cancellationToken.IsCancellationRequested) context.SetInvincible(false);
                //떠 있던 자리 바로 아래 압축 바닥 위에 내려놓고 몸을 되돌린다. 천장 덩어리와 겹친 채 물리가 켜지면 끼인다
                if (boss != null && boss.Arena.width > 4f)
                {
                    CompressedSpace(boss, boss.transform.position.x, out float landFloor, out _);
                    Teleport(boss, new Vector2(boss.transform.position.x, landFloor + SpecCompressLandLift));
                }
                if (body != null) body.bodyType = bodyType;
                context.EndScriptedMotion();
            }
        }
        #endregion

        #region Protected
        protected override bool Parse(BossParamReader reader) => true;
        #endregion

        #region Private
        //그쪽 구석 (압축된 바닥 위 떠 있는 자리)
        //그림 설정의 화면 연출(그림 + 규칙)을 읽는다. 정하지 않았거나 하나라도 못 읽으면 읽은 것을 놓고 null이라서 고화질 그림으로 간다
        private static async UniTask<ScreenCutPlayer.Loaded> LoadCut(BossCompressSweepSettings.Image look)
        {
            if (!look.UsesCut) return null;

            var cut = await ScreenCutPlayer.Load(Global.Instance.AssetManager, look.CutArt, look.CutRule);
            if (cut.IsValid) return cut;

            cut.Release(Global.Instance.AssetManager);
            return null;
        }

        private static Vector2 Corner(ControllerBossAI boss, float side)
        {
            var arena = boss.Arena;
            float x = side > 0f ? arena.xMax - BossPerchEdgeMargin : arena.xMin + BossPerchEdgeMargin;
            //압축된 바닥 위 (압축이 다 된 높이 기준)
            CompressedSpace(boss, x, out float floor, out _);
            return new Vector2(x, floor + SpecCompressHover);
        }

        private static void Hover(ControllerBossAI boss, Vector2 at)
        {
            Vector2 position = boss.transform.position;
            boss.Context.SetScriptedVelocity(Vector2.ClampMagnitude((at - position) * 4f, BossAirMaxSpeedX));
        }

        //정한 시간에 그 자리로 날아간다 (progress: 0 ~ 1)
        private static async UniTask Fly(ControllerBossAI boss, Vector2 to, float duration, System.Action<float> progress, CancellationToken cancellationToken)
        {
            Vector2 from = boss.transform.position;
            float begin = Time.time;
            duration = Mathf.Max(0.05f, duration);
            while (Time.time < begin + duration)
            {
                float t = (Time.time + Time.fixedDeltaTime - begin) / duration;
                float eased = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
                var next = Vector2.Lerp(from, to, eased);
                boss.Context.SetScriptedVelocity((next - (Vector2)boss.transform.position) / Time.fixedDeltaTime);
                progress?.Invoke(t);
                await UniTask.WaitForFixedUpdate(cancellationToken);
            }
            boss.Context.SetScriptedVelocity(Vector2.zero);
            progress?.Invoke(1f);
        }

        //몸 그림을 숨기고 원래 켜져 있었는지를 돌려준다
        private static bool[] HideRenderers(SpriteRenderer[] renderers)
        {
            var shown = new bool[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null) continue;
                shown[i] = renderers[i].enabled;
                renderers[i].enabled = false;
            }
            return shown;
        }

        private static void ShowRenderers(SpriteRenderer[] renderers, bool[] shown)
        {
            for (int i = 0; i < renderers.Length && i < shown.Length; i++)
                if (renderers[i] != null) renderers[i].enabled = shown[i];
        }

        //그 자리로 바로 옮긴다. 패턴 동안 몸이 키네마틱이라 물리 위치와 Transform을 같이 옮긴다
        private static void Teleport(ControllerBossAI boss, Vector2 to)
        {
            boss.Context.SetScriptedVelocity(Vector2.zero);
            var body = boss.GetComponent<Rigidbody2D>();
            if (body != null) body.position = to;
            boss.transform.position = to;
        }

        //고화질 그림 경로의 기준점: 압축 공간 가운데 (결투장 가운데 x, 압축 바닥과 천장 사이 y)
        private static Vector2 GetSpaceCenter(ControllerBossAI boss)
        {
            var arena = boss.Arena;
            float x = arena.width > 4f ? arena.center.x : boss.transform.position.x;
            CompressedSpace(boss, x, out float floor, out float ceiling);
            return new Vector2(x, (floor + ceiling) * 0.5f);
        }

        private static void Restore(SpriteRenderer[] renderers, Vector3[] scales, int[] orders, Color[] colors)
        {
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] == null) continue;
                renderers[i].transform.localScale = scales[i];
                renderers[i].sortingOrder = orders[i];
                renderers[i].color = colors[i];
            }
        }

        //데미지 기둥 한 번: 결투자 쪽 끝에서 반대쪽으로 (위 · 아래 무작위). 지나갈 줄을 발사 전까지 깜빡인다
        private static void Shoot(ControllerBossAI boss, float side, float armTime)
        {
            var arena = boss.Arena;
            var target = boss.Target;
            bool top = Random.value < 0.5f;
            //압축이 다 된 공간 안에서만 (또또또 추가: 기둥이 압축된 천장 · 바닥에 겹쳐 묻히면 피하기 쉬워진다)
            float x = target.position.x;
            CompressedSpace(boss, x, out float floorY, out float ceilingY);
            float topLength = ceilingY - (floorY + BossSweepCeilingGap);
            if (top && topLength < 0.5f) top = false;
            float height = top ? topLength : BossSweepFloorHeight;
            float centerY = top ? ceilingY - height * 0.5f : floorY + height * 0.5f;
            float startX = side > 0f ? arena.xMax - BossSweepWidth * 0.5f : arena.xMin + BossSweepWidth * 0.5f;
            BossWallHazard.Spawn(boss.GameContext, boss.Context, new Vector2(startX, centerY), new Vector2(BossSweepWidth, height), -side * BossSweepSpeed, armTime, arena, false, BossSweepPower);
            BossAreaWarning.SpawnFixed(new Vector2(arena.center.x, centerY), new Vector2(arena.width, height), armTime, top ? StageColorCounter : StageColorJump);
            boss.Battle.PlaySound(BattleSynth.DrumTom, 0.5f, top ? 1.3f : 0.9f);
        }

        //압축이 다 됐을 때의 바닥 윗면 · 천장 아랫면 (Squeeze Both: 바닥이 BossSqueezeBothFloor 오르고, 천장은 그 위 BossSqueezeCeilingRoom만 남기고 내려온다)
        private static void CompressedSpace(ControllerBossAI boss, float x, out float floor, out float ceiling)
        {
            //실제로 좁혀진 공간(Squeeze가 만든 바닥과 천장 덩어리)을 그대로 쓴다. 플레이어 발밑을 위에서부터 다시 찾으면,
            //플레이어가 높은 발판이나 계단 밑에 있을 때 그 윗면을 바닥으로 잡아 기둥이 좁혀진 공간 밖(위)에서 나온다
            if (boss.Battle.IsSqueezed && boss.Battle.SqueezedCeilingBottom > boss.Battle.SqueezedFloorTop)
            {
                floor = boss.Battle.SqueezedFloorTop;
                ceiling = boss.Battle.SqueezedCeilingBottom;
                return;
            }
            var arena = boss.Arena;
            //박힌 낙하 기둥은 지나친다. 기둥 윗면을 바닥으로 잡으면 압축 공간이 공중에 생긴다
            float baseFloor = BossBeatKit.FindSolidGround(boss, x, arena.yMax - 0.5f, true);
            float baseCeiling = BossAirMotion.GetCeiling(boss, baseFloor);
            floor = baseFloor + BossSqueezeBothFloor;
            ceiling = Mathf.Min(baseCeiling, floor + BossSqueezeCeilingRoom);
        }
        #endregion

        #region Editor
#if UNITY_EDITOR
        /// <summary>
        /// 작업 오버레이의 압축 그림 창이 쓰는 미리보기: 패턴 없이 그 그림만 지금 설정으로 한 번 지나가게 한다. 결투자가 없으면 false.
        /// 그림은 Addressables로 읽어서 한 박자 늦게 나올 수 있다. 그림이 없으면 아무것도 지나가지 않는다
        /// </summary>
        public static bool PreviewSweep(bool front, float direction)
        {
            var boss = UnityEngine.Object.FindAnyObjectByType<ControllerBossAI>();
            if (boss == null) return false;
            PlayPreviewSweep(boss, front, direction).Forget();
            return true;
        }

        private static async UniTaskVoid PlayPreviewSweep(ControllerBossAI boss, bool front, float direction)
        {
            var assets = Global.Instance.AssetManager;
            //패턴과 같이 화면 연출로 정해 두었으면 그것으로 보여준다
            var cutLook = front ? BossCompressSweepSettings.Current.Front : BossCompressSweepSettings.Current.Back;
            var cut = await LoadCut(cutLook);
            if (cut != null)
            {
                try
                {
                    if (boss != null)
                        await BossScreenCutSweep.Play(cut.Rule, cut.Art, boss.Battle.SpriteLayers, GetSpaceCenter(boss), direction, cutLook,
                            Mathf.Max(SpecCompressMinTravelBeats, cutLook.TravelBeats) * BeatSeconds, boss.GetCancellationTokenOnDestroy());
                }
                finally
                {
                    cut.Release(assets);
                }
                return;
            }
            string folder = front ? SpecCompressFrontImagePath : SpecCompressBackImagePath;
            var frames = await BossHiResSweep.LoadFrames(assets, folder);
            try
            {
                if (frames.Length == 0 || boss == null) return;
                var settings = BossCompressSweepSettings.Current;
                var look = front ? settings.Front : settings.Back;
                var renderers = boss.GetComponentsInChildren<SpriteRenderer>();
                await BossHiResSweep.Play(frames, GetSpaceCenter(boss), direction, look, renderers.Length > 0 ? renderers[0] : null, boss.Battle.SpriteLayers, front ? SpecCompressSortOffset : -SpecCompressSortOffset,
                    settings.Fps, Mathf.Max(SpecCompressMinTravelBeats, look.TravelBeats) * BeatSeconds, boss.GetCancellationTokenOnDestroy());
            }
            finally
            {
                BossHiResSweep.ReleaseFrames(assets, folder);
            }
        }
#endif
        #endregion
    }
}
