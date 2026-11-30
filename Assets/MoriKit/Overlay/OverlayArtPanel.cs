#if UNITY_EDITOR
using Mori.Client;
using UnityEngine;
using UnityEngine.UIElements;
using GD = Common.GameDefine;

namespace Mori.Overlay
{
    /// <summary>
    /// 그림 작업 창 (2026/11/30, 킷 재정비 6단계): 킷 그림(PSD)과 게임을 잇는다. 에디터에서만 쓴다(킷 그림 도구가 에디터 전용).
    ///  · 압축 패턴 그림: 킷 그림 boss-compress-front / boss-compress-back 의 상태와 게임 폴더(Resources/BossHiRes)의 상태를 보여 주고 내보낸다
    ///  · 자동 반영: 켜 두면 PSD 를 포토샵 등에서 저장할 때마다(킷이 다시 읽으면) 1초 뒤 게임 폴더로 내보낸다 → 다음 압축 패턴부터 새 그림
    ///  · 도트 작업실: 킷 작업실(도트 편집기)을 게임 위에 열고 숨긴다(F10 과 같다)
    /// 킷 그림 라이브러리(ArtLib)는 작업실이 떠 있지 않아도 이 창이 직접 살핀다
    /// </summary>
    public sealed class OverlayArtPanel : OverlayPanel
    {
        private const string PrefAuto = "MFS.Overlay.Art.Auto";
        private static readonly (string key, string folder, string label)[] Slots =
        {
            ("boss-compress-front", GD.SpecCompressFrontImagePath, "근경"),
            ("boss-compress-back", GD.SpecCompressBackImagePath, "원경"),
        };

        public override string Id => "art";
        public override string Title => "그림 작업";
        public override int Order => 50;
        public override Rect DefaultRect => new Rect(1060f, 120f, 500f, 560f);

        private Label _slotsText, _status;
        private Button _autoButton;
        private bool _auto;
        private int _seenVersion = -1;
        private readonly ArtLib.Anim[] _seenAnims = new ArtLib.Anim[2];
        private float _exportAt = -1f, _nextInfo;

        public override void Build(VisualElement body)
        {
            _auto = PlayerPrefs.GetInt(PrefAuto, 0) == 1;

            var compress = OverlayUi.Section(body, "압축 패턴 그림");
            _slotsText = OverlayUi.Label("", "mo-text mo-text--wrap");
            compress.Add(_slotsText);
            var row = new VisualElement();
            row.AddToClassList("mo-wrap-row");
            row.Add(OverlayUi.Button("지금 내보내기", Export));
            _autoButton = OverlayUi.Button("", ToggleAuto);
            row.Add(_autoButton);
            row.Add(OverlayUi.Button("PSD 폴더 열기", () => UnityEditor.EditorUtility.RevealInFinder(ArtLib.Dir)));
            compress.Add(row);
            compress.Add(OverlayUi.Label("킷 그림 폴더(Data~/Fight)에 boss-compress-front.psd(근경) · boss-compress-back.psd(원경)으로 저장하면 돼요. 작업실 도트 편집기 그림 목록의 boss-compress-front / back 을 열어 그리면 돼요(처음 열면 지금 게임 그림이 첫 컷). 편집기의 ‘게임에 넣기’ 로도 넣을 수 있어요.", "mo-text mo-text--quiet mo-text--wrap"));

            var workshop = OverlayUi.Section(body, "도트 작업실");
            var row2 = new VisualElement();
            row2.AddToClassList("mo-wrap-row");
            row2.Add(OverlayUi.Button("작업실 열기 · 숨기기", ToggleWorkshop));
            row2.Add(OverlayUi.Button("메인 애니메이션으로 내보내기", () => SetStatus(MainClipExport.Export())));
            workshop.Add(row2);
            workshop.Add(OverlayUi.Label("작업실은 게임 화면 전체를 덮어요. F10 으로도 숨기고 다시 열어요. 애니메이션 내보내기는 메인 클립을 고쳐 쓰고, 고치기 전 것은 킷 백업 폴더에 남겨요.", "mo-text mo-text--quiet mo-text--wrap"));

            _status = OverlayUi.Label("", "mo-text mo-text--quiet mo-text--wrap");
            body.Add(_status);
            RefreshAuto();
            RefreshInfo();
        }

