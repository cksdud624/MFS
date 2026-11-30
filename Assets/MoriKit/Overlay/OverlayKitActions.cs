#if UNITY_EDITOR
using System;
using InGame.Component;
using InGame.Component.Controller;
using InGame.Object;
using UnityEngine;
using static Common.GameDefine;
using RealFx = Mori.Client.RealFx;

namespace Mori.Overlay
{
    /// <summary>
    /// 킷 작업실 단추를 실제 게임에 잇는다 (2026/11/30, 정리 1단계). 킷 어셈블리는 메인을 볼 수 없어서 오버레이가 대신 한다.
    ///  · 자리 바꾸기: 실제 플레이어 ↔ 결투자 자리를 맞바꾸고 서로 마주 보게
    ///  · 결투자 멈춤: 결투자 컨트롤러(ControllerBase.Suspend — 시나리오가 쓰는 것과 같은 멈춤)로 패턴을 내려놓고 서 있게. 풀면 Resume
    /// 메인은 이 파일을 모른다(킷 → 메인만)
    /// </summary>
    public static class OverlayKitActions
    {
        private static ControllerBase _frozen;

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

        private static bool IsFrozen() => _frozen != null;

        private static void SetFrozen(bool on)
        {
            if (on)
            {
                if (_frozen != null) return;
                FindPair(out _, out var boss);
                var controller = boss != null ? boss.GetComponent<ControllerBase>() : null;
                if (controller == null) return;
                controller.Suspend();
                _frozen = controller;
            }
            else
            {
                if (_frozen != null)
                {
                    try { _frozen.Resume(); }
                    catch (Exception e) { Debug.LogException(e); }
                }
                _frozen = null;
            }
        }

        private static void Swap()
        {
            FindPair(out var player, out var boss);
            if (player == null || boss == null) return;
            //순간 미리보기가 캐릭터를 밀어 둔 상태면 먼저 원래 자리로
            OverlayMoment.Shutdown();
            Vector2 playerAt = player.transform.position;
            Vector2 bossAt = boss.transform.position;
            Put(player, bossAt, bossAt.x >= playerAt.x ? Direction.Left : Direction.Right);
            Put(boss, playerAt, playerAt.x >= bossAt.x ? Direction.Left : Direction.Right);
        }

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

        private static void FindPair(out ObjectBase player, out ObjectBase boss)
        {
            player = null;
            boss = null;
            foreach (var bridge in KitFxBridge.All)
            {
                if (bridge == null || bridge.Context == null) continue;
                if (bridge.Context.Team == Team.Player) player = bridge.GetComponent<ObjectBase>();
                else if (bridge.Context.IsBoss) boss = bridge.GetComponent<ObjectBase>();
            }
        }
    }
}
#endif
