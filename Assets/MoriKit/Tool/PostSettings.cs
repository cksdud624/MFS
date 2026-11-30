using System;
using System.IO;
using UnityEngine;

namespace Mori.Client
{
    // 2026/11/30 정리 2묶음: StagePost.cs(킷 결투장 화면)에서 설정만 떼어 냄 — 그림 크기(PPU)는 게임에 넣기 · 내보내기가 쓴다
    /// <summary>결투 화면 후처리 기본값(StreamingAssets/Fight/post.json). 연출 카드의 화면 효과 트랙이 여기에 더해짐.</summary>
    [Serializable]
    public sealed class PostSettings
    {
        public bool on = true;
        public float bloom = 0.6f;          // 빛 번짐 세기
        public float threshold = 0.72f;     // 이 밝기부터 번짐(0 ~ 1)
        public float knee = 0.25f;          // 문턱 부드럽게
        public int steps = 5;               // 번짐 넓이(단계)
        public float vignette = 0.15f;      // 가장자리 어둡게
        public float chroma;                // 기본 색수차(px@1080)
        public float sat = 1;               // 기본 채도
        public float res = 1;               // 후처리 해상도(화면 대비)
        public float ppu = 100;             // 그림 크기: 1U = 몇 px(MFS 스프라이트 Pixels Per Unit 과 같게). 캔버스 크기와 상관없이 픽셀 크기가 같음
        public static float Ppu => Mathf.Max(1f, F.ppu);
        public bool flipY;                  // 효과 중심이 위아래로 뒤집혀 보이면 켬(그래픽 장치에 따라)
        // MFS 화면(URP): 결투 그림 + 이펙트를 게임과 같은 URP 카메라 설정으로(볼륨 · 글로벌 라이트 2D 를 게임 코드 그대로)
        public bool mfs = true;             // 켬 = URP 카메라로 그림
        public bool volume = true;          // 볼륨(후처리: Bloom · 톤매핑 · 컬러 그레이딩)
        public bool light = true;           // 글로벌 라이트 2D(무대 판이 빛을 받음)
        public string charLayer = "";       // 무대 판(캐릭터 · 배경)의 정렬 레이어(비우면 짐작)
        public string fxLayer = "";         // 킷이 만드는 이펙트(그림 · 잔상 · 조각)의 정렬 레이어
        public bool stageFlip;              // 무대 판이 위아래 뒤집혀 보이면 켬(그래픽 장치에 따라)

        static PostSettings f;
        public static int Version { get; private set; }
        public static string FilePath => Path.Combine(ArtLib.Dir, "post.json");

        public static PostSettings F
        {
            get
            {
                if (f != null) return f;
                f = new PostSettings();
                try { if (File.Exists(FilePath)) f = JsonUtility.FromJson<PostSettings>(File.ReadAllText(FilePath)) ?? new PostSettings(); }
                catch (Exception e) { Debug.LogWarning("[Mori] post.json 읽기 실패: " + e.Message); }
                return f;
            }
        }

        public static void Save()
        {
            Version++;
            try { Directory.CreateDirectory(ArtLib.Dir); KitBackup.Before(FilePath); File.WriteAllText(FilePath, JsonUtility.ToJson(F, true)); }
            catch (Exception e) { Debug.LogWarning("[Mori] post.json 저장 실패: " + e.Message); }
        }
    }
}
