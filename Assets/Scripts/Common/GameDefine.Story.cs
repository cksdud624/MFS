using UnityEngine;

namespace Common
{
    //타이틀, 로딩, 대화, 이야기, 맵의 값
    public static partial class GameDefine
    {
        #region Title
        //타이틀 화면 프리팹. AssetPathUI 아래에 있다. 에디터 메뉴 UI > Build Title View가 만든다
        public const string UITitleView = "TitleView";
        #endregion

        #region Loading
        //씬을 넘어갈 때 화면을 덮는 로딩 화면 프리팹. AssetPathUI 아래에 있다. 에디터 메뉴 UI > Build Loading View가 만든다
        public const string UILoadingView = "LoadingView";
        //로딩 화면은 씬이 준비되는 동안 그 씬의 UI를 모두 덮어야 하므로 가장 위에 둔다
        public const int SortingOrderLoading = 200;
        //새 씬이 준비를 마친 뒤 로딩 화면이 걷히는 시간(초)
        public const float LoadingFadeDuration = 0.3f;
        //로딩 글 끝의 점이 하나씩 늘어나는 간격(초). 멈춘 것이 아니라 불러오는 중임을 알린다
        public const float LoadingDotInterval = 0.3f;
        #endregion

        #region Dialogue
        //말풍선 프리팹. AssetPathUI 아래에 있다. 에디터 메뉴 UI > Build Dialogue View가 만든다
        public const string UIDialogueView = "DialogueView";
        //대사가 한 글자씩 나오는 간격(초)
        public const float DialogueCharInterval = 0.03f;
        //이 거리(좌우) 안에서 Interact를 누르면 NPC에게 말을 건다
        public const float InteractDistance = 1.5f;
        //이 거리(좌우) 안에 들어오면 일반 대화를 할 수 있는 NPC 위에 대화 아이콘을 띄운다.
        //말을 걸 수 있는 거리보다 조금만 넓게 둔다. 바로 앞까지 다가갔을 때 뜨고, 뜬 뒤 한 걸음이면 말을 걸 수 있다
        public const float TalkMarkerDistance = 2.5f;
        #endregion

        #region Story
        //플레이어 캐릭터의 Object 번호. 플레이어는 하나뿐이라 Actor 표에 두지 않고 표에는 Player로만 적는다
        //테이블로 차후 관리해야하는 부분
        public const long PlayerObjectId = 1001;
        //말풍선에 띄우는 플레이어 이름. 다른 대상의 이름은 Actor 표의 Name 칸에 적는다
        //테이블로 차후 관리해야하는 부분
        public const string PlayerDisplayName = "플레이어";
        //시나리오와 퀘스트 명령의 분류. 대상은 Spawn으로 월드에 들어와서 Despawn이나 Clear로 나가고, 그 사이의 줄은 월드에 있는 대상에만 쓸 수 있다
        public enum StoryStepKind
        {
            //대상을 월드에 세운다 (Spawn)
            Start,
            //월드에 있는 대상을 다루거나 대상 없이 연출한다
            Content,
            //대상을 월드에서 없앤다 (Despawn)
            End,
            //플레이어가 해내야 넘어가는 퀘스트 목표 (Interact, Reach, Clear)
            Goal,
        }
        //대상의 종류. 플레이어는 표에 Player로 적고, 나머지는 Actor 표의 Type 칸에 적는다
        public enum StoryActorType
        {
            //대상이 없는 줄 (Wait, Reach 등)
            None,
            Player,
            //컨트롤러가 없어서 Move로 움직이지 않으면 제자리에 서 있다. 중립이라 싸움에 끼지 않는다
            Npc,
            //AI가 붙는다. Clear가 기다리는 대상이다
            Enemy,
        }
        //시나리오와 퀘스트 번호는 챕터 × 이 값 + 순번이다 (1장 2번 → 102). 한 챕터에 99개까지 둔다
        public const long StoryChapterRange = 100;
        //시나리오와 퀘스트 줄의 Id는 번호 × 이 값 + 줄 번호다 (102 → 102010, 102020, ...).
        //10 단위로 띄워 적어서 줄을 끼울 때 뒤 번호를 밀지 않고 사이 번호(102015)를 쓴다
        public const long StoryLineIdRange = 1000;
        //Actor 표의 번호는 챕터 × 이 값 + 순번이다 (1장 1번 → 10001). 한 챕터에 9999명까지 둔다.
        //다섯 자리라서 시나리오/퀘스트 번호(101), Object 번호(1001), 대화 번호(1001)와 눈으로 구분된다
        public const long StoryActorChapterRange = 10000;
        //화면에 띄우는 아이콘의 종류. 퀘스트와 시나리오는 지금 목표가 가리키는 곳에 뜨고 멀리서도 보인다
        public enum StoryMarkerKind
        {
            //퀘스트 목표 (말을 걸 Npc, 가야 할 곳, 쓰러뜨릴 적)
            Quest,
            //퀘스트 목표인데, 채우면 바로 시나리오(연출)가 이어진다
            Scenario,
            //일반 대화를 할 수 있는 Npc. 가까이 가야 보인다
            Talk,
        }
        //Reach 목표의 목적지는 발밑 기준이라, 아이콘은 이만큼 위(캐릭터 머리 높이)에 띄운다
        public const float GoalPointMarkerHeight = 2.5f;
        //Move가 도착했다고 보는 거리. 시간을 정해 빠르게 걸으면 한 물리 스텝에 이보다 멀리 가므로, 목표를 지나친 것도 도착으로 본다
        public const float ScenarioArriveDistance = 0.1f;
        #endregion

