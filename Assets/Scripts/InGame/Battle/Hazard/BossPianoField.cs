using System.Collections.Generic;
using InGame.Battle.Feel;
using InGame.Battle.View;
using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle.Hazard
{
    /// <summary>
    /// 피아노 건반 물결 (mori-kit 보스 1장 연속 대지 올리기). 결투장 바닥 전체가 건반이 되어 정한 박 동안 박에 맞춰 파도처럼 계속 오르내린다.
    ///  · 잔물결: 건반이 늘 조금 떠 있고, 한 마디에 한 바퀴씩 옆으로 흐르며 잔잔하게 출렁인다
    ///  · 큰 파도: 마디마다(파도 간격) 플레이어 발밑 건반이 박에 맞춰 꼭대기에 닿도록 부드럽게 솟고, 옆 건반이 차례로 낮게 따라 솟았다가 가라앉는다
    ///  · 천장 기둥: 큰 파도가 지나간 뒤 같은 순서로 발밑 건반부터 하나 건너 하나씩 찍는다 — 바로 옆 건반으로 비키면 산다
    /// 높이는 시각으로만 정해지므로(박 시계) 미리 계산할 수 있다. 건반은 단단한 발판(Map 태그, Kinematic)이라 위에 선 몸을 같이 밀어 올린다.
    /// 맵이 바뀌어 있으면(바닥 좁히기 · 천장 좁히기 · 대지 올리기) 건반은 바뀐 바닥 위에 서고, 천장과의 남은 틈에 맞춰 낮게 물결치며, 천장 기둥도 바뀐 천장에서 찍는다.
    /// 한 번에 하나만 있다. 이미 있으면 끝나는 시각만 늘린다
    /// </summary>
    public class BossPianoField : MonoBehaviour
    {
        #region Types
        private class Key
        {
            public Rigidbody2D Body;
            public SpriteRenderer View;
            public float X;
            public bool Black;
            //지금 이 건반이 딛고 선 바닥 높이 (좁히기 · 대지 올리기로 바뀐 바닥 윗면)
            public float Floor;
        }

        private struct Wave
        {
            public int Center;
            public float CrestTime;
            public bool Sounded;
        }

        private struct PendingSpike
        {
            public float X;
            public float SpawnTime;
            public float StrikeTime;
        }
        #endregion

        #region Fields

        private readonly List<Key> _keys = new();
        private readonly List<Wave> _waves = new();
        private readonly List<PendingSpike> _spikes = new();
        private InGameContext _gameContext;
        private ObjectContext _owner;
        private Transform _target;
        //원래 바닥 · 천장 (움직이지 않는 맵). 지금 바닥 · 천장은 지형 덩어리를 보고 매 스텝 다시 잰다
        private float _floorY, _ceilingY;
        //건반 몸통 높이 (가장 높이 솟을 때 + 여유). 바닥 아래에 숨은 부분은 맵과 겹쳐 보이지 않는다
        private float _bodyHeight;
        private float _startTime;
        //이 시각부터 가라앉기 시작한다
        private float _endTime;
        private float _waveBeats;
        private double _nextCrestBeat;
        #endregion

        #region Init
        private void Init(InGameContext gameContext, ObjectContext owner, Transform target, float x0, float x1, float floorY, float ceilingY, float endTime, float waveBeats)
        {
            _gameContext = gameContext;
            _owner = owner;
            _target = target;
            _floorY = floorY;
            _ceilingY = ceilingY;
            _startTime = Time.time;
            _endTime = endTime;
            _waveBeats = Mathf.Max(1f, waveBeats);
            _bodyHeight = BossPianoBaseHeight + BossPianoAmbientHeight + BossPianoHeight + 1f;

            //첫 큰 파도: 나타나기 · 예고 · 솟기가 끝난 뒤 첫 파도 간격 박(마디 첫 박)에 꼭대기
            double earliest = gameContext.Battle.Beat.Now + BossPianoIntroBeats + BossPianoLeadBeats + BossPianoRiseBeats;
            _nextCrestBeat = System.Math.Ceiling(earliest / _waveBeats - 1e-9) * _waveBeats;

            float left = Mathf.Min(x0, x1), right = Mathf.Max(x0, x1);
            int count = Mathf.Max(1, Mathf.FloorToInt((right - left) / BossPianoKeyWidth));
            float start = (left + right) * 0.5f - count * BossPianoKeyWidth * 0.5f + BossPianoKeyWidth * 0.5f;
            for (int i = 0; i < count; i++) CreateKey(start + i * BossPianoKeyWidth, (i & 1) != 0);

            //건반은 한 번에 하나만 돈다. 도는 중에 또 부르면 이 건반의 시간을 늘리도록 전투에 건다
            _gameContext.Battle.SetPianoField(this);
        }
        #endregion

        #region Public
        /// <summary>
        /// x0 ~ x1에 건반을 깔고 durationBeats 동안 물결친다. waveBeats마다 큰 파도. 이미 있으면 끝나는 시각만 늘린다
        /// </summary>
        public static BossPianoField Begin(InGameContext gameContext, ObjectContext owner, Transform target, float x0, float x1, float floorY, float ceilingY, float durationBeats, float waveBeats)
        {
            float endTime = Time.time + Beats(durationBeats);
            var active = gameContext.Battle.PianoField;
            if (active != null)
            {
                active._endTime = Mathf.Max(active._endTime, endTime);
                return active;
            }

            var go = new GameObject("BossPianoField");
            var field = go.AddComponent<BossPianoField>();
            field.Init(gameContext, owner, target, x0, x1, floorY, ceilingY, endTime, waveBeats);
            return field;
        }
        #endregion

        #region LifeCycle
        private void FixedUpdate()
        {
            float time = Time.time;
            //보스가 사라지면(전투 끝) 바로 가라앉는다
            if (_owner == null && _endTime > time) _endTime = time;
            if (time >= _endTime + Beats(BossPianoOutroBeats))
            {
                Destroy(gameObject);
                return;
            }

            ScheduleWaves(time);
            SpawnSpikes(time);

            for (int i = 0; i < _keys.Count; i++)
            {
                var key = _keys[i];
                key.Floor = _gameContext.Battle.GetFloorTop(key.X, _floorY);
                float height = GetHeight(i, time, out _) * GetRoomScale(key.X, key.Floor);
                key.Body.MovePosition(new Vector2(key.X, key.Floor + height - _bodyHeight * 0.5f));
            }

            //큰 파도가 꼭대기에 닿는 순간 소리
            for (int i = 0; i < _waves.Count; i++)
            {
                var wave = _waves[i];
                if (wave.Sounded || time < wave.CrestTime) continue;
                wave.Sounded = true;
                _waves[i] = wave;
                _gameContext.Battle.PlaySound(BattleSynth.SfxGate, BossPianoSfxVolume, BossPianoSfxPitch);
            }
            //다 지나간 파도는 뺀다
            float waveLife = Beats(BossPianoHoldBeats + BossPianoFallBeats + BossPianoRippleBeats * _keys.Count);
            _waves.RemoveAll(wave => time > wave.CrestTime + waveLife);
        }

        //그림은 보간된 몸통 위치를 따라 바닥 위로 나온 부분만 그린다 (물리 스텝 사이에도 매끄럽게)
        private void LateUpdate()
        {
            float time = Time.time;
            for (int i = 0; i < _keys.Count; i++)
            {
                var key = _keys[i];
                float top = key.Body.transform.position.y + _bodyHeight * 0.5f;
                float shown = Mathf.Max(0.001f, top - key.Floor);
                float width = BossPianoKeyWidth - BossPianoKeyGap * 2f;
                key.View.transform.position = new Vector3(key.X, key.Floor + shown * 0.5f, 0f);
                key.View.transform.localScale = new Vector3(width, shown, 1f);
                GetHeight(i, time, out float glow);
                key.View.color = key.Black
                    ? Color.Lerp(BossPianoBlack, BossPianoBlackRising, glow)
                    : Color.Lerp(BossPianoWhite, BossPianoWhiteRising, glow);
            }
        }

        private void OnDestroy()
        {
            if (_gameContext != null && _gameContext.Battle.PianoField == this) _gameContext.Battle.SetPianoField(null);
        }
        #endregion

        #region Private
        private void CreateKey(float x, bool black)
        {
            var go = new GameObject("PianoKey");
            go.tag = TagMap;
            go.transform.SetParent(transform, false);
            go.transform.position = new Vector3(x, _floorY - _bodyHeight * 0.5f, 0f);
            var body = go.AddComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;
            body.position = go.transform.position;
            //건반 사이에 틈이 없게 몸통은 폭을 꽉 채우고, 모서리를 둥글게 해서 조금 높은 옆 건반으로 걸어 넘어간다
            var box = go.AddComponent<BoxCollider2D>();
            box.edgeRadius = BossPianoKeyEdgeRadius;
            box.size = new Vector2(BossPianoKeyWidth - BossPianoKeyEdgeRadius * 2f, _bodyHeight - BossPianoKeyEdgeRadius * 2f);

            var view = new GameObject("PianoKeyView");
            view.transform.SetParent(transform, false);
            var renderer = view.AddComponent<SpriteRenderer>();
            renderer.sprite = BattleSprite.White;
            renderer.sortingOrder = SortingOrderObject + 900;
            view.transform.localScale = Vector3.zero;

            _keys.Add(new Key { Body = body, View = renderer, X = x, Black = black, Floor = _floorY });
        }

        //다음 큰 파도의 예고 시각이 오면 그때 플레이어 발밑 건반을 가운데로 정하고 천장 기둥을 예약한다
        private void ScheduleWaves(float time)
        {
            while (true)
            {
                float crestTime = _gameContext.Battle.Beat.TimeOf(_nextCrestBeat);
                float decideTime = crestTime - Beats(BossPianoRiseBeats + BossPianoLeadBeats);
                if (time < decideTime) return;
                //가라앉기 전에 다 솟지 못할 파도는 내지 않는다
                if (crestTime + Beats(BossPianoHoldBeats) > _endTime) return;
                _nextCrestBeat += _waveBeats;
                if (_owner == null || _keys.Count == 0) continue;

                int center = FindKeyIndex(_target != null ? _target.position.x : _keys[_keys.Count / 2].X);
                _waves.Add(new Wave { Center = center, CrestTime = crestTime });

                //천장 기둥: 발밑 건반부터 하나 건너 하나씩, 그 건반 꼭대기 뒤에 찍는다
                for (int i = 0; i < _keys.Count; i++)
                {
                    int ring = Mathf.Abs(i - center);
                    if (ring % 2 != 0) continue;
                    float strike = crestTime + Beats(ring * BossPianoRippleBeats + BossPianoSpikeAfterBeats);
                    if (strike > _endTime) continue;
                    _spikes.Add(new PendingSpike { X = _keys[i].X, StrikeTime = strike, SpawnTime = strike - Beats(BossPianoSpikeTelegraphBeats) });
                }
            }
        }

        private void SpawnSpikes(float time)
        {
            for (int i = _spikes.Count - 1; i >= 0; i--)
            {
                var spike = _spikes[i];
                if (time < spike.SpawnTime) continue;
                _spikes.RemoveAt(i);
                if (_owner == null) continue;
                //지금 천장(내려온 천장 덩어리 포함)에서 찍는 순간의 건반 윗면까지 내려온다
                float floor = _gameContext.Battle.GetFloorTop(spike.X, _floorY);
                float ceiling = _gameContext.Battle.GetCeilingBottom(spike.X, _ceilingY);
                float top = floor + GetHeight(FindKeyIndex(spike.X), spike.StrikeTime, out _) * GetRoomScale(spike.X, floor);
                float length = ceiling - top;
                if (length < 0.5f) continue;
                BossSpike.Spawn(_gameContext, _owner, spike.X, BossPianoKeyWidth * 0.45f, ceiling, length, false, spike.StrikeTime);
            }
        }

        //건반 index의 그 시각 높이(바닥 위 칸). glow = 큰 파도가 얼마나 올라와 있는지(0 ~ 1, 그림 색)
        private float GetHeight(int index, float time, out float glow)
        {
            //나타나기 · 사라지기
            float appear = Smooth((time - _startTime) / Beats(BossPianoIntroBeats));
            float vanish = Smooth(1f - (time - _endTime) / Beats(BossPianoOutroBeats));
            float presence = Mathf.Min(appear, vanish);

            //잔물결: 한 마디에 한 바퀴, 옆 건반마다 조금씩 늦게 — 오른쪽으로 흐른다
            float beat = (float)((time - _gameContext.Battle.Beat.TimeOf(0)) / BeatSeconds);
            float phase = beat / BossPianoAmbientBeats * Mathf.PI * 2f - index * BossPianoAmbientPhase;
            float ambient = BossPianoBaseHeight + BossPianoAmbientHeight * (0.5f + 0.5f * Mathf.Sin(phase));

            //큰 파도: 가운데에서 멀수록 늦고 낮게
            float wave = 0f;
            glow = 0f;
            foreach (var w in _waves)
            {
                int ring = Mathf.Abs(index - w.Center);
                float peak = Mathf.Max(BossPianoMinHeight, BossPianoHeight * Mathf.Pow(BossPianoFalloff, ring));
                float envelope = GetEnvelope(time - (w.CrestTime + Beats(ring * BossPianoRippleBeats)));
                wave += peak * envelope;
                glow = Mathf.Max(glow, envelope);
            }
            wave = Mathf.Min(wave, BossPianoHeight);
            glow *= presence;
            return (ambient + wave) * presence;
        }

        //천장과의 남은 틈에 맞춘 높이 배율 (0 ~ 1). 가장 높이 솟아도 위에 몸이 들어갈 틈(BossPianoMinRoom)은 남긴다
        private float GetRoomScale(float x, float floor)
        {
            float room = _gameContext.Battle.GetCeilingBottom(x, _ceilingY) - floor - BossPianoMinRoom;
            float tallest = BossPianoBaseHeight + BossPianoAmbientHeight + BossPianoHeight;
            return Mathf.Clamp01(room / tallest);
        }

        //꼭대기 시각에서 tau초 떨어졌을 때 얼마나 솟아 있는지 (0 ~ 1). 솟기 · 가라앉기 모두 코사인으로 부드럽게
        private static float GetEnvelope(float tau)
        {
            float rise = Beats(BossPianoRiseBeats), hold = Beats(BossPianoHoldBeats), fall = Beats(BossPianoFallBeats);
            if (tau <= -rise) return 0f;
            if (tau < 0f) return 0.5f - 0.5f * Mathf.Cos(Mathf.PI * (tau + rise) / rise);
            if (tau < hold) return 1f;
            if (tau < hold + fall) return 0.5f + 0.5f * Mathf.Cos(Mathf.PI * (tau - hold) / fall);
            return 0f;
        }

        private int FindKeyIndex(float x)
        {
            int best = 0;
            float bestDistance = float.MaxValue;
            for (int i = 0; i < _keys.Count; i++)
            {
                float distance = Mathf.Abs(_keys[i].X - x);
                if (distance >= bestDistance) continue;
                bestDistance = distance;
                best = i;
            }
            return best;
        }

        private static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        private static float Beats(float beats) => beats * BeatSeconds;
        #endregion
    }
}
