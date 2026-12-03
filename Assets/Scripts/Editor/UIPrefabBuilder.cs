using System;
using Common.UI;
using InGame.Battle.View;
using InGame.UI;
using Title.UI;
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using static Common.GameDefine;

/// <summary>
/// UI 프리팹을 코드로 조립해서 저장한다 (로딩 화면, 타이틀 화면, 말풍선, 화면 페이드, 목표와 대화 아이콘, 퀘스트 안내, 보스 체력바, 전투 화면 판).
/// 레이아웃을 바꿀 때는 프리팹을 손으로 고치지 않고 여기를 고친 뒤 메뉴를 다시 실행한다.
/// 저장 위치(AssetPathUI)가 Addressables에 폴더째 등록된 곳이라 따로 등록하지 않아도 주소로 로드된다
/// </summary>
public static class UIPrefabBuilder
{
    #region Fields
    //기준 해상도. 화면 크기가 달라도 이 비율로 늘이고 줄인다
    private static readonly Vector2 ReferenceResolution = new(1920f, 1080f);

    //말풍선은 말하는 캐릭터의 머리 위에 뜨고, 크기는 안의 글자에 맞춰 늘어난다. 아래 길이는 모두 캔버스 단위(기준 해상도의 픽셀)다.
    //바탕은 불투명해야 한다. 꼬리가 말풍선과 겹쳐 있어서 반투명이면 겹친 곳만 두 번 칠해져 진하게 보인다
    private static readonly Color BubbleColor = new(0.98f, 0.98f, 0.96f, 1f);
    //Unity에 들어 있는 둥근 모서리 스프라이트. 따로 에셋을 만들지 않고 쓴다
    private const string BubbleSpritePath = "UI/Skin/Background.psd";
    //스프라이트의 모서리가 작아서 두 배로 키워 쓴다 (값이 작을수록 모서리가 커진다)
    private const float BubbleCornerScale = 0.5f;
    private const int BubblePaddingX = 28;
    private const int BubblePaddingY = 16;
    private const float BubbleSpacing = 4f;
    //화면 끝에서 떨어져 있어야 하는 간격
    private const float BubbleScreenMargin = 24f;

    //꼬리는 정사각형을 45도 돌려서 말풍선 아랫변에 반쯤 걸쳐 둔다. 아래로 나온 반쪽이 삼각형으로 보인다
    private const float TailSize = 26f;
    //머리 위에서 말풍선 아랫변까지. 꼬리가 아래로 나온 길이(대각선의 절반)보다 조금 길게 둬서 꼬리 끝이 머리에 닿지 않게 한다
    private const float HeadGap = 30f;
    //꼬리가 말풍선 양 끝에서 떨어져 있어야 하는 간격. 둥근 모서리 밖으로 나가지 않게 한다
    private const float TailInset = 40f;

    private const float NameFontSize = 24f;
    private static readonly Color NameColor = new(0.72f, 0.4f, 0.08f);

    private const float LineFontSize = 32f;
    private static readonly Color LineColor = new(0.12f, 0.12f, 0.14f);
    //대사 한 줄의 최대 폭. 넘으면 줄을 바꾼다
    private const float LineMaxWidth = 560f;

    private const string NextHintText = "[F] 다음";
    private const float NextHintFontSize = 20f;
    private static readonly Color NextHintColor = new(0f, 0f, 0f, 0.45f);

    //목표와 대화 아이콘. 그림이 없어서 원형 바탕에 글자 하나를 올린 임시 아이콘이다. 그림이 생기면 CreateMarkerIcon만 바꾼다.
    //Unity에 들어 있는 원 스프라이트를 쓴다
    private const string MarkerSpritePath = "UI/Skin/Knob.psd";
    //어두운 테두리를 둘러서 밝은 배경 위에서도 아이콘이 묻히지 않게 한다
    private static readonly Color MarkerRimColor = new(0.1f, 0.1f, 0.12f, 1f);
    private const float MarkerRimWidth = 4f;
    //가리키는 곳(머리 위)에서 아이콘 아랫변까지
    private const float MarkerGap = 14f;
    private const float MarkerScreenMargin = 24f;
    //퀘스트 : 노란 바탕에 느낌표
    private const float QuestMarkerSize = 56f;
    private const string QuestMarkerGlyph = "!";
    private const float QuestMarkerGlyphSize = 40f;
    private static readonly Color QuestMarkerColor = new(1f, 0.8f, 0.15f);
    private static readonly Color QuestMarkerGlyphColor = new(0.2f, 0.12f, 0f);
    //시나리오 : 보라 바탕에 재생 표시. 채우면 연출이 이어지는 목표다
    private const float ScenarioMarkerSize = 56f;
    private const string ScenarioMarkerGlyph = "▶";
    private const float ScenarioMarkerGlyphSize = 26f;
    private static readonly Color ScenarioMarkerColor = new(0.55f, 0.4f, 0.95f);
    private static readonly Color ScenarioMarkerGlyphColor = Color.white;
    //대화 : 흰 바탕에 말줄임표. 가까이 가야 뜨는 가벼운 표시라 조금 작게 둔다
    private const float TalkMarkerSize = 44f;
    private const string TalkMarkerGlyph = "…";
    private const float TalkMarkerGlyphSize = 30f;
    private static readonly Color TalkMarkerColor = new(0.98f, 0.98f, 0.96f);
    private static readonly Color TalkMarkerGlyphColor = new(0.12f, 0.12f, 0.14f);

    //퀘스트 안내는 화면 왼쪽 위에 둔다. 폭은 고정이고, 글이 길면 그 안에서 줄을 바꾸며 아래로 늘어난다.
    //게임 화면을 가리는 자리라서 바탕을 반투명하게 둔다
    private const float QuestGuideWidth = 440f;
    private static readonly Vector2 QuestGuideMargin = new(40f, 40f);
    private static readonly Color QuestGuideColor = new(0f, 0f, 0f, 0.6f);
    private const int QuestGuidePaddingX = 22;
    private const int QuestGuidePaddingY = 16;
    private const float QuestGuideSpacing = 8f;
    private const float QuestTitleFontSize = 28f;
    private static readonly Color QuestTitleColor = new(1f, 0.85f, 0.4f);
    private const float QuestGoalFontSize = 26f;

    //보스 체력바는 화면 위쪽 가운데에 둔다. 이름과 페이즈 글이 한 줄에 있고 그 아래에 막대가 있다.
    //막대는 어두운 바탕(테두리) 안에 남은 Hp만큼 채워지는 색 막대를 조금 작게 넣는다
    private static readonly Vector2 BossViewSize = new(760f, 70f);
    private const float BossViewMargin = 36f;
    private const float BossNameFontSize = 30f;
    private const float BossPhaseFontSize = 22f;
    private static readonly Color BossPhaseColor = new(1f, 0.85f, 0.4f);
    private const float BossBarHeight = 24f;
    private const float BossBarRimWidth = 3f;
    private static readonly Color BossBarBackColor = new(0f, 0f, 0f, 0.75f);
    private static readonly Color BossBarFillColor = new(0.85f, 0.2f, 0.2f);
    //막대 아래에 보스가 지금 내는 패턴의 이름을 띄운다 (확인용). 막대에서 조금 띄우고 눈에 잘 띄게 크게 둔다
    private const float BossPatternGap = 10f;
    private const float BossPatternHeight = 48f;
    private const float BossPatternFontSize = 36f;
    private static readonly Color BossPatternColor = new(1f, 0.95f, 0.6f);

