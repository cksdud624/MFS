using InGame.Battle.Beat;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle.View
{
    //표식 층: 캐릭터 둘레의 예고와 상태 표시, 화면 아래의 박 점과 큰 스킬 게이지, 결투자 머리 위의 리듬 프레이즈 막대.
    //모양과 크기(px)는 mori-kit 결투 미리보기의 그리기를 그대로 옮긴 것이다
    public partial class BattleStageView
    {
        #region Private - Marks
        private void DrawMarks()
        {
            _marks.Clear();
            float time = Time.time;
            if (_boss != null && _bossTransform != null) DrawBoss(time);
            if (_player != null && _playerTransform != null)
            {
                DrawPlayer(time);
                DrawMetronome();
            }
            DrawOverdrive(time);
            DrawPhrase(time);
            _marks.Commit();
        }

        //결투자 머리 위: 리듬 프레이즈 막대 (반박 칸, 음표 종류별 색). 부르기 땐 지나간 음표가 켜지고, 받기 땐 다가오는 음표가 밝고 결과(받아넘김 금빛, 맞음 빨강)가 남는다.
        //지금 칸을 지나는 커서는 부르기 때 흰색, 받기 때 금빛이다. 두 마디면 가운데에 마디 줄을 긋는다
        private void DrawPhrase(float time)
        {
            var phrase = _battle.Phrase;
            if (!phrase.Active || phrase.Boss == null) return;
            if (!TryGetScreenPoint(phrase.Boss.position + Vector3.up * (CueThreatHeight + 1.7f), out var anchor)) return;
            string notes = phrase.Notes;
            int cells = notes.Length;
            if (cells == 0) return;

            const float cellWidth = 16f, gap = 4f, height = 12f;
            float total = cells * cellWidth + (cells - 1) * gap;
            var left = new Vector2(anchor.x - total * 0.5f, anchor.y - height * 0.5f);
            bool responding = time >= phrase.ResponseStart;
            float start = responding ? phrase.ResponseStart : phrase.CallStart;
            float progress = (time - start) / phrase.CellSeconds;
            var results = phrase.Results;

            //바탕
            _marks.FillRect(left - new Vector2(6f, 5f), total + 12f, height + 10f, new Color(0f, 0f, 0f, 0.6f));
            for (int i = 0; i < cells; i++)
            {
                var at = left + new Vector2(i * (cellWidth + gap), 0f);
                char note = notes[i];
                if (note == '.')
                {
                    _marks.FillRect(at + new Vector2(cellWidth * 0.5f - 2f, height * 0.5f - 2f), 4f, 4f, new Color(1f, 1f, 1f, 0.12f));
                    continue;
                }
                //명세서 패턴의 박 막대: c 차징(금빛), s 회전 베기, k와 K 결투자 카운터 어택(보라)
                var color = note switch
                {
                    'j' => StageColorJump,
                    'd' => StageColorDash,
                    'c' => StageColorGold,
                    'k' or 'K' => StageColorStance,
                    _ => StageColorCounter,
                };
                bool heavy = note == 'X' || note == 'K';
                float grow = heavy ? 4f : 0f;
                var result = i < results.Length ? results[i] : BossPhraseState.Result.Pending;
                float alpha;
                if (!responding) alpha = progress >= i ? 1f : 0.35f;
                else if (result != BossPhraseState.Result.Pending) alpha = 1f;
                else alpha = Mathf.Abs(progress - i) < 1.5f ? 0.75f + 0.25f * Mathf.Sin(time * 30f) : 0.55f;
                if (result == BossPhraseState.Result.Perfect || result == BossPhraseState.Result.Parried) color = result == BossPhraseState.Result.Perfect ? StageColorGold : Color.white;
                else if (result == BossPhraseState.Result.Hit) color = StageColorHurt;
                _marks.FillRect(at - new Vector2(grow * 0.5f, grow * 0.5f), cellWidth + grow, height + grow, WithAlpha(color, alpha));
            }
            if (cells > 8)
            {
                float x = left.x + 8 * (cellWidth + gap) - gap * 0.5f;
                _marks.Line(new Vector2(x, left.y - 4f), new Vector2(x, left.y + height + 4f), 1.5f, new Color(1f, 1f, 1f, 0.5f));
            }
            if (progress >= -0.5f && progress <= cells)
            {
                float x = left.x + Mathf.Clamp(progress, 0f, cells) * (cellWidth + gap) + cellWidth * 0.5f;
                _marks.Line(new Vector2(x, left.y - 7f), new Vector2(x, left.y + height + 7f), 2.5f, responding ? StageColorGold : Color.white);
            }
        }

        //화면 아래 가운데(마디 박 점 위): 결투자의 큰 스킬 게이지. 다 차 갈수록 금빛 → 주황 → 빨강이고, 거의 다 차면 깜빡인다.
        //화면 밖에 떠 있는 결정과 핵은 화면 가장자리에 그쪽을 가리키는 삼각형으로 알린다
        private void DrawOverdrive(float time)
        {
            var quest = _battle.OverdriveQuest;
            if (quest == null) return;
            //큰 스킬이 꺼진 페이즈(OverdriveFromPhase 전)에는 게이지를 쓰지 않으므로 빈 틀도 그리지 않는다
            if (_boss == null || _boss.Phase < OverdriveFromPhase) return;
            var size = _marks.Size;
            if (size.x <= 0f) return;

            const float width = 300f, height = 10f;
            var left = new Vector2(size.x * 0.5f - width * 0.5f, size.y - 112f);
            float gauge = Mathf.Clamp01(quest.Gauge);
            //바탕: 어두운 칸에 밝은 테두리를 둘러 어떤 배경 위에서도 보이게 한다
            _marks.FillRect(left - new Vector2(2f, 2f), width + 4f, height + 4f, new Color(0f, 0f, 0f, 0.6f));
            _marks.StrokeRect(left - new Vector2(2f, 2f), width + 4f, height + 4f, 1.5f, new Color(1f, 1f, 1f, 0.35f));
            var color = gauge < 0.6f ? StageColorGold : gauge < 0.85f ? new Color(1f, 0.55f, 0.2f) : new Color(1f, 0.28f, 0.22f);
            float blink = quest.IsCasting ? 0.6f + 0.4f * Mathf.Sin(time * 14f) : gauge >= 0.85f ? 0.65f + 0.35f * Mathf.Sin(time * 10f) : 1f;
            if (gauge > 0.001f) _marks.FillRect(left, width * gauge, height, WithAlpha(color, blink));
            //4등분 눈금 (결정 하나가 약 1칸)
            for (int i = 1; i < 4; i++)
            {
                float x = left.x + width * i * 0.25f;
                _marks.Line(new Vector2(x, left.y), new Vector2(x, left.y + height), 1f, new Color(0f, 0f, 0f, 0.5f));
            }

            //화면 밖 결정과 핵의 방향
            const float margin = 28f;
            foreach (var shard in quest.Shards)
            {
                if (shard == null || !TryGetScreenPoint(shard.Position, out var at)) continue;
                if (at.x >= margin && at.x <= size.x - margin && at.y >= margin && at.y <= size.y - margin) continue;
                var clamped = new Vector2(Mathf.Clamp(at.x, margin, size.x - margin), Mathf.Clamp(at.y, margin, size.y - margin));
                var direction = (at - clamped).normalized;
                if (direction.sqrMagnitude < 0.01f) continue;
                var normal = new Vector2(-direction.y, direction.x);
                var shardColor = shard.IsCore ? OverdriveCoreColor : OverdriveShardColor;
                float pulse = 0.7f + 0.3f * Mathf.Sin(time * 8f);
                _marks.FillCircle(clamped, 11f, new Color(0f, 0f, 0f, 0.55f));
                _marks.FillTriangle(clamped + direction * 12f, clamped - direction * 6f + normal * 8f, clamped - direction * 6f - normal * 8f, WithAlpha(shardColor, pulse));
            }
        }

        private void DrawPlayer(float time)
        {
            if (!TryGetScreenPoint(_playerTransform.position, out var feet) || !TryGetScreenPoint(_playerTransform.position + Vector3.up * 1.4f, out var chest)) return;
            float unit = Mathf.Max(8f, Vector2.Distance(feet, chest) / 1.4f);
            //카운터 자세: 자홍 방패 고리. 카운터는 사방을 받으므로 둘레 전체에 두른다
            if (_player.IsCountering)
            {
                float pulse = 0.7f + 0.3f * Mathf.Sin(time * 40f);
                _marks.Ring(chest, 1.35f * unit, 12f, WithAlpha(StageColorCounter, 0.5f * pulse));
                _marks.Ring(chest, 1.35f * unit, 2.5f, WithAlpha(Color.white, 0.9f));
            }
            //스턴과 경직: 머리 위 도는 별
            if (_player.IsDamaged && TryGetScreenPoint(_playerTransform.position + Vector3.up * 2.9f, out var head))
                DrawStars(head, unit, time, StageColorHurt);
            DrawCounterTiming(chest, unit);
        }

        /// <summary>
        /// 카운터 타이밍 고리 (글자 없이): 결투자가 직접 치는 공격(근접, 낮은 공격, 돌진)이 오면 플레이어 둘레에 고리가 줄어들어
        /// 치는 순간 몸 둘레 목표 원에 딱 닿는다. 남은 시간이 CueCounterPressBeats 안이면 금빛으로 바뀐다. 이때 카운터를 누르면 받아낸다.
        /// 탄과 결투자 반격 자세는 카운터로 받는 공격이 아니므로 그리지 않는다
        /// </summary>
        private void DrawCounterTiming(Vector2 chest, float unit)
        {
            if (_player.IsDamaged || _bossTransform == null) return;
            if (!_battle.TryGetThreat(_bossTransform, out float left, out var kind)) return;
            if (kind is not (ThreatKind.Melee or ThreatKind.Low or ThreatKind.Charge)) return;

            float lead = BeatSeconds * CueThreatShowBeats;
            float k = Mathf.Clamp01(left / lead);
            float target = 1.35f * unit;
            float radius = target * (1f + 2.2f * k);
            bool press = left <= BeatSeconds * CueCounterPressBeats;
            var color = press ? StageColorGold : KindColor(kind);
            //목표 원 (몸 둘레)
            _marks.Ring(chest, target, 2f, WithAlpha(color, press ? 0.6f : 0.3f));
            //누를 때는 목표 원이 금빛으로 빛난다
            if (press) _marks.Ring(chest, target, 12f, WithAlpha(StageColorGold, 0.28f + 0.2f * (1f - Mathf.Clamp01(left / (BeatSeconds * CueCounterPressBeats)))));
            //줄어드는 고리
            if (left >= 0f) _marks.Ring(chest, Mathf.Max(target, radius), press ? 4f : 3f, WithAlpha(color, 0.95f));
        }

        private void DrawBoss(float time)
        {
            if (!TryGetScreenPoint(_bossTransform.position, out var feet) || !TryGetScreenPoint(_bossTransform.position + Vector3.up * 1.4f, out var chest)) return;
            float unit = Mathf.Max(8f, Vector2.Distance(feet, chest) / 1.4f);
            DrawBossMove(feet, chest, unit, time);

            //예고: 뒤 빛(종류 색). 칠 때가 가까울수록 진하고 크다
            bool threat = _battle.TryGetThreat(_bossTransform, out float left, out var kind);
            float telegraph = BeatSeconds * CueThreatShowBeats;
            float wind = threat ? Mathf.Clamp01(1f - left / telegraph) : 0f;
            var color = KindColor(kind);
            if (_boss.IsCountering)
            {
                color = StageColorStance;
                wind = 1f;
            }
            if (wind > 0f)
                _marks.FillEllipse(chest, 1.2f * unit * (0.8f + 0.3f * wind), 1.4f * unit * (0.8f + 0.3f * wind), WithAlpha(color, 0.10f + 0.22f * wind));

            //무적: 금빛 고리 두 겹이 맥동한다 (맵 패턴 체공)
            if (_boss.IsInvincible)
            {
                float pulse = 0.6f + 0.4f * Mathf.Sin(time * 6f);
                _marks.Ring(chest, 1.6f * unit, 16f, new Color(1f, 0.85f, 0.4f, 0.35f * pulse));
                _marks.Ring(chest, 1.6f * unit, 2.5f, WithAlpha(Color.white, 0.8f));
            }
            //카운터 자세: 보라 방패 고리가 맥동한다 (때리면 반격당함)
            if (_boss.IsCountering)
            {
                float pulse = 0.6f + 0.4f * Mathf.Sin(time * 18f);
                _marks.Ring(chest, 1.5f * unit, 14f, WithAlpha(StageColorStance, 0.55f * pulse));
                _marks.Ring(chest, 1.5f * unit, 3f, WithAlpha(Color.white, 0.85f));
            }
            //경직: 머리 위 도는 금빛 별
            if (_boss.IsDamaged && TryGetScreenPoint(_bossTransform.position + Vector3.up * 3.0f, out var head))
                DrawStars(head, unit, time, new Color(1f, 0.9f, 0.4f));

            //예고 표식: 종류 표식, 박 점(남은 박), 박마다 줄어드는 원
            if ((threat || _boss.IsCountering) && !_boss.IsDamaged && TryGetScreenPoint(_bossTransform.position + Vector3.up * CueThreatHeight, out var top))
            {
                bool stance = kind == ThreatKind.Counter || _boss.IsCountering;
                const float size = 1f;
                DrawGlyph(top, kind, stance, color, 0.6f + 0.4f * wind, size);
                float leftBeats = threat ? left / BeatSeconds : 0f;
                int total = Mathf.Clamp(Mathf.CeilToInt(leftBeats - 1e-4f), 2, 8);
                int lit = Mathf.Clamp(total - Mathf.CeilToInt(leftBeats - 1e-4f), 0, total);
                for (int i = 0; i < total; i++)
                {
                    bool on = lit > i;
                    var dot = top + new Vector2((i - (total - 1) * 0.5f) * 18f * size, -36f * size);
                    _marks.FillCircle(dot, (on ? 6f : 5f) * size, on ? color : WithAlpha(color, 0.25f));
                }
                float k = Mathf.Clamp01(leftBeats / Mathf.Max(total, CueThreatShowBeats));
                _marks.Ring(top, (26f + 84f * k) * size, 2f + 3f * wind, WithAlpha(color, 0.4f + 0.6f * wind));
                _marks.Ring(top, 26f * size, 2f, WithAlpha(Color.white, 0.35f + 0.5f * wind));
            }

            //크래시 타이밍 링: 결투자 카운터 공격 순간에 몸 둘레 목표 원에 딱 닿게 좁혀 온다 (굿 창 동안 금빛)
            if (_battle.TryGetCrashRing(_bossTransform, out float ringLeft))
            {
                float lead = CrashRingLeadBeats * BeatSeconds, window = CrashGoodBeats * BeatSeconds;
                if (ringLeft <= lead && ringLeft >= -window)
                {
                    float target = Mathf.Max(8f, 1.3f * unit);
                    float radius = Mathf.Lerp(target * CrashRingSize, target, Mathf.Clamp01(1f - ringLeft / lead));
                    bool inWindow = Mathf.Abs(ringLeft) <= window;
                    _marks.Ring(chest, target, 2f, WithAlpha(StageColorStance, 0.35f));
                    if (inWindow) _marks.Ring(chest, target, 10f, WithAlpha(StageColorGold, 0.35f));
                    _marks.Ring(chest, Mathf.Max(target, radius), inWindow ? 4f : 3f, WithAlpha(inWindow ? StageColorGold : StageColorStance, 0.95f));
                }
            }

            //결투자 반격 횟수: 발밑 마름모 (채움은 쓸 수 있다는 뜻)
            int caps = CounterMaxStack;
            for (int i = 0; i < caps; i++)
            {
                var dot = feet + new Vector2((i - (caps - 1) * 0.5f) * 0.45f * unit, 0.35f * unit);
                bool on = _boss.CounterStack >= i + 1;
                _marks.FillQuad(dot + new Vector2(0f, -6f), dot + new Vector2(5f, 0f), dot + new Vector2(0f, 6f), dot + new Vector2(-5f, 0f),
                    WithAlpha(StageColorStance, on ? 0.9f : 0.15f));
            }
        }

        //화면 아래 가운데: 마디 박 점. 지금 박이 켜지고 박이 오는 순간 커진다 (박에 맞춘 공격은 추가 데미지)
        private void DrawMetronome()
        {
            var size = _marks.Size;
            if (size.x <= 0f) return;
            double now = _battle.Beat.Now;
            float phase = (float)(now - System.Math.Floor(now));
            float pulse = Mathf.Pow(Mathf.Clamp01(1f - phase * 4f), 3f);
            int beatInBar = (((int)System.Math.Floor(now)) % 4 + 4) % 4;
            for (int i = 0; i < 4; i++)
            {
                var center = new Vector2(size.x * 0.5f + (i - 1.5f) * 26f, size.y - 78f);
                bool current = i == beatInBar;
                float radius = current ? 6f + 4f * pulse : 4f;
                var color = i == 0 ? StageColorGold : new Color(0.75f, 0.85f, 1f);
                _marks.FillCircle(center, radius, WithAlpha(color, current ? 0.6f + 0.4f * pulse : 0.25f));
            }
        }

        /// <summary>
        /// 결투자 기술 단계 표시 (애니메이션이 생길 때까지 임시. 글자 없이).
        /// 예고는 몸에 대응법 색이 아래부터 차오르고, 타격은 흰 번쩍(TickBossMovePhase)이고,
        /// 후딜(틈)은 몸이 어둡게 가라앉고 발밑 금빛 반원이 남은 틈만큼 줄어든다. 이때 때리면 더 들어간다
        /// </summary>
        private void DrawBossMove(Vector2 feet, Vector2 chest, float unit, float time)
        {
            var phase = _boss.MovePhase;
            float span = Mathf.Max(0.01f, _boss.MovePhaseEnd - _boss.MovePhaseStart);
            float k = Mathf.Clamp01((time - _boss.MovePhaseStart) / span);
            var body = new Vector2(chest.x, (feet.y + chest.y) * 0.5f - 0.3f * unit);
            float radiusX = 0.85f * unit, radiusY = 1.45f * unit;
            switch (phase)
            {
                case BossMovePhase.Windup:
                {
                    var color = KindColor(_boss.MoveKind);
                    //몸 전체에 옅게, 아래부터 차오르는 진한 부분(차오른 높이는 예고가 지난 만큼)
                    _marks.FillEllipse(body, radiusX, radiusY, WithAlpha(color, 0.12f + 0.2f * k));
                    float level = body.y + radiusY - 2f * radiusY * k;
                    FillEllipseBelow(body, radiusX, radiusY, level, WithAlpha(color, 0.35f + 0.25f * k));
                    //차오르는 끝 선
                    float half = radiusX * Mathf.Sqrt(Mathf.Max(0f, 1f - Mathf.Pow((level - body.y) / radiusY, 2f)));
                    _marks.Line(new Vector2(body.x - half, level), new Vector2(body.x + half, level), 2f, WithAlpha(Color.white, 0.5f + 0.4f * k));
                    break;
                }
                case BossMovePhase.Strike:
                    _marks.FillEllipse(body, radiusX * (1f + 0.25f * k), radiusY * (1f + 0.1f * k), WithAlpha(Color.white, 0.55f * (1f - k)));
                    break;
                case BossMovePhase.Recovery:
                {
                    if (time >= _boss.MovePhaseEnd) break;
                    //몸이 어둡게 가라앉는다
                    _marks.FillEllipse(body + new Vector2(0f, 0.15f * unit), radiusX, radiusY * 0.92f, new Color(0.02f, 0.02f, 0.05f, 0.42f));
                    //발밑 금빛 반원: 남은 틈만큼
                    float left = 1f - k;
                    _marks.Arc(feet, 1.15f * unit, 0f, 180f, 6f, WithAlpha(StageColorGold, 0.25f));
                    _marks.Arc(feet, 1.15f * unit, 90f - 90f * left, 90f + 90f * left, 4f, WithAlpha(StageColorGold, 0.95f));
                    break;
                }
            }
        }

        //타원의 level 아래 부분만 채운다 (화면 좌표라 아래가 +y)
        private void FillEllipseBelow(Vector2 center, float radiusX, float radiusY, float level, Color color)
        {
            const int segments = 24;
            float t = Mathf.Clamp((level - center.y) / radiusY, -1f, 1f);
            float from = Mathf.Asin(t);
            float to = Mathf.PI - from;
            _marks.BeginPath();
            for (int i = 0; i <= segments; i++)
            {
                float angle = Mathf.Lerp(from, to, (float)i / segments);
                _marks.AddPoint(center + new Vector2(Mathf.Cos(angle) * radiusX, Mathf.Sin(angle) * radiusY));
            }
            _marks.FillPath(color);
        }

        //결투자 기술이 치는 순간: 흰 고리와 불꽃 한 번
        private void TickBossMovePhase()
        {
            if (_boss == null || _bossTransform == null) return;
            var phase = _boss.MovePhase;
            if (phase == BossMovePhase.Strike && _lastMovePhase != BossMovePhase.Strike)
            {
                var chestWorld = _bossTransform.position + Vector3.up * 1.4f;
                Ring(chestWorld, Color.white, 10f, 80f, 0.2f, 4f);
                Sparks(chestWorld, KindColor(_boss.MoveKind), 10, _boss.Direction == Direction.Left ? 180f : 0f, 50f, 250f, 600f, 0.25f, 2.5f, true, 0f);
            }
            _lastMovePhase = phase;
        }

        //mori-kit Stars: 머리 위를 도는 점 셋
        private void DrawStars(Vector2 head, float unit, float time, Color color)
        {
            float scale = unit / 40f;
            for (int i = 0; i < 3; i++)
            {
                float angle = time * 6f + i * 2.09f;
                var point = head + new Vector2(Mathf.Cos(angle) * 22f * scale * 1.6f, Mathf.Sin(angle) * 6f * scale * 1.6f);
                _marks.FillCircle(point, Mathf.Max(3f, 4f * scale * 1.4f), color);
            }
        }

        //mori-kit Glyph: 근접은 마름모(카운터), 낮은 공격은 물결(점프), 탄은 점 셋(무빙), 돌진은 겹화살(대쉬), 반격 자세는 ✕(때리지 말기)
        private void DrawGlyph(Vector2 center, ThreatKind kind, bool stance, Color color, float alpha, float size)
        {
            var stroke = WithAlpha(color, alpha);
            float width = 4f * Mathf.Max(0.6f, size);
            if (stance)
            {
                _marks.Line(center + size * new Vector2(-12f, -12f), center + size * new Vector2(12f, 12f), width, stroke);
                _marks.Line(center + size * new Vector2(12f, -12f), center + size * new Vector2(-12f, 12f), width, stroke);
                return;
            }
            switch (kind)
            {
                case ThreatKind.Charge:
                    StrokeGlyph(center, size, width, stroke, new Vector2(-16f, -12f), new Vector2(-4f, 0f), new Vector2(-16f, 12f));
                    StrokeGlyph(center, size, width, stroke, new Vector2(0f, -12f), new Vector2(12f, 0f), new Vector2(0f, 12f));
                    break;
                case ThreatKind.Projectile:
                    for (int i = -1; i <= 1; i++) _marks.FillCircle(center + size * new Vector2(i * 12f, 0f), 5f * size, stroke);
                    break;
                case ThreatKind.Low:
                    _marks.BeginPath();
                    _marks.AddPoint(center + size * new Vector2(-18f, 4f));
                    for (int i = 1; i <= 6; i++) _marks.AddPoint(center + size * new Vector2(-18f + i * 6f, i % 2 == 0 ? 4f : -6f));
                    _marks.StrokePath(width, stroke, false);
                    break;
                default:
                {
                    var a = center + size * new Vector2(0f, -16f);
                    var b = center + size * new Vector2(14f, 0f);
                    var c = center + size * new Vector2(0f, 16f);
                    var d = center + size * new Vector2(-14f, 0f);
                    _marks.FillQuad(a, b, c, d, WithAlpha(color, alpha * 0.3f));
                    _marks.BeginPath();
                    _marks.AddPoint(a);
                    _marks.AddPoint(b);
                    _marks.AddPoint(c);
                    _marks.AddPoint(d);
                    _marks.StrokePath(width, stroke, true);
                    break;
                }
            }
        }

        //꺾인 선 하나(화살 모양)를 center 기준 오프셋 세 점으로 긋는다
        private void StrokeGlyph(Vector2 center, float size, float width, Color color, Vector2 a, Vector2 b, Vector2 c)
        {
            _marks.BeginPath();
            _marks.AddPoint(center + size * a);
            _marks.AddPoint(center + size * b);
            _marks.AddPoint(center + size * c);
            _marks.StrokePath(width, color, false);
        }

        //타격 종류 색은 대응 방법이다 (mori-kit KindColor): 근접(카운터) 자홍, 낮은 공격(점프) 연두, 탄(무빙) 청록, 돌진(대쉬) 금빛
        public static Color KindColor(ThreatKind kind) => kind switch
        {
            ThreatKind.Low => StageColorJump,
            ThreatKind.Projectile => StageColorAttack,
            ThreatKind.Charge => StageColorDash,
            ThreatKind.Counter => StageColorStance,
            _ => StageColorCounter,
        };
        #endregion
    }
}
