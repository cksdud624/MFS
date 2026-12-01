using InGame.Context;
using UnityEngine;
using static Common.GameDefine;

namespace InGame.Battle.Feel
{
    /// <summary>
    /// 전투 효과음을 튼다 (mori-kit 결투의 효과음 규칙). 소리는 BattleSynth가 코드로 만든 것이다.
    /// 플레이어 동작은 드럼이다 (공격 스네어 · 카운터 크래시 · 대시 탐 · 점프 킥). 박에 맞으면 또렷하게, 엇박이면 작게 + 먹먹한 ‘툭’.
    /// 소리 여러 개가 겹쳐 나도록 AudioSource를 몇 개 돌려 쓴다. 요청은 BattleContext로 받는다(PlaySound, PlaySoundAt, PlayDrum). GameController가 만들고 Init한다. 듣는 쪽(AudioListener)이 없으면 메인 카메라에 단다
    /// </summary>
    public class BattleSfx : MonoBehaviour
    {
        #region Fields
        private const int SourceCount = 12;

        private BattleContext _battle;
        private AudioSource[] _sources;
        private int _next;
        //예약 재생 전용 (PlayScheduled는 소리 하나를 통째로 맡으므로 따로 둔다)
        private const int ScheduledCount = 4;
        private AudioSource[] _scheduled;
        private int _nextScheduled;
        #endregion

        #region Init
        public void Init(BattleContext battle)
        {
            _battle = battle;

            _sources = new AudioSource[SourceCount];
            for (int i = 0; i < SourceCount; i++)
                _sources[i] = CreateSource();
            _scheduled = new AudioSource[ScheduledCount];
            for (int i = 0; i < ScheduledCount; i++)
                _scheduled[i] = CreateSource();
            //듣는 쪽이 씬에 없으면 아무 소리도 나지 않는다
            if (FindAnyObjectByType<AudioListener>() == null)
            {
                var camera = Camera.main;
                (camera != null ? camera.gameObject : gameObject).AddComponent<AudioListener>();
            }

            _battle.OnSoundRequested += HandleSoundRequested;
            _battle.OnSoundAtRequested += HandleSoundAtRequested;
            _battle.OnDrumRequested += HandleDrumRequested;
        }
        #endregion

        #region LifeCycle
        private void OnDestroy()
        {
            if (_battle == null) return;
            _battle.OnSoundRequested -= HandleSoundRequested;
            _battle.OnSoundAtRequested -= HandleSoundAtRequested;
            _battle.OnDrumRequested -= HandleDrumRequested;
        }
        #endregion

        #region Event Handlers
        private void HandleSoundRequested(AudioClip clip, float volume, float pitch)
        {
            if (clip == null) return;
            var source = _sources[_next];
            _next = (_next + 1) % _sources.Length;
            source.pitch = pitch;
            source.PlayOneShot(clip, volume * BattleSfxMasterVolume);
        }

        //그 시각(Time.time)에 정확히 울린다 (오디오 예약 재생. 물리 · 화면 주기에 끌려가지 않는다). 이미 지났으면 바로 튼다
        private void HandleSoundAtRequested(AudioClip clip, float volume, float pitch, float gameTime)
        {
            if (clip == null) return;
            float wait = gameTime - Time.time;
            if (wait <= 0.002f)
            {
                HandleSoundRequested(clip, volume, pitch);
                return;
            }
            var source = _scheduled[_nextScheduled];
            _nextScheduled = (_nextScheduled + 1) % _scheduled.Length;
            source.clip = clip;
            source.volume = volume * BattleSfxMasterVolume;
            source.pitch = pitch;
            float scale = Time.timeScale > 0.01f ? Time.timeScale : 1f;
            source.PlayScheduled(AudioSettings.dspTime + wait / scale);
        }

        //플레이어 동작 드럼. 박에 맞으면 또렷하게, 엇박이면 작게 + 먹먹한 ‘툭’
        private void HandleDrumRequested(DrumAction action, bool onBeat)
        {
            var clip = action switch
            {
                DrumAction.Attack => BattleSynth.DrumSnare,
                DrumAction.Counter => BattleSynth.DrumCrash,
                DrumAction.Dash => BattleSynth.DrumTom,
                _ => BattleSynth.DrumKick,
            };
            if (onBeat) HandleSoundRequested(clip, action == DrumAction.Jump ? 0.55f : 0.85f, 1f);
            else
            {
                HandleSoundRequested(clip, 0.3f, 0.92f);
                HandleSoundRequested(BattleSynth.DrumMute, 0.5f, 1f);
            }
        }
        #endregion

        #region Private
        private AudioSource CreateSource()
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;
            return source;
        }
        #endregion
    }
}