    //전투 화면 판. 길이는 모두 판의 기준 해상도(BattleStageReferenceResolution, 1600 × 900) 단위다.
    //둥근 칸은 Unity에 들어 있는 둥근 스프라이트를 늘려 쓴다. 이 스프라이트의 모서리 반지름이 배율 1에서 이 길이라서, 원하는 반지름으로 나눈 값을 배율로 준다
    private const string RoundedSpritePath = "UI/Skin/Background.psd";
    private const float RoundedSpriteCornerRadius = 5f;
    //글자 그림자. 폰트 머티리얼을 복사해 밑그림(underlay)을 켠 머티리얼을 폰트 옆에 둔다
    private const string KoreanFontShadowMaterialPath = "Assets/Art/Font/NanumGothic/NanumGothic-Regular SDF Shadow.mat";
    private static readonly Color StageShadowColor = new(0f, 0f, 0f, 0.95f);
    private const float StageShadowOffsetY = -0.6f;
    private const float StageShadowSoftness = 0.6f;
    //HUD의 판(HP 카드, 충전 칸): 어두운 반투명 바탕에 가는 밝은 테두리, 큰 둥근 모서리
    private static readonly Color StagePanelColor = new(10f / 255f, 12f / 255f, 18f / 255f, 0.78f);
    private static readonly Color StagePanelDeepColor = new(10f / 255f, 12f / 255f, 18f / 255f, 0.84f);
    private static readonly Color StageCardBorderColor = new(1f, 1f, 1f, 0.12f);
    private static readonly Color StageCooldownBorderColor = new(1f, 1f, 1f, 0.14f);
    private const float StagePanelRadius = 12f;
    private const float StagePanelBorderWidth = 1f;
    private static readonly Color StageTrackColor = new(1f, 1f, 1f, 0.10f);
    private static readonly Color StageCooldownTrackColor = new(1f, 1f, 1f, 0.12f);
    private static readonly Color StageGoldColor = new Color32(252, 213, 53, 255);
    private static readonly Color StageSoftTextColor = new Color32(213, 217, 224, 255);
    private static readonly Color StageRowNameColor = new Color32(242, 244, 248, 255);
    //왼쪽 위 HP 카드: 자리와 폭, 안쪽 여백, 글 줄 높이, 막대 높이와 위 간격
    private static readonly Vector2 StageHpCardPosition = new(18f, -18f);
    private const float StageHpCardWidth = 300f;
    private static readonly Vector2 StageCardPadding = new(14f, 10f);
    private const float StageHpRowHeight = 20f;
    private const float StageHpBarHeight = 12f;
    private const float StageHpBarGap = 6f;
    private const float StageHpLabelFontSize = 13f;
    private const float StageHpValueFontSize = 16f;
    //글자 사이 간격은 TMP 단위(글자 크기의 1/100)다. 예전 화면의 px 간격을 글자 크기로 나눠 옮겼다
    private const float StageHpLabelSpacing = 23f;
    //오른쪽 콤보: 화면 오른쪽 끝에서의 간격, 화면 위에서의 비율, 칸 크기, 숫자와 글의 크기
    private const float StageComboRight = 28f;
    private const float StageComboTopRatio = 0.22f;
    private static readonly Vector2 StageComboSize = new(160f, 100f);
    private const float StageComboNumberFontSize = 64f;
    private const float StageComboNumberHeight = 78f;
    private const float StageComboKeyFontSize = 13f;
    private const float StageComboKeySpacing = 46f;
    //오른쪽 아래 충전 칸: 자리, 폭, 안쪽 여백, 줄 높이와 줄 위아래 여백, 줄 안 좌우 여백, 위 글 줄과 게이지
    private static readonly Vector2 StageCooldownPosition = new(-18f, 64f);
    private const float StageCooldownWidth = 250f;
    private static readonly Vector2 StageCooldownPadding = new(12f, 8f);
    private const float StageCooldownRowHeight = 28f;
    private const float StageCooldownRowMargin = 3f;
    private const float StageCooldownRowInset = 4f;
    private const float StageCooldownRowRadius = 6f;
    private const float StageCooldownTopHeight = 18f;
    private const float StageCooldownTopSpacing = 8f;
    private const float StageCooldownBarGap = 4f;
    private const float StageCooldownBarHeight = 6f;
    private const float StageCooldownNameFontSize = 14f;
    private const float StageCooldownPipFontSize = 14f;
    private const float StageCooldownTimeFontSize = 12f;
    //가운데 큰 알림: 화면 위에서의 비율, 높이, 안쪽 여백, 위아래 줄 두께, 제목과 부제
    private const float StageBannerTopRatio = 0.3f;
    private const float StageBannerPadding = 18f;
    private const float StageBannerLineWidth = 2f;
    private const float StageBannerTitleFontSize = 54f;
    private const float StageBannerTitleHeight = 66f;
    private const float StageBannerSubGap = 4f;
    private const float StageBannerSubFontSize = 18f;
    private const float StageBannerSubHeight = 24f;
    //떠오르는 글자: 칸 크기와 글자 크기
    private static readonly Vector2 StagePopSize = new(160f, 32f);
    private const float StagePopFontSize = 24f;
    //박 맞추기 수치(F9): 화면 아래에서의 높이(큰 스킬 게이지 위), 여백, 최소 높이, 바탕과 글
    private const float StageReadoutBottom = 128f;
    private static readonly RectOffset StageReadoutPadding = new(12, 12, 4, 4);
    private const float StageReadoutMinHeight = 28f;
    private const float StageReadoutRadius = 6f;
    private const float StageReadoutFontSize = 14f;
    private static readonly Color StageReadoutBackColor = new(0.04f, 0.05f, 0.07f, 0.85f);
    private static readonly Color StageReadoutTextColor = new(0.93f, 0.95f, 0.98f);

    //타이틀 화면. 화면 전체를 덮는 바탕 위에 게임 이름을 두고 그 아래에 메뉴를 세로로 쌓는다.
    //타이틀 씬에는 캔버스가 이것 하나라서 순서를 따질 것이 없다
    private const int TitleSortingOrder = 0;
    private static readonly Color TitleBackgroundColor = new(0.05f, 0.06f, 0.09f, 1f);
    //게임 이름이 정해지기 전이라 임시로 둔 글이다
    private const string TitleText = "테스트";
    private const float TitleFontSize = 140f;
    private static readonly Color TitleColor = new(1f, 0.85f, 0.4f);
    //게임 이름이 놓이는 높이와 메뉴의 윗변이 놓이는 높이 (화면 아래가 0, 위가 1)
    private const float TitleAnchorY = 0.68f;
    private const float TitleMenuAnchorY = 0.44f;
    private const float TitleHeight = 200f;
    //메뉴는 바탕 없이 글자만 둔다. 글자가 놓인 칸 전체가 클릭을 받는다
    private static readonly Vector2 TitleButtonSize = new(420f, 76f);
    private const float TitleButtonSpacing = 12f;
    private const float TitleButtonFontSize = 44f;
    private const string TitleStartText = "시작";
    private const string TitleContinueText = "이어하기";
    private const string TitleQuitText = "종료";
    //고른 메뉴는 글자 색으로 알린다. 마우스를 올린 것과 키보드로 고른 것을 같은 색으로 둔다
    private static readonly Color TitleButtonColor = new(0.82f, 0.84f, 0.88f, 1f);
    private static readonly Color TitleButtonSelectedColor = new(1f, 0.85f, 0.4f, 1f);
    private static readonly Color TitleButtonPressedColor = new(0.8f, 0.62f, 0.2f, 1f);
    private static readonly Color TitleButtonDisabledColor = new(0.82f, 0.84f, 0.88f, 0.3f);

    //로딩 화면. 화면 전체를 불투명하게 덮고 오른쪽 아래에 글을 둔다.
    //타이틀과 같은 바탕색을 써서 타이틀에서 넘어갈 때 화면이 튀지 않게 한다
    private static readonly Color LoadingBackgroundColor = TitleBackgroundColor;
    private const string LoadingText = "로딩 중";
    //글 끝에 붙이는 점의 수. LoadingView가 하나씩 보였다가 숨긴다
    private const int LoadingDotCount = 3;
    private const float LoadingFontSize = 40f;
    private static readonly Color LoadingTextColor = new(0.82f, 0.84f, 0.88f, 1f);
    //화면 오른쪽 아래 끝에서 떨어진 간격과 글이 놓이는 칸의 크기
    private static readonly Vector2 LoadingTextMargin = new(70f, 56f);
    private static readonly Vector2 LoadingTextSize = new(400f, 60f);

    //페이드는 검은색으로 덮는다. 투명도는 ScreenFadeView가 바꾸므로 색만 정한다
    private static readonly Color FadeColor = Color.black;

    //TMP 기본 폰트에는 한글이 없으므로 나눔고딕(OFL)으로 만든 폰트 에셋을 쓴다.
    //Dynamic이라 쓰는 글자가 나올 때마다 아틀라스에 채우므로 대사가 바뀌어도 다시 만들지 않아도 된다
    private const string KoreanFontPath = "Assets/Art/Font/NanumGothic/NanumGothic-Regular.ttf";
    private const string KoreanFontAssetPath = "Assets/Art/Font/NanumGothic/NanumGothic-Regular SDF.asset";

    //지금 조립하는 프리팹이 들어가는 보이지 않는 씬. Build가 열고 닫는다
    private static Scene _buildScene;
    #endregion