        public override void Tick(float dt)
        {
            //작업실이 보이는 동안은 작업실이 그림을 살핀다. 없거나 숨겨 두었으면 여기서 살핀다
            if (KitRoot.Main == null || !KitRoot.Main.Visible) ArtLib.Tick(dt);

            if (_auto && ArtLib.Version != _seenVersion)
            {
                _seenVersion = ArtLib.Version;
                bool changed = false;
                for (int i = 0; i < Slots.Length; i++)
                {
                    var anim = ArtLib.Get(Slots[i].key);
                    if (ReferenceEquals(anim, _seenAnims[i])) continue;
                    _seenAnims[i] = anim;
                    if (anim != null) changed = true;
                }
                //저장이 이어질 수 있으니 1초 기다렸다 내보낸다
                if (changed) _exportAt = Time.unscaledTime + 1f;
            }
            if (_exportAt > 0f && Time.unscaledTime >= _exportAt)
            {
                _exportAt = -1f;
                Export();
            }
            if (Time.unscaledTime >= _nextInfo)
            {
                _nextInfo = Time.unscaledTime + 1f;
                RefreshInfo();
            }
        }

        private void Export()
        {
            //킷 컷 길이를 메인 초당 프레임(압축 그림 설정)에 맞춰 펼쳐 내보낸다
            SetStatus(BossArtExport.Export(InGame.Battle.BossCompressSweepSettings.Load().Fps));
            RefreshInfo();
        }

        private void ToggleAuto()
        {
            _auto = !_auto;
            PlayerPrefs.SetInt(PrefAuto, _auto ? 1 : 0);
            //켤 때의 그림은 기준으로만 삼는다 (켜자마자 덮어쓰지 않게)
            _seenVersion = ArtLib.Version;
            for (int i = 0; i < Slots.Length; i++) _seenAnims[i] = ArtLib.Get(Slots[i].key);
            RefreshAuto();
        }

        private void RefreshAuto()
        {
            _autoButton.text = _auto ? "자동 반영 켜짐" : "자동 반영 꺼짐";
            _autoButton.EnableInClassList("mo-btn--on", _auto);
        }

        private void RefreshInfo()
        {
            if (_slotsText == null) return;
            var lines = new System.Collections.Generic.List<string>();
            foreach (var (key, folder, label) in Slots)
            {
                var anim = ArtLib.Get(key);
                string kit = anim != null && anim.Frames != null ? $"킷 {anim.Frames.Length}컷 {anim.W}×{anim.H}" : "킷 그림 없음";
                var textures = Resources.LoadAll<Texture2D>(folder);
                string game = textures.Length > 0 ? $"게임 {textures.Length}장 {textures[0].width}×{textures[0].height}" : "게임 그림 없음";
                lines.Add($"{label} ({key}): {kit} · {game}");
            }
            if (!string.IsNullOrEmpty(ArtLib.LastError)) lines.Add($"그림 읽기 오류: {ArtLib.LastError}");
            _slotsText.text = string.Join("\n", lines);
        }

        private void ToggleWorkshop()
        {
            var kit = KitRoot.Main;
            if (kit == null)
            {
                var go = new GameObject("Mori Kit");
                UnityEngine.Object.DontDestroyOnLoad(go);
                go.AddComponent<KitRoot>();
                SetStatus("도트 작업실을 열었어요. F10 으로 숨기고 다시 열 수 있어요.");
                return;
            }
            kit.SetVisible(!kit.Visible);
        }

        private void SetStatus(string text)
        {
            if (_status != null) _status.text = text ?? "";
        }
    }
}
#endif
