using UnityEngine;

namespace InGame.Context
{
    /// <summary>
    /// 전투에 나와 있는 오브젝트 하나 (BattleContext.Fighters). 상태와 몸의 Transform, 등록할 때 매긴 번호를 같이 든다
    /// </summary>
    public readonly struct BattleFighter
    {
        public readonly ObjectContext Context;
        public readonly Transform Transform;
        //BattleContext가 등록할 때 매긴 번호 (1부터). 연출 재생기가 따라갈 대상을 이 번호로 가리킨다
        public readonly int Id;

        public BattleFighter(ObjectContext context, Transform transform, int id)
        {
            Context = context;
            Transform = transform;
            Id = id;
        }
    }
}