    #region Public
    [MenuItem("UI/Build All UI")]
    public static void BuildAll()
    {
        BuildLoadingView();
        BuildTitleView();
        BuildDialogueView();
        BuildScreenFadeView();
        BuildMarkerView();
        BuildQuestView();
        BuildBossView();
        BuildBattleStageView();
    }

    [MenuItem("UI/Build Battle Stage View")]
    public static void BuildBattleStageView()
    {
        if (TryGetFontAsset(out var fontAsset))
            Build(UIBattleStageView, () => CreateBattleStageView(fontAsset, GetOrCreateShadowMaterial(fontAsset)));
    }

    [MenuItem("UI/Build Boss View")]
    public static void BuildBossView()
    {
        if (TryGetFontAsset(out var fontAsset))
            Build(UIBossView, () => CreateBossView(fontAsset));
    }

    [MenuItem("UI/Build Loading View")]
    public static void BuildLoadingView()
    {
        if (TryGetFontAsset(out var fontAsset))
            Build(UILoadingView, () => CreateLoadingView(fontAsset));
    }

    [MenuItem("UI/Build Title View")]
    public static void BuildTitleView()
    {
        if (TryGetFontAsset(out var fontAsset))
            Build(UITitleView, () => CreateTitleView(fontAsset));
    }

    [MenuItem("UI/Build Quest View")]
    public static void BuildQuestView()
    {
        if (TryGetFontAsset(out var fontAsset))
            Build(UIQuestView, () => CreateQuestView(fontAsset));
    }

    [MenuItem("UI/Build Dialogue View")]
    public static void BuildDialogueView()
    {
        if (TryGetFontAsset(out var fontAsset))
            Build(UIDialogueView, () => CreateDialogueView(fontAsset));
    }

    [MenuItem("UI/Build Screen Fade View")]
    public static void BuildScreenFadeView() => Build(UIScreenFadeView, CreateScreenFadeView);

    [MenuItem("UI/Build Marker View")]
    public static void BuildMarkerView()
    {
        if (TryGetFontAsset(out var fontAsset))
            Build(UIMarkerView, () => CreateMarkerView(fontAsset));
    }
    #endregion

    #region Private - View
    /// <summary>
    /// 캔버스 → 화면 전체를 덮는 바탕, 오른쪽 아래의 글 순으로 조립하고 LoadingView에 이어준다.
    /// 걷힐 때 바탕과 글이 같이 옅어지도록 캔버스에 CanvasGroup을 붙인다
    /// </summary>
    private static GameObject CreateLoadingView(TMP_FontAsset fontAsset)
    {
        var root = CreateCanvas(UILoadingView, SortingOrderLoading);
        var group = root.AddComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;

        var background = CreateChild("Background", root.transform);
        SetRect(background, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
        background.offsetMin = Vector2.zero;
        background.offsetMax = Vector2.zero;
        var backgroundImage = background.gameObject.AddComponent<Image>();
        backgroundImage.color = LoadingBackgroundColor;
        backgroundImage.raycastTarget = false;

        //오른쪽으로 맞춰서 점이 늘어나도 앞의 글이 움직이지 않게 한다
        var text = CreateText("Text", root.transform, fontAsset, LoadingFontSize, LoadingTextColor, TextAlignmentOptions.BottomRight);
        SetRect(text.rectTransform, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f));
        text.rectTransform.anchoredPosition = new Vector2(-LoadingTextMargin.x, LoadingTextMargin.y);
        text.rectTransform.sizeDelta = LoadingTextSize;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.text = LoadingText + new string('.', LoadingDotCount);

        var serializedView = new SerializedObject(root.AddComponent<LoadingView>());
        serializedView.FindProperty("_group").objectReferenceValue = group;
        serializedView.FindProperty("_text").objectReferenceValue = text;
        serializedView.FindProperty("_dotCount").intValue = LoadingDotCount;
        serializedView.ApplyModifiedPropertiesWithoutUndo();

        return root;
    }

    /// <summary>
    /// 캔버스 → 바탕, 게임 이름, 메뉴(시작, 이어하기, 종료), EventSystem 순으로 조립하고 TitleView에 이어준다
    /// </summary>
    private static GameObject CreateTitleView(TMP_FontAsset fontAsset)
    {
        var root = CreateCanvas(UITitleView, TitleSortingOrder);
        //메뉴를 마우스로도 고르므로 클릭을 받는다
        root.AddComponent<GraphicRaycaster>();

        var background = CreateChild("Background", root.transform);
        SetRect(background, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
        background.offsetMin = Vector2.zero;
        background.offsetMax = Vector2.zero;
        var backgroundImage = background.gameObject.AddComponent<Image>();
        backgroundImage.color = TitleBackgroundColor;
        backgroundImage.raycastTarget = false;

        //화면 폭 전체를 쓰고 그 안에서 가운데로 맞춘다
        var title = CreateText("Title", root.transform, fontAsset, TitleFontSize, TitleColor, TextAlignmentOptions.Center);
        SetRect(title.rectTransform, new Vector2(0f, TitleAnchorY), new Vector2(1f, TitleAnchorY), new Vector2(0.5f, 0.5f));
        title.rectTransform.anchoredPosition = Vector2.zero;
        title.rectTransform.sizeDelta = new Vector2(0f, TitleHeight);
        title.fontStyle = FontStyles.Bold;
        title.textWrappingMode = TextWrappingModes.NoWrap;
        title.text = TitleText;

        var menu = CreateChild("Menu", root.transform);
        SetRect(menu, new Vector2(0.5f, TitleMenuAnchorY), new Vector2(0.5f, TitleMenuAnchorY), new Vector2(0.5f, 1f));
        menu.anchoredPosition = Vector2.zero;
        menu.sizeDelta = new Vector2(TitleButtonSize.x, 0f);
        //버튼은 정해 둔 크기 그대로 위에서부터 쌓는다
        var layout = menu.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.spacing = TitleButtonSpacing;
        layout.childAlignment = TextAnchor.UpperCenter;
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        var fitter = menu.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var startButton = CreateTitleButton("Start", menu, fontAsset, TitleStartText);
        //이어하기는 저장 기능이 생길 때까지 고를 수 없게 둔다. 고를 수 없는 버튼은 키보드로 오르내릴 때도 건너뛴다
        CreateTitleButton("Continue", menu, fontAsset, TitleContinueText).interactable = false;
        var quitButton = CreateTitleButton("Quit", menu, fontAsset, TitleQuitText);

        //버튼이 키보드와 마우스 입력을 받으려면 EventSystem이 있어야 한다. 타이틀 씬에 따로 두지 않고 화면과 같이 만든다.
        //입력 액션을 비워 두면 입력 모듈이 켜질 때 기본 UI 액션(방향키/WASD, Enter, 마우스)을 쓴다
        var eventSystem = new GameObject("EventSystem");
        eventSystem.transform.SetParent(root.transform, false);
        eventSystem.AddComponent<EventSystem>();
        //빈 곳을 클릭해도 선택을 풀지 않는다. 선택이 풀리면 키보드로 메뉴를 고를 수 없게 된다
        eventSystem.AddComponent<InputSystemUIInputModule>().deselectOnBackgroundClick = false;

        var serializedView = new SerializedObject(root.AddComponent<TitleView>());
        serializedView.FindProperty("_startButton").objectReferenceValue = startButton;
        serializedView.FindProperty("_quitButton").objectReferenceValue = quitButton;
        serializedView.ApplyModifiedPropertiesWithoutUndo();

        return root;
    }

    /// <summary>
    /// 타이틀 메뉴 하나. 글자가 곧 버튼이고, 상태(평소, 고름, 누름, 고를 수 없음)에 따라 글자 색을 바꾼다.
    /// 버튼의 색은 글자 색에 곱해지므로 글자는 흰색으로 둔다
    /// </summary>
    private static Button CreateTitleButton(string name, Transform parent, TMP_FontAsset fontAsset, string label)
    {
        var text = CreateText(name, parent, fontAsset, TitleButtonFontSize, Color.white, TextAlignmentOptions.Center);
        text.rectTransform.sizeDelta = TitleButtonSize;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.text = label;
        text.raycastTarget = true;

        var button = text.gameObject.AddComponent<Button>();
        button.targetGraphic = text;
        var colors = button.colors;
        colors.normalColor = TitleButtonColor;
        colors.highlightedColor = TitleButtonSelectedColor;
        colors.selectedColor = TitleButtonSelectedColor;
        colors.pressedColor = TitleButtonPressedColor;
        colors.disabledColor = TitleButtonDisabledColor;
        button.colors = colors;

        var serializedHover = new SerializedObject(text.gameObject.AddComponent<HoverSelector>());
        serializedHover.FindProperty("_selectable").objectReferenceValue = button;
        serializedHover.ApplyModifiedPropertiesWithoutUndo();

        return button;
    }

    /// <summary>
    /// 캔버스 → 말풍선 → 꼬리, 이름, 대사, 넘기기 표시 순으로 조립하고 DialogueView에 이어준다.
    /// 말풍선은 세로 레이아웃으로 안의 글자를 쌓고 그 크기에 맞춰 늘어난다. 위치는 DialogueView가 매 프레임 정한다
    /// </summary>
    private static GameObject CreateDialogueView(TMP_FontAsset fontAsset)
    {
        var root = CreateCanvas(UIDialogueView, SortingOrderDialogue);

        //캔버스의 왼쪽 아래를 기준으로 두고 아랫변 가운데를 축으로 삼는다. DialogueView가 화면 위치를 그대로 넣을 수 있다
        var bubble = CreateChild("Bubble", root.transform);
        SetRect(bubble, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0f));
        var bubbleImage = bubble.gameObject.AddComponent<Image>();
        bubbleImage.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>(BubbleSpritePath);
        bubbleImage.type = Image.Type.Sliced;
        bubbleImage.pixelsPerUnitMultiplier = BubbleCornerScale;
        bubbleImage.color = BubbleColor;
        bubbleImage.raycastTarget = false;

        var layout = bubble.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(BubblePaddingX, BubblePaddingX, BubblePaddingY, BubblePaddingY);
        layout.spacing = BubbleSpacing;
        layout.childAlignment = TextAnchor.UpperLeft;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        //폭은 가장 넓은 줄에 맞추고 나머지 줄도 그 폭으로 늘린다. 그래야 넘기기 표시를 오른쪽 끝에 붙일 수 있다
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        var fitter = bubble.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        //꼬리는 글자보다 먼저 만들어서 글자 뒤에 그려지게 하고, 레이아웃이 줄로 세지 않게 뺀다
        var tail = CreateChild("Tail", bubble);
        SetRect(tail, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f));
        tail.sizeDelta = new Vector2(TailSize, TailSize);
        tail.anchoredPosition = Vector2.zero;
        tail.localRotation = Quaternion.Euler(0f, 0f, 45f);
        tail.gameObject.AddComponent<LayoutElement>().ignoreLayout = true;
        var tailImage = tail.gameObject.AddComponent<Image>();
        tailImage.color = BubbleColor;
        tailImage.raycastTarget = false;

