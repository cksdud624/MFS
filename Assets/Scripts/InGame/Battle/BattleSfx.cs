using UnityEngine;

namespace InGame.Battle
{
    /// <summary>
    /// 전투 효과음을 튼다 (mori-kit 결투의 효과음 규칙). 소리는 BattleSynth가 코드로 만든 것이다.
    /// 플레이어 동작은 드럼이다 (공격 스네어 · 카운터 크래시 · 대시 탐 · 점프 킥). 박에 맞으면 또렷하게, 엇박이면 작게 + 먹먹한 ‘툭’.
    /// 소리 여러 개가 겹쳐 나도록 AudioSource를 몇 개 돌려 쓴다. 처음 부를 때 스스로 만들어지고, 듣는 쪽(AudioListener)이 없으면 메인 카메라에 단다
    /// </summary>
    public class BattleSfx : MonoBehaviour
    {
        #region Fields
        private const int SourceCount = 12;
        //전체 효과음 크기 (테이블로 차후 관리해야하는 부분)
        public const float MasterVolume = 0.8f;

        private static BattleSfx _instance;
        private AudioSource[] _sources;
        private int _next;
        //예약 재생 전용 (PlayScheduled는 소리 하나를 통째로 맡으므로 따로 둔다)
        private const int ScheduledCount = 4;
        private AudioSource[] _scheduled;
        private int _nextScheduled;
        #endregion

        #region Public
        public static void Play(AudioClip clip, float volume = 1f, float pitch = 1f)
        {
            if (clip == null) return;
            var sfx = Ensure();
            var source = sfx._sources[sfx._next];
            sfx._next = (sfx._next + 1) % sfx._sources.Length;
            source.pitch = pitch;
            source.PlayOneShot(clip, volume * MasterVolume);
        }

        /// <summary>
        /// 그 시각(Time.time)에 정확히 울린다 (오디오 예약 재생. 물리 · 화면 주기에 끌려가지 않는다). 이미 지났으면 바로 튼다.
        /// 박 맞추기의 맞는 소리에 쓴다
        /// </summary>
        public static void PlayAt(AudioClip clip, float volume, float pitch, float gameTime)
        {
            if (clip == null) return;
            float wait = gameTime - Time.time;
            if (wait <= 0.002f)
            {
                Play(clip, volume, pitch);
                return;
            }
            var sfx = Ensure();
            var source = sfx._scheduled[sfx._nextScheduled];
            sfx._nextScheduled = (sfx._nextScheduled + 1) % sfx._scheduled.Length;
            source.clip = clip;
            source.volume = volume * MasterVolume;
            source.pitch = pitch;
            float scale = Time.timeScale > 0.01f ? Time.timeScale : 1f;
            source.PlayScheduled(AudioSettings.dspTime + wait / scale);
        }

        /// <summary>플레이어 동작 드럼. 0 공격 · 1 카운터 · 2 대시 · 3 점프</summary>
        public static void Drum(int action, bool onBeat)
        {
            var clip = action switch
            {
                0 => BattleSynth.DrumSnare,
                1 => BattleSynth.DrumCrash,
                2 => BattleSynth.DrumTom,
                _ => BattleSynth.DrumKick,
            };
            if (onBeat) Play(clip, action == 3 ? 0.55f : 0.85f);
            else
            {
                Play(clip, 0.3f, 0.92f);
                Play(BattleSynth.DrumMute, 0.5f);
            }
        }
        #endregion

        #region LifeCycle
        private static BattleSfx Ensure()
        {
            if (_instance != null) return _instance;
            _instance = new GameObject("BattleSfx").AddComponent<BattleSfx>();
            _instance._sources = new AudioSource[SourceCount];
            for (int i = 0; i < SourceCount; i++)
            {
                var source = _instance.gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                _instance._sources[i] = source;
            }
            _instance._scheduled = new AudioSource[ScheduledCount];
            for (int i = 0; i < ScheduledCount; i++)
            {
                var source = _instance.gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                source.spatialBlend = 0f;
                _instance._scheduled[i] = source;
            }
            if (FindAnyObjectByType<AudioListener>() == null)
            {
                var camera = Camera.main;
                (camera != null ? camera.gameObject : _instance.gameObject).AddComponent<AudioListener>();
            }
            return _instance;
        }

        private void OnDestroy()
        {
            if (_instance == this) _instance = null;
        }
        #endregion
    }
}