        #region World
        //메인 씬에서 시작할 맵. 맵 이동이 생기면 씬 파라미터나 진행 저장으로 넘긴다
        //테이블로 차후 관리해야하는 부분
        public const long StartMapId = 1;
        //Main 씬에 들어오면 플레이어가 서는 Zone과 자리 (Zone 로컬 좌표). 지금은 이 Zone이 그대로 보스 스테이지가 되어서,
        //보스(BossBattleBossPosition, Zone 가운데)의 첫 공격이 바로 닿지 않게 왼쪽으로 떨어진 자리에 선다
        //테이블로 차후 관리해야하는 부분
        public const long PlayerStartZoneId = 1002;
        public static readonly Vector2 PlayerStartPosition = new(45.6f, 5.95f);
        //Zone 번호는 맵 × 이 값 + 순번이다 (1번 맵 1번 Zone → 1001). 한 맵에 999칸까지 둔다
        public const long ZoneMapRange = 1000;
        //Zone 컬링 거리. 플레이어가 있는 Zone에서 상하좌우와 대각선으로 이 칸 수 이상 떨어진 Zone은 내린다.
        //2면 자기 Zone과 둘레 8칸(3×3)만 올라와 있다. 경계를 넘는 순간 넘어간 쪽의 이웃이 이미 올라와 있어서 빈 곳이 보이지 않는다
        public const int ZoneCullDistance = 2;
        //옆에 Zone이 없는 쪽에 세우는 보이지 않는 벽의 두께. 빠르게 움직이는 대시가 한 물리 스텝에 뚫고 지나가지 않을 만큼 두껍게 둔다
        public const float ZoneWallThickness = 4f;
        //보스가 서 있는 Zone에 플레이어가 경계에서 이만큼 안쪽으로 들어와야 보스전이 시작된다.
        //경계에 걸친 채 Zone을 잠그면 막는 벽이 몸 위에 선다
        public const float BossArenaEnterMargin = 3f;
        //결투장 범위(BattleArenaBounds)가 있을 때: 끝 벽 안쪽으로 이만큼(칸) 들어와야 보스전이 시작된다 (닫히는 벽이 몸 위에 서지 않게)
        public const float BattleArenaEnterMargin = 1.5f;
        #endregion
    }
}
