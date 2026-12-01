using UnityEngine;
using System;

namespace InGame.Context
{
    public class InputContext
    {
        #region Move
        public Vector2 MoveDirection { get; private set; }
        public event Action<Vector2> OnMove;
        public void NotifyMove(Vector2 moveDirection)
        {
            MoveDirection = moveDirection;
            OnMove?.Invoke(moveDirection);
        }
        #endregion

        #region Jump
        public event Action OnJump;
        public void NotifyJump() => OnJump?.Invoke();
        #endregion

        #region Dash
        public event Action OnDash;
        public void NotifyDash() => OnDash?.Invoke();
        #endregion

        #region Attack
        //누른 공격 버튼 번호. 커맨드 문자열은 이 번호를 순서대로 이어붙여서 만든다
        public event Action<int> OnAttack;
        public void NotifyAttack(int attackButton) => OnAttack?.Invoke(attackButton);
        #endregion

        #region Counter
        public event Action OnCounter;
        public void NotifyCounter() => OnCounter?.Invoke();
        #endregion

        #region Ultimate
        //궁극기 버튼. 게이지가 찼는지는 받는 쪽(PlayerUltimate)이 본다
        public event Action OnUltimate;
        public void NotifyUltimate() => OnUltimate?.Invoke();
        #endregion
    }
}