        var speakerName = CreateText("Name", bubble, fontAsset, NameFontSize, NameColor, TextAlignmentOptions.TopLeft);
        speakerName.fontStyle = FontStyles.Bold;
        speakerName.textWrappingMode = TextWrappingModes.NoWrap;

        //대사의 폭은 DialogueView가 대사마다 LayoutElement에 넣는다 (짧으면 글자 폭, 길면 최대 폭)
        var line = CreateText("Line", bubble, fontAsset, LineFontSize, LineColor, TextAlignmentOptions.TopLeft);
        line.textWrappingMode = TextWrappingModes.Normal;
        var lineLayout = line.gameObject.AddComponent<LayoutElement>();

        var nextHint = CreateText("NextHint", bubble, fontAsset, NextHintFontSize, NextHintColor, TextAlignmentOptions.TopRight);
        nextHint.textWrappingMode = TextWrappingModes.NoWrap;
        nextHint.text = NextHintText;

        //SerializeField는 private이라 SerializedObject로 넣는다. Undo 기록은 남기지 않는다
        var serializedView = new SerializedObject(root.AddComponent<DialogueView>());
        serializedView.FindProperty("_bubble").objectReferenceValue = bubble;
        serializedView.FindProperty("_tail").objectReferenceValue = tail;
        serializedView.FindProperty("_nameText").objectReferenceValue = speakerName;
        serializedView.FindProperty("_lineText").objectReferenceValue = line;
        serializedView.FindProperty("_lineLayout").objectReferenceValue = lineLayout;
        serializedView.FindProperty("_nextHint").objectReferenceValue = nextHint;
        serializedView.FindProperty("_maxLineWidth").floatValue = LineMaxWidth;
        serializedView.FindProperty("_headGap").floatValue = HeadGap;
        serializedView.FindProperty("_screenMargin").floatValue = BubbleScreenMargin;
        serializedView.FindProperty("_tailInset").floatValue = TailInset;
        serializedView.ApplyModifiedPropertiesWithoutUndo();

