#if UNITY_EDITOR
using System;
using InGame.Component.Controller;
using InGame.Object;
using Kit.Tool;
using UnityEngine;
using static Common.GameDefine;

namespace Kit.Overlay
{
    /// <summary>
    /// 킷 작업실 단추를 실제 게임에 잇는다 (2026/11/30). 작업실(Kit.Tool)은 메인 전투를 직접 다루지 않고 오버레이가 대신 한다.
    ///  · 자리 바꾸기: 실제 플레이어 ↔ 결투자 자리를 맞바꾸고 서로 마주 보게
    ///  · 결투자 멈춤: 결투자 컨트롤러(ControllerBase.Suspend, 시나리오가 쓰는 것과 같은 멈춤)로 패턴을 내려놓고 서 있게. 풀면 Resume
    /// 메인은 이 파일을 모른다(킷 → 메인만)
    /// </summary>
    public static class OverlayKitActions
    {
        #region Fields
        //멈춰 둔 결투자 컨트롤러. 없으면 멈추지 않은 것이다
        private static ControllerBase _frozen;
        #endregion

        #region Public
        public static void Install()
        {
            RealFx.SwapSides = Swap;
            RealFx.FoeFrozen = IsFrozen;
            RealFx.SetFoeFrozen = SetFrozen;
        }

        public static void Uninstall()
        {
            SetFrozen(false);
            RealFx.SwapSides = null;
            RealFx.FoeFrozen = null;
            RealFx.SetFoeFrozen = null;
        }
        #endregion

        #region Event Handlers
        private static bool IsFrozen() => _frozen != null;

        private static void SetFrozen(bool on)
        {
            if (on)
            {
                if (_frozen != null) return;
                OverlayFighters.FindPairObjects(out _, out var boss);
                var controller = boss != null ? boss.GetComponent<ControllerBase>() : null;
                if (controller == null) return;
                controller.Suspend();
                _frozen = controller;
                return;
            }
            if (_frozen != null)
            {
                try { _frozen.Resume(); }
                catch (Exception e) { Debug.LogException(e); }
            }
            _frozen = null;
        }

        private static void Swap()
        {
            OverlayFighters.FindPairObjects(out var player, out var boss);
            if (player == null || boss == null) return;
            //순간 미리보기가 캐릭터를 밀어 둔 상태면 먼저 원래 자리로
            OverlayMoment.Shutdown();
            Vector2 playerAt = player.transform.position;
            Vector2 bossAt = boss.transform.position;
            Put(player, bossAt, bossAt.x >= playerAt.x ? Direction.Left : Direction.Right);
            Put(boss, playerAt, playerAt.x >= bossAt.x ? Direction.Left : Direction.Right);
        }
        #endregion

        #region Private
        private static void Put(ObjectBase who, Vector2 at, Direction direction)
        {
            var body = who.GetComponent<Rigidbody2D>();
            if (body != null)
            {
                body.position = at;
                body.linearVelocity = Vector2.zero;
            }
            var t = who.transform;
            t.position = new Vector3(at.x, at.y, t.position.z);
            who.Context.SetPosition(at);
            who.Context.SetDirection(direction);
        }
        #endregion
    }
}
#endif