        return root;
    }

    /// <summary>
    /// 캔버스 → 패널 → 제목, 할 일 순으로 조립하고 QuestView에 이어준다.
    /// 패널은 화면 왼쪽 위에 붙이고 폭을 고정한다. 높이만 글의 줄 수에 맞춰 늘어난다
    /// </summary>
    private static GameObject CreateQuestView(TMP_FontAsset fontAsset)
    {
        var root = CreateCanvas(UIQuestView, SortingOrderHud);

        var panel = CreateChild("Panel", root.transform);
        SetRect(panel, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f));
        panel.anchoredPosition = new Vector2(QuestGuideMargin.x, -QuestGuideMargin.y);
        panel.sizeDelta = new Vector2(QuestGuideWidth, 0f);
        var panelImage = panel.gameObject.AddComponent<Image>();
        panelImage.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>(BubbleSpritePath);
        panelImage.type = Image.Type.Sliced;
        panelImage.color = QuestGuideColor;
        panelImage.raycastTarget = false;

        var layout = panel.gameObject.AddComponent<VerticalLayoutGroup>();
        layout.padding = new RectOffset(QuestGuidePaddingX, QuestGuidePaddingX, QuestGuidePaddingY, QuestGuidePaddingY);
        layout.spacing = QuestGuideSpacing;
        layout.childAlignment = TextAnchor.UpperLeft;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        //폭은 위에서 정한 값을 그대로 두고 높이만 내용에 맞춘다
        var fitter = panel.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var title = CreateText("Title", panel, fontAsset, QuestTitleFontSize, QuestTitleColor, TextAlignmentOptions.TopLeft);
        title.fontStyle = FontStyles.Bold;
        title.textWrappingMode = TextWrappingModes.Normal;

        var goal = CreateText("Goal", panel, fontAsset, QuestGoalFontSize, Color.white, TextAlignmentOptions.TopLeft);
        goal.textWrappingMode = TextWrappingModes.Normal;

        var serializedView = new SerializedObject(root.AddComponent<QuestView>());
        serializedView.FindProperty("_panel").objectReferenceValue = panel.gameObject;
        serializedView.FindProperty("_titleText").objectReferenceValue = title;
        serializedView.FindProperty("_goalText").objectReferenceValue = goal;
        serializedView.ApplyModifiedPropertiesWithoutUndo();

        return root;
    }

    /// <summary>
    /// 캔버스 → 패널 → 이름, 페이즈 글, 막대(바탕 → 채움), 패턴 이름 순으로 조립하고 BossView에 이어준다.
    /// 패널은 화면 위쪽 가운데에 붙인다. 채움은 바탕 안에 꽉 차게 두고, BossView가 오른쪽 끝(anchorMax.x)을 남은 비율로 옮긴다
    /// </summary>
    private static GameObject CreateBossView(TMP_FontAsset fontAsset)
    {
        var root = CreateCanvas(UIBossView, SortingOrderHud);

        var panel = CreateChild("Panel", root.transform);
        SetRect(panel, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f));
        panel.anchoredPosition = new Vector2(0f, -BossViewMargin);
        panel.sizeDelta = BossViewSize;

        //이름과 페이즈 글은 막대 위의 같은 줄에 겹쳐 두고 정렬만 다르게 한다 (이름은 가운데, 페이즈는 오른쪽)
        var name = CreateText("Name", panel, fontAsset, BossNameFontSize, Color.white, TextAlignmentOptions.Bottom);
        name.fontStyle = FontStyles.Bold;
        name.textWrappingMode = TextWrappingModes.NoWrap;
        StretchAboveBar(name.rectTransform);

        var phase = CreateText("Phase", panel, fontAsset, BossPhaseFontSize, BossPhaseColor, TextAlignmentOptions.BottomRight);
        phase.textWrappingMode = TextWrappingModes.NoWrap;
        StretchAboveBar(phase.rectTransform);

        var bar = CreateChild("Bar", panel);
        SetRect(bar, Vector2.zero, new Vector2(1f, 0f), new Vector2(0.5f, 0f));
        bar.offsetMin = Vector2.zero;
        bar.offsetMax = new Vector2(0f, BossBarHeight);
        var barImage = bar.gameObject.AddComponent<Image>();
        barImage.color = BossBarBackColor;
        barImage.raycastTarget = false;

        //채움이 들어갈 칸. 테두리만큼 안쪽으로 들여서, 채움의 오른쪽 끝을 비율로 옮겨도 테두리 폭이 그대로 남게 한다
        var fillArea = CreateChild("Fill Area", bar);
        SetRect(fillArea, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
        fillArea.offsetMin = new Vector2(BossBarRimWidth, BossBarRimWidth);
        fillArea.offsetMax = new Vector2(-BossBarRimWidth, -BossBarRimWidth);

        var fill = CreateChild("Fill", fillArea);
        SetRect(fill, Vector2.zero, Vector2.one, new Vector2(0f, 0.5f));
        fill.offsetMin = Vector2.zero;
        fill.offsetMax = Vector2.zero;
        var fillImage = fill.gameObject.AddComponent<Image>();
        fillImage.color = BossBarFillColor;
        fillImage.raycastTarget = false;

        //패턴 이름은 패널 아랫변(막대 아래)에 매단다. 패널 크기 밖이지만 패널의 자식이라 같이 켜지고 꺼진다
        var pattern = CreateText("Pattern", panel, fontAsset, BossPatternFontSize, BossPatternColor, TextAlignmentOptions.Top);
        pattern.fontStyle = FontStyles.Bold;
        pattern.textWrappingMode = TextWrappingModes.NoWrap;
        SetRect(pattern.rectTransform, Vector2.zero, new Vector2(1f, 0f), new Vector2(0.5f, 1f));
        pattern.rectTransform.anchoredPosition = new Vector2(0f, -BossPatternGap);
        pattern.rectTransform.sizeDelta = new Vector2(0f, BossPatternHeight);

        var serializedView = new SerializedObject(root.AddComponent<BossView>());
        serializedView.FindProperty("_panel").objectReferenceValue = panel.gameObject;
        serializedView.FindProperty("_nameText").objectReferenceValue = name;
        serializedView.FindProperty("_hpFill").objectReferenceValue = fill;
        serializedView.FindProperty("_phaseText").objectReferenceValue = phase;
        serializedView.FindProperty("_patternText").objectReferenceValue = pattern;
        serializedView.ApplyModifiedPropertiesWithoutUndo();

        return root;
    }

    //보스 체력바의 막대 위에 남는 칸을 가로로 꽉 채운다
    private static void StretchAboveBar(RectTransform rect)
    {
        SetRect(rect, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
        rect.offsetMin = new Vector2(0f, BossBarHeight);
        rect.offsetMax = Vector2.zero;
    }

    /// <summary>
    /// 캔버스 → 종류별 아이콘 원본 순으로 조립하고 MarkerView에 이어준다.
    /// 아이콘은 한 화면에 여러 개 뜰 수 있어서 원본만 넣어두고, MarkerView가 필요한 만큼 복사해서 쓴다
    /// </summary>
    private static GameObject CreateMarkerView(TMP_FontAsset fontAsset)
    {
        var root = CreateCanvas(UIMarkerView, SortingOrderHud);

        var quest = CreateMarkerIcon("Quest", root.transform, fontAsset, QuestMarkerSize, QuestMarkerColor,
            QuestMarkerGlyph, QuestMarkerGlyphSize, QuestMarkerGlyphColor);
        var scenario = CreateMarkerIcon("Scenario", root.transform, fontAsset, ScenarioMarkerSize, ScenarioMarkerColor,
            ScenarioMarkerGlyph, ScenarioMarkerGlyphSize, ScenarioMarkerGlyphColor);
        var talk = CreateMarkerIcon("Talk", root.transform, fontAsset, TalkMarkerSize, TalkMarkerColor,
            TalkMarkerGlyph, TalkMarkerGlyphSize, TalkMarkerGlyphColor);

        var serializedView = new SerializedObject(root.AddComponent<MarkerView>());
        serializedView.FindProperty("_questTemplate").objectReferenceValue = quest;
        serializedView.FindProperty("_scenarioTemplate").objectReferenceValue = scenario;
        serializedView.FindProperty("_talkTemplate").objectReferenceValue = talk;
        serializedView.FindProperty("_gap").floatValue = MarkerGap;
        serializedView.FindProperty("_screenMargin").floatValue = MarkerScreenMargin;
        serializedView.ApplyModifiedPropertiesWithoutUndo();

        return root;
    }

    /// <summary>
    /// 아이콘 하나. 어두운 원(테두리) 위에 색을 칠한 원을 조금 작게 올리고 가운데에 글자를 둔다.
    /// 캔버스의 왼쪽 아래를 기준으로 두고 아랫변 가운데를 축으로 삼아서, MarkerView가 화면 위치를 그대로 넣을 수 있게 한다
    /// </summary>
    private static RectTransform CreateMarkerIcon(string name, Transform parent, TMP_FontAsset fontAsset, float size, Color color,
        string glyph, float glyphSize, Color glyphColor)
    {
        var sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>(MarkerSpritePath);

        var icon = CreateChild(name, parent);
        SetRect(icon, Vector2.zero, Vector2.zero, new Vector2(0.5f, 0f));
        icon.sizeDelta = new Vector2(size, size);
        var rimImage = icon.gameObject.AddComponent<Image>();
        rimImage.sprite = sprite;
        rimImage.color = MarkerRimColor;
        rimImage.raycastTarget = false;

        var fill = CreateChild("Fill", icon);
        SetRect(fill, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
        fill.offsetMin = new Vector2(MarkerRimWidth, MarkerRimWidth);
        fill.offsetMax = new Vector2(-MarkerRimWidth, -MarkerRimWidth);
        var fillImage = fill.gameObject.AddComponent<Image>();
        fillImage.sprite = sprite;
        fillImage.color = color;
        fillImage.raycastTarget = false;

        //글자마다 높이가 달라서(느낌표와 말줄임표) 줄이 아니라 글자 모양의 가운데로 맞춘다
        var text = CreateText("Glyph", icon, fontAsset, glyphSize, glyphColor, TextAlignmentOptions.CenterGeoAligned);
        SetRect(text.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
        text.rectTransform.offsetMin = Vector2.zero;
        text.rectTransform.offsetMax = Vector2.zero;
        text.fontStyle = FontStyles.Bold;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.text = glyph;

        return icon;
    }

    /// <summary>캔버스 → 화면 전체를 덮는 검은 이미지 순으로 조립하고 ScreenFadeView에 이어준다</summary>
    private static GameObject CreateScreenFadeView()
    {
        var root = CreateCanvas(UIScreenFadeView, SortingOrderScreenFade);

        var cover = CreateChild("Cover", root.transform);
        SetRect(cover, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
        cover.offsetMin = Vector2.zero;
        cover.offsetMax = Vector2.zero;
        var coverImage = cover.gameObject.AddComponent<Image>();
        coverImage.color = FadeColor;
        coverImage.raycastTarget = false;

        var serializedView = new SerializedObject(root.AddComponent<ScreenFadeView>());
        serializedView.FindProperty("_cover").objectReferenceValue = coverImage;
        serializedView.ApplyModifiedPropertiesWithoutUndo();

        return root;
    }

    /// <summary>
    /// 캔버스 → 표식 층, 이펙트 층, 글자 알림, 화면 가장자리, HUD(HP 카드, 콤보, 충전 칸), 큰 알림, 박 맞추기 수치 순으로 조립하고 BattleStageView에 이어준다.
    /// 앞에 둔 것이 뒤에 그려진다. 선과 원을 그리는 층은 화면 전체를 덮는 그래픽(UIVectorGraphic)이고 BattleStageView가 매 프레임 채운다
    /// </summary>
    private static GameObject CreateBattleStageView(TMP_FontAsset fontAsset, Material shadowMaterial)
    {
        var root = CreateCanvas(UIBattleStageView, BattleStageSortingOrder);
        //표식과 불꽃의 크기를 1600 × 900 화면에서 정했으므로 다른 UI와 기준 해상도가 다르다
        root.GetComponent<CanvasScaler>().referenceResolution = BattleStageReferenceResolution;

        var marks = CreateVectorLayer("Marks", root.transform);
        var fx = CreateVectorLayer("Fx", root.transform);
        var pops = CreateChild("Pops", root.transform);
        Stretch(pops);
        var popTemplate = CreateStageText("Pop", pops, fontAsset, shadowMaterial, StagePopFontSize, Color.white, TextAlignmentOptions.Center, true);
        SetRect(popTemplate.rectTransform, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0.5f, 0.5f));
        popTemplate.rectTransform.sizeDelta = StagePopSize;
        popTemplate.overflowMode = TextOverflowModes.Overflow;
        var hurtEdge = CreateVectorLayer("Hurt Edge", root.transform);

        var hud = CreateChild("Hud", root.transform);
        Stretch(hud);
        CreateHpCard(hud, fontAsset, out var hpValue, out var hpFill, out var hpFillImage);
        CreateCombo(hud, fontAsset, shadowMaterial, out var comboNumber, out var comboKey);
        var cooldown = CreateStagePanel("Cooldown", hud, StagePanelDeepColor, StageCooldownBorderColor);
        SetRect(cooldown, new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(1f, 0f));
        cooldown.anchoredPosition = StageCooldownPosition;
        float rowStep = StageCooldownRowHeight + StageCooldownRowMargin * 2f;
        cooldown.sizeDelta = new Vector2(StageCooldownWidth, StageCooldownPadding.y * 2f + rowStep * 3f);
        var dashRow = CreateCooldownRow("Dash", cooldown, fontAsset, "대쉬", 0);
        var counterRow = CreateCooldownRow("Counter", cooldown, fontAsset, "카운터", 1);
        var ultRow = CreateCooldownRow("Ultimate", cooldown, fontAsset, "궁극기", 2);

        var banner = CreateBanner(root.transform, fontAsset, shadowMaterial, out var bannerGroup, out var bannerBack, out var bannerTop, out var bannerBottom,
            out var bannerTitle, out var bannerSub);
        var readoutBox = CreateReadout(root.transform, fontAsset, out var readout);

        var serializedView = new SerializedObject(root.AddComponent<BattleStageView>());
        serializedView.FindProperty("_canvas").objectReferenceValue = root.GetComponent<Canvas>();
        serializedView.FindProperty("_marks").objectReferenceValue = marks;
        serializedView.FindProperty("_fxGraphic").objectReferenceValue = fx;
        serializedView.FindProperty("_hurtEdge").objectReferenceValue = hurtEdge;
        serializedView.FindProperty("_popRoot").objectReferenceValue = pops;
        serializedView.FindProperty("_popTemplate").objectReferenceValue = popTemplate;
        serializedView.FindProperty("_hud").objectReferenceValue = hud.gameObject;
        serializedView.FindProperty("_hpValue").objectReferenceValue = hpValue;
        serializedView.FindProperty("_hpFill").objectReferenceValue = hpFill;
        serializedView.FindProperty("_hpFillImage").objectReferenceValue = hpFillImage;
        serializedView.FindProperty("_comboNumber").objectReferenceValue = comboNumber;
        serializedView.FindProperty("_comboKey").objectReferenceValue = comboKey;
        serializedView.FindProperty("_dashRow").objectReferenceValue = dashRow;
        serializedView.FindProperty("_counterRow").objectReferenceValue = counterRow;
        serializedView.FindProperty("_ultRow").objectReferenceValue = ultRow;
        serializedView.FindProperty("_banner").objectReferenceValue = banner;
        serializedView.FindProperty("_bannerGroup").objectReferenceValue = bannerGroup;
        serializedView.FindProperty("_bannerBack").objectReferenceValue = bannerBack;
        serializedView.FindProperty("_bannerTopLine").objectReferenceValue = bannerTop;
        serializedView.FindProperty("_bannerBottomLine").objectReferenceValue = bannerBottom;
        serializedView.FindProperty("_bannerTitle").objectReferenceValue = bannerTitle;
        serializedView.FindProperty("_bannerSub").objectReferenceValue = bannerSub;
        serializedView.FindProperty("_readoutBox").objectReferenceValue = readoutBox.gameObject;
        serializedView.FindProperty("_readout").objectReferenceValue = readout;
        serializedView.ApplyModifiedPropertiesWithoutUndo();

        return root;
    }

    /// <summary>
    /// 왼쪽 위 HP 카드. 위 줄에 "HP"와 숫자를 양 끝에 두고, 아래에 막대를 둔다.
    /// 채움은 막대 안에 꽉 차게 두고, BattleStageView가 오른쪽 끝(anchorMax.x)을 남은 비율로 옮긴다
    /// </summary>
    private static void CreateHpCard(Transform parent, TMP_FontAsset fontAsset, out TMP_Text value, out RectTransform fill, out Image fillImage)
    {
        var card = CreateStagePanel("Hp Card", parent, StagePanelColor, StageCardBorderColor);
        SetRect(card, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f));
        card.anchoredPosition = StageHpCardPosition;
        card.sizeDelta = new Vector2(StageHpCardWidth, StageCardPadding.y * 2f + StageHpRowHeight + StageHpBarGap + StageHpBarHeight);

        var label = CreateText("Label", card, fontAsset, StageHpLabelFontSize, StageGoldColor, TextAlignmentOptions.Left);
        label.fontStyle = FontStyles.Bold;
        label.characterSpacing = StageHpLabelSpacing;
        label.text = "HP";
        PlaceRow(label.rectTransform, StageCardPadding, StageCardPadding.y, StageHpRowHeight);

        var valueText = CreateText("Value", card, fontAsset, StageHpValueFontSize, Color.white, TextAlignmentOptions.Right);
        valueText.fontStyle = FontStyles.Bold;
        valueText.text = "100";
        PlaceRow(valueText.rectTransform, StageCardPadding, StageCardPadding.y, StageHpRowHeight);
        value = valueText;

        var bar = CreateRoundedImage("Bar", card, StageTrackColor, StageHpBarHeight * 0.5f);
        PlaceRow(bar.rectTransform, StageCardPadding, StageCardPadding.y + StageHpRowHeight + StageHpBarGap, StageHpBarHeight);
        fillImage = CreateRoundedImage("Fill", bar.rectTransform, StageHpHighColor, StageHpBarHeight * 0.5f);
        fill = fillImage.rectTransform;
        SetRect(fill, Vector2.zero, Vector2.one, new Vector2(0f, 0.5f));
        fill.offsetMin = Vector2.zero;
        fill.offsetMax = Vector2.zero;
    }

    /// <summary>오른쪽 콤보. 큰 숫자 아래에 "COMBO"를 가운데 맞춰 둔다. 숫자는 맞힐 때 가운데를 축으로 커졌다 줄어든다</summary>
    private static void CreateCombo(Transform parent, TMP_FontAsset fontAsset, Material shadowMaterial, out TMP_Text number, out TMP_Text key)
    {
        var combo = CreateChild("Combo", parent);
        SetRect(combo, new Vector2(1f, 1f - StageComboTopRatio), new Vector2(1f, 1f - StageComboTopRatio), new Vector2(1f, 1f));
        combo.anchoredPosition = new Vector2(-StageComboRight, 0f);
        combo.sizeDelta = StageComboSize;

        number = CreateStageText("Number", combo, fontAsset, shadowMaterial, StageComboNumberFontSize, Color.white, TextAlignmentOptions.Center, true);
        PlaceRow(number.rectTransform, Vector2.zero, 0f, StageComboNumberHeight);
        SetPivotKeepRect(number.rectTransform, new Vector2(0.5f, 0.5f));

        key = CreateText("Key", combo, fontAsset, StageComboKeyFontSize, StageGoldColor, TextAlignmentOptions.Top);
        key.fontStyle = FontStyles.Bold;
        key.characterSpacing = StageComboKeySpacing;
        key.textWrappingMode = TextWrappingModes.NoWrap;
        key.text = "COMBO";
        PlaceRow(key.rectTransform, Vector2.zero, StageComboNumberHeight, StageComboSize.y - StageComboNumberHeight);
    }

    /// <summary>
    /// 충전 칸의 줄 하나. 위 줄에 이름, 찬 횟수 점, 남은 시간을 왼쪽부터 놓고(점이 남는 폭을 채워 시간을 오른쪽 끝으로 민다) 아래에 게이지를 둔다.
    /// 줄 바탕은 평소에 투명하고, 차오른 순간 BattleCooldownRow가 금빛으로 칠한다
    /// </summary>
    private static BattleCooldownRow CreateCooldownRow(string name, RectTransform parent, TMP_FontAsset fontAsset, string label, int index)
    {
        float rowStep = StageCooldownRowHeight + StageCooldownRowMargin * 2f;
        var background = CreateRoundedImage(name, parent, Color.clear, StageCooldownRowRadius);
        var row = background.rectTransform;
        PlaceRow(row, new Vector2(StageCooldownPadding.x, 0f), StageCooldownPadding.y + rowStep * index + StageCooldownRowMargin, StageCooldownRowHeight);
        //줄이 커질 때 가운데를 축으로 커지게 한다
        SetPivotKeepRect(row, new Vector2(0.5f, 0.5f));
        var group = row.gameObject.AddComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;
        group.alpha = StageCooldownDimAlpha;

        var inset = new Vector2(StageCooldownRowInset, 0f);
        var top = CreateChild("Top", row);
        PlaceRow(top, inset, 0f, StageCooldownTopHeight);
        var layout = top.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = StageCooldownTopSpacing;
        layout.childAlignment = TextAnchor.MiddleLeft;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = true;

        var nameText = CreateText("Name", top, fontAsset, StageCooldownNameFontSize, StageRowNameColor, TextAlignmentOptions.Left);
        nameText.fontStyle = FontStyles.Bold;
        nameText.textWrappingMode = TextWrappingModes.NoWrap;
        nameText.text = label;
        var pips = CreateText("Pips", top, fontAsset, StageCooldownPipFontSize, StageGoldColor, TextAlignmentOptions.Left);
        pips.textWrappingMode = TextWrappingModes.NoWrap;
        pips.gameObject.AddComponent<LayoutElement>().flexibleWidth = 1f;
        var time = CreateText("Time", top, fontAsset, StageCooldownTimeFontSize, StageSoftTextColor, TextAlignmentOptions.Right);
        time.fontStyle = FontStyles.Bold;
        time.textWrappingMode = TextWrappingModes.NoWrap;

        var bar = CreateRoundedImage("Bar", row, StageCooldownTrackColor, StageCooldownBarHeight * 0.5f);
        PlaceRow(bar.rectTransform, inset, StageCooldownTopHeight + StageCooldownBarGap, StageCooldownBarHeight);
        var fillImage = CreateRoundedImage("Fill", bar.rectTransform, StageCooldownFillColor, StageCooldownBarHeight * 0.5f);
        var fill = fillImage.rectTransform;
        SetRect(fill, Vector2.zero, new Vector2(0f, 1f), new Vector2(0f, 0.5f));
        fill.offsetMin = Vector2.zero;
        fill.offsetMax = Vector2.zero;

        var cooldownRow = row.gameObject.AddComponent<BattleCooldownRow>();
        var serializedRow = new SerializedObject(cooldownRow);
        serializedRow.FindProperty("_group").objectReferenceValue = group;
        serializedRow.FindProperty("_background").objectReferenceValue = background;
        serializedRow.FindProperty("_pips").objectReferenceValue = pips;
        serializedRow.FindProperty("_time").objectReferenceValue = time;
        serializedRow.FindProperty("_fill").objectReferenceValue = fill;
        serializedRow.FindProperty("_fillImage").objectReferenceValue = fillImage;
        serializedRow.ApplyModifiedPropertiesWithoutUndo();
        return cooldownRow;
    }

    /// <summary>
    /// 가운데 큰 알림. 화면 가로 전체에 걸친 띠에 위아래 줄을 두르고 제목과 부제를 가운데에 둔다.
    /// 나타나고 사라지는 투명도는 CanvasGroup으로, 처음에 가로로 늘었다 줄어드는 것은 크기로 BattleStageView가 정한다
    /// </summary>
    private static RectTransform CreateBanner(Transform parent, TMP_FontAsset fontAsset, Material shadowMaterial, out CanvasGroup group, out Image back,
        out Image topLine, out Image bottomLine, out TMP_Text title, out TMP_Text sub)
    {
        float height = StageBannerPadding * 2f + StageBannerTitleHeight + StageBannerSubGap + StageBannerSubHeight;
        var banner = CreateChild("Banner", parent);
        SetRect(banner, new Vector2(0f, 1f - StageBannerTopRatio), new Vector2(1f, 1f - StageBannerTopRatio), new Vector2(0.5f, 1f));
        banner.offsetMin = new Vector2(0f, -height);
        banner.offsetMax = Vector2.zero;
        group = banner.gameObject.AddComponent<CanvasGroup>();
        group.interactable = false;
        group.blocksRaycasts = false;
        group.alpha = 0f;

        back = banner.gameObject.AddComponent<Image>();
        back.color = StageBannerBackColor;
        back.raycastTarget = false;

        topLine = CreateLine("Top Line", banner, true);
        bottomLine = CreateLine("Bottom Line", banner, false);

        title = CreateStageText("Title", banner, fontAsset, shadowMaterial, StageBannerTitleFontSize, StageBannerTitleColor, TextAlignmentOptions.Center, true);
        PlaceRow(title.rectTransform, Vector2.zero, StageBannerPadding, StageBannerTitleHeight);
        sub = CreateText("Sub", banner, fontAsset, StageBannerSubFontSize, StageSoftTextColor, TextAlignmentOptions.Center);
        sub.fontStyle = FontStyles.Bold;
        sub.textWrappingMode = TextWrappingModes.NoWrap;
        PlaceRow(sub.rectTransform, Vector2.zero, StageBannerPadding + StageBannerTitleHeight + StageBannerSubGap, StageBannerSubHeight);
        return banner;
    }

    //큰 알림 띠의 위나 아래 가장자리 줄
    private static Image CreateLine(string name, RectTransform parent, bool top)
    {
        var line = CreateChild(name, parent);
        float y = top ? 1f : 0f;
        SetRect(line, new Vector2(0f, y), new Vector2(1f, y), new Vector2(0.5f, y));
        line.sizeDelta = new Vector2(0f, StageBannerLineWidth);
        line.anchoredPosition = Vector2.zero;
        var image = line.gameObject.AddComponent<Image>();
        image.color = StageBannerLineColor;
        image.raycastTarget = false;
        return image;
    }

    /// <summary>화면 아래 가운데의 박 맞추기 수치(F9). 글 길이에 맞춰 바탕이 늘어난다</summary>
    private static RectTransform CreateReadout(Transform parent, TMP_FontAsset fontAsset, out TMP_Text text)
    {
        var box = CreateRoundedImage("Readout", parent, StageReadoutBackColor, StageReadoutRadius).rectTransform;
        SetRect(box, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f));
        box.anchoredPosition = new Vector2(0f, StageReadoutBottom);
        var layout = box.gameObject.AddComponent<HorizontalLayoutGroup>();
        layout.padding = StageReadoutPadding;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        var fitter = box.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.PreferredSize;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        text = CreateText("Text", box, fontAsset, StageReadoutFontSize, StageReadoutTextColor, TextAlignmentOptions.Center);
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.gameObject.AddComponent<LayoutElement>().minHeight = StageReadoutMinHeight;
        return box;
    }

    //HUD의 판: 둥근 테두리 위에 테두리 두께만큼 들인 둥근 바탕을 올린다
    private static RectTransform CreateStagePanel(string name, Transform parent, Color color, Color borderColor)
    {
        var border = CreateRoundedImage(name, parent, borderColor, StagePanelRadius).rectTransform;
        var fill = CreateRoundedImage("Fill", border, color, StagePanelRadius - StagePanelBorderWidth).rectTransform;
        SetRect(fill, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
        fill.offsetMin = new Vector2(StagePanelBorderWidth, StagePanelBorderWidth);
        fill.offsetMax = new Vector2(-StagePanelBorderWidth, -StagePanelBorderWidth);
        return border;
    }

    //화면 전체를 덮는 그리기 층
    private static UIVectorGraphic CreateVectorLayer(string name, Transform parent)
    {
        var layer = CreateChild(name, parent);
        Stretch(layer);
        var graphic = layer.gameObject.AddComponent<UIVectorGraphic>();
        graphic.raycastTarget = false;
        return graphic;
    }

    //그림자가 있는 굵은 글. 그림자가 없으면 밝은 바탕 위에서 읽히지 않는 글(콤보 숫자, 큰 알림 제목, 떠오르는 글자)에 쓴다
    private static TextMeshProUGUI CreateStageText(string name, Transform parent, TMP_FontAsset fontAsset, Material shadowMaterial, float fontSize, Color color,
        TextAlignmentOptions alignment, bool bold)
    {
        var text = CreateText(name, parent, fontAsset, fontSize, color, alignment);
        if (bold) text.fontStyle = FontStyles.Bold;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        if (shadowMaterial != null) text.fontSharedMaterial = shadowMaterial;
        return text;
    }

    //부모 안에서 좌우 여백(padding.x)을 두고 위에서 top만큼 내려온 곳에 높이 height인 줄을 둔다
    private static void PlaceRow(RectTransform rect, Vector2 padding, float top, float height)
    {
        SetRect(rect, new Vector2(0f, 1f), Vector2.one, new Vector2(0.5f, 1f));
        rect.offsetMin = new Vector2(padding.x, -top - height);
        rect.offsetMax = new Vector2(-padding.x, -top);
    }
    #endregion

    #region Private - Common
    /// <summary>
    /// 열려 있는 씬을 건드리지 않도록 보이지 않는 별도 씬에서 조립하고 AssetPathUI 아래에 이름 그대로 저장한다.
    /// 조립용 씬은 CreateCanvas가 루트를 만들자마자 옮겨 넣는 데 쓴다
    /// </summary>
    private static void Build(string viewName, Func<GameObject> create)
    {
        _buildScene = EditorSceneManager.NewPreviewScene();
        try
        {
            Save(create(), viewName);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(_buildScene);
        }
    }

    /// <summary>화면 위에 그리는 캔버스. 순서가 클수록 위에 그려진다</summary>
    private static GameObject CreateCanvas(string name, int sortingOrder)
    {
        var root = new GameObject(name, typeof(RectTransform));
        //새 오브젝트는 열려 있는 씬에 생기므로 컴포넌트를 붙이기 전에 조립용 씬으로 옮긴다.
        //레이아웃 컴포넌트는 붙는 순간 자기가 있는 씬에 수정 표시를 남겨서, 다 조립한 뒤에 옮기면 열려 있던 씬이 바뀐 것이 없는데도 수정된 것으로 남는다
        SceneManager.MoveGameObjectToScene(root, _buildScene);
        var canvas = root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;
        var scaler = root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = ReferenceResolution;
        scaler.matchWidthOrHeight = 0.5f;
        //게임 중의 UI는 클릭을 받지 않으므로 GraphicRaycaster는 붙이지 않는다. 클릭을 받는 화면(타이틀)만 따로 붙인다
        return root;
    }

    /// <summary>글자가 들어가는 프리팹을 만들기 전에 폰트를 준비한다. 준비하지 못하면 에러를 남기고 false</summary>
    private static bool TryGetFontAsset(out TMP_FontAsset fontAsset)
    {
        fontAsset = null;
        //TMP 기본 폰트가 없으면 글자가 보이지 않는 프리팹이 만들어진다.
        //TMP Settings가 없으면 이 확인을 하는 순간 TMP가 가져오기 창을 띄운다
        if (TMP_Settings.instance == null || TMP_Settings.defaultFontAsset == null)
        {
            Debug.LogError("TMP default font is missing. Import it from Window > TextMeshPro > Import TMP Essential Resources.");
            return false;
        }

        fontAsset = GetOrCreateFontAsset();
        return fontAsset != null;
    }

    /// <summary>
    /// 한글 폰트 에셋을 찾고, 없으면 나눔고딕 원본으로 만든다.
    /// 메뉴(Create > TextMeshPro > Font Asset)로 만든 것과 같도록 아틀라스 텍스처와 머티리얼을 폰트 에셋 안에 같이 저장한다.
    /// 따로 두면 에셋을 다시 열었을 때 아틀라스가 끊긴다
    /// </summary>
    private static TMP_FontAsset GetOrCreateFontAsset()
    {
        var fontAsset = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(KoreanFontAssetPath);
        if (fontAsset != null) return fontAsset;

        var font = AssetDatabase.LoadAssetAtPath<Font>(KoreanFontPath);
        if (font == null)
        {
            Debug.LogError($"Font {KoreanFontPath} is missing.");
            return null;
        }

        fontAsset = TMP_FontAsset.CreateFontAsset(font);
        if (fontAsset == null)
        {
            Debug.LogError($"Failed to create font asset from {KoreanFontPath}.");
            return null;
        }

        AssetDatabase.CreateAsset(fontAsset, KoreanFontAssetPath);
        fontAsset.atlasTextures[0].name = $"{font.name} Atlas";
        AssetDatabase.AddObjectToAsset(fontAsset.atlasTextures[0], fontAsset);
        fontAsset.material.name = $"{font.name} Atlas Material";
        AssetDatabase.AddObjectToAsset(fontAsset.material, fontAsset);
        AssetDatabase.SaveAssets();

        Debug.Log($"[UI] 한글 폰트 에셋 생성 : {KoreanFontAssetPath}");
        return fontAsset;
    }

    private static RectTransform CreateChild(string name, Transform parent)
    {
        var child = new GameObject(name, typeof(RectTransform));
        child.transform.SetParent(parent, false);
        return (RectTransform)child.transform;
    }

    private static TextMeshProUGUI CreateText(string name, Transform parent, TMP_FontAsset fontAsset, float fontSize, Color color, TextAlignmentOptions alignment)
    {
        var text = CreateChild(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
        text.font = fontAsset;
        text.fontSize = fontSize;
        text.color = color;
        text.alignment = alignment;
        text.raycastTarget = false;
        return text;
    }

    private static void SetRect(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot)
    {
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = pivot;
    }

    //부모를 꽉 채운다
    private static void Stretch(RectTransform rect)
    {
        SetRect(rect, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f));
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    //칸의 자리와 크기는 그대로 두고 축(크기를 바꿀 때의 가운데)만 옮긴다
    private static void SetPivotKeepRect(RectTransform rect, Vector2 pivot)
    {
        var delta = pivot - rect.pivot;
        var size = rect.rect.size;
        rect.pivot = pivot;
        rect.anchoredPosition += new Vector2(delta.x * size.x, delta.y * size.y);
    }

    //둥근 모서리 칸. Unity에 들어 있는 둥근 스프라이트를 9칸으로 늘려 쓰고, 모서리 반지름은 배율로 맞춘다
    private static Image CreateRoundedImage(string name, Transform parent, Color color, float radius)
    {
        var image = CreateChild(name, parent).gameObject.AddComponent<Image>();
        image.sprite = AssetDatabase.GetBuiltinExtraResource<Sprite>(RoundedSpritePath);
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = RoundedSpriteCornerRadius / Mathf.Max(0.5f, radius);
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    /// <summary>
    /// 한글 폰트 머티리얼에 밑그림(underlay)을 켠 글자 그림자 머티리얼을 찾고, 없으면 만든다.
    /// 폰트 에셋의 기본 머티리얼을 바꾸면 모든 글에 그림자가 생기므로 복사본을 폰트 옆에 따로 둔다. 만들지 못하면 null이라 그림자 없이 간다
    /// </summary>
    private static Material GetOrCreateShadowMaterial(TMP_FontAsset fontAsset)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(KoreanFontShadowMaterialPath);
        if (material != null) return material;
        if (fontAsset == null || fontAsset.material == null) return null;

        material = new Material(fontAsset.material) { name = $"{fontAsset.name} Shadow" };
        material.EnableKeyword(ShaderUtilities.Keyword_Underlay);
        material.SetColor(ShaderUtilities.ID_UnderlayColor, StageShadowColor);
        material.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, StageShadowOffsetY);
        material.SetFloat(ShaderUtilities.ID_UnderlaySoftness, StageShadowSoftness);
        AssetDatabase.CreateAsset(material, KoreanFontShadowMaterialPath);
        AssetDatabase.SaveAssets();

        Debug.Log($"[UI] 글자 그림자 머티리얼 생성 : {KoreanFontShadowMaterialPath}");
        return material;
    }

    private static void Save(GameObject root, string viewName)
    {
        //Addressables 폴더 아래 UI 폴더가 처음이면 만든다
        string folder = AssetPathUI.TrimEnd('/');
        if (!AssetDatabase.IsValidFolder(folder))
        {
            int split = folder.LastIndexOf('/');
            AssetDatabase.CreateFolder(folder[..split], folder[(split + 1)..]);
        }

        string path = AssetPathUI + viewName + AssetExtensionPrefab;
        var prefab = PrefabUtility.SaveAsPrefabAsset(root, path, out bool success);
        if (!success)
        {
            Debug.LogError($"Failed to save {path}.");
            return;
        }

        Debug.Log($"[UI] 프리팹 저장 : {path}");
        EditorGUIUtility.PingObject(prefab);
    }
    #endregion
}
