using System;
using UnityEngine;

namespace InGame.Battle.Feel
{
    /// <summary>
    /// 코드로 만드는 효과음 (mori-kit Synth의 결투 효과음을 옮긴 것). 소리 파일 없이 처음 쓸 때 만들어 둔다.
    /// 소리를 바꾸려면 킷 Synth와 같이 고친다. 어떤 사건에 어떤 소리를 쓰는지는 BattleSfx가 정한다
    /// </summary>
    public static class BattleSynth
    {
        #region Fields
        public const int SR = 44100;
        private static System.Random _random;

        //───────── 효과음 ─────────
        private static AudioClip _sfxS, _sfxD, _sfxHook, _sfxFinish, _sfxMiss, _sfxTick, _sfxGo, _sfxGate;

        public static AudioClip SfxS => _sfxS ?? (_sfxS = Make("sfx-s", 0.12, b =>
        {
            Hat(b, 0, 0.9f, 0.02);
            double ph = 0;
            for (int i = 0; i < S(0.06); i++) { ph += 2 * Math.PI * 2600 / SR; b[i] += 0.35f * (float)(Math.Sin(ph) * Math.Exp(-i / (double)S(0.015))); }
        }, 0.7f));

        public static AudioClip SfxD => _sfxD ?? (_sfxD = Make("sfx-d", 0.2, b =>
        {
            for (int k = 0; k < 3; k++) Snare(b, S(k * 0.009), 0.6f - k * 0.12f, 0.05);
            Tone(b, 0, 880, 0.02, 0.25f, 2, 0.001, 0.05, 0.6f);
        }, 0.72f));

        public static AudioClip SfxHook => _sfxHook ?? (_sfxHook = Make("sfx-hook", 0.45, b =>
        {
            Kick(b, 0, 1f, 190, 48, 0.07, 0.16);
            Tone(b, 0, 55, 0.18, 0.5f, 2, 0.002, 0.15, 0.4f);
            Hat(b, 0, 0.6f, 0.012);
        }, 0.85f));

        public static AudioClip SfxFinish => _sfxFinish ?? (_sfxFinish = Make("sfx-finish", 2.6, b =>
        {
            Kick(b, 0, 1f, 240, 28, 0.25, 0.7);
            Kick(b, S(0.012), 0.6f, 120, 35, 0.4, 0.9);
            Crash(b, 0, 1f, 1.1);
            foreach (var f in new[] { 523.0, 787.0, 1131.0, 1513.0, 2093.0 })
            {
                double ph = 0;
                for (int i = 0; i < b.Length; i++) { ph += 2 * Math.PI * f / SR; b[i] += 0.07f * (float)(Math.Sin(ph) * Math.Exp(-i / (double)S(0.9))); }
            }
            Tone(b, 0, 36.7, 0.9, 0.5f, 2, 0.002, 0.8, 0.3f);
        }, 0.98f));

        public static AudioClip SfxMiss => _sfxMiss ?? (_sfxMiss = Make("sfx-miss", 0.2, b =>
        {
            Kick(b, 0, 0.5f, 90, 50, 0.05, 0.06);
            float lp = 0;
            for (int i = 0; i < S(0.12); i++) { lp += (N() - lp) * 0.08f; b[i] += 0.5f * lp * (float)Math.Exp(-i / (double)S(0.04)); }
        }, 0.4f));

        public static AudioClip SfxTick => _sfxTick ?? (_sfxTick = Make("sfx-tick", 0.12, b => Tone(b, 0, 1000, 0.04, 0.6f, 1, 0.001, 0.05, 1f), 0.5f));
        public static AudioClip SfxGo => _sfxGo ?? (_sfxGo = Make("sfx-go", 0.3, b => { Tone(b, 0, 1500, 0.12, 0.6f, 2, 0.001, 0.1, 1f); Hat(b, 0, 0.5f, 0.05); }, 0.6f));
        public static AudioClip SfxGate => _sfxGate ?? (_sfxGate = Make("sfx-gate", 1.0, b => { Tone(b, 0, 659, 0.25, 0.4f, 3, 0.002, 0.3, 0.5f); Tone(b, S(0.18), 988, 0.4, 0.4f, 3, 0.002, 0.5, 0.5f); }, 0.6f));

        //───────── 결투 드럼(플레이어 동작 = 드럼): 공격 스네어 · 기계 무기 하이햇 · 카운터 킥+크래시 · 대쉬 탐 · 점프 킥 ─────────
        private static AudioClip _drSnare, _drHat, _drKick, _drCrash, _drTom, _drMute, _atkMagic, _atkMech;

        /// <summary>마법 공격(검기): 공기를 가르는 ‘슉’ + 은은한 울림 — 튀지 않게 고음은 낮추고 작게.</summary>
        public static AudioClip AtkMagic => _atkMagic ?? (_atkMagic = Make("atk-magic", 0.3, b =>
        {
            Snare(b, 0, 0.5f, 0.07);
            //검기 바람: 부드럽게 걸러 낸 노이즈가 빠르게 차올랐다 사라짐
            float lp = 0;
            int n = S(0.09);
            for (int i = 0; i < n && i < b.Length; i++)
            {
                lp += (N() - lp) * 0.18f;
                double t = i / (double)n, env = Math.Sin(Math.PI * Math.Min(1, t * 1.6)) * (1 - t);
                b[i] += 0.55f * lp * (float)env;
            }
            Tone(b, 0, 784, 0.05, 0.16f, 2, 0.002, 0.12, 0.45f);      //낮춘 울림(G5) — 박 느낌만
        }, 0.75f));

        /// <summary>기계 공격: 묵직하고 금속성인 ‘쿵철컥’ — 낮은 킥 + 거친 금속 톤 + 짧은 노이즈 두 번.</summary>
        public static AudioClip AtkMech => _atkMech ?? (_atkMech = Make("atk-mech", 0.35, b =>
        {
            Kick(b, 0, 0.9f, 210, 60, 0.05, 0.16);
            Tone(b, 0, 311, 0.04, 0.32f, 7, 0.001, 0.07, 0.12f);
            Hat(b, 0, 0.7f, 0.018);
            Hat(b, S(0.035), 0.55f, 0.022);
            Tone(b, S(0.035), 466, 0.03, 0.18f, 6, 0.001, 0.05, 0.12f);
        }, 0.85f));

        public static AudioClip DrumSnare => _drSnare ?? (_drSnare = Make("dr-snare", 0.3, b => { Snare(b, 0, 0.9f, 0.13); Tone(b, 0, 196, 0.05, 0.3f, 2, 0.001, 0.04, 0.5f); }, 0.8f));
        public static AudioClip DrumHat => _drHat ?? (_drHat = Make("dr-hat", 0.12, b => Hat(b, 0, 0.9f, 0.04), 0.6f));
        public static AudioClip DrumKick => _drKick ?? (_drKick = Make("dr-kick", 0.4, b => Kick(b, 0, 1f, 160, 45, 0.1, 0.3), 0.85f));
        public static AudioClip DrumCrash => _drCrash ?? (_drCrash = Make("dr-crash", 1.4, b => { Kick(b, 0, 1f, 180, 40, 0.1, 0.35); Crash(b, 0, 0.8f, 1.0); }, 0.85f));
        public static AudioClip DrumTom => _drTom ?? (_drTom = Make("dr-tom", 0.4, b => Kick(b, 0, 0.8f, 260, 110, 0.12, 0.25), 0.7f));

        /// <summary>엇박 동작: 짧고 먹먹한 ‘툭’(틀렸다는 느낌은 주되 거슬리지 않게).</summary>
        public static AudioClip DrumMute => _drMute ?? (_drMute = Make("dr-mute", 0.12, b =>
        {
            float lp = 0;
            for (int i = 0; i < S(0.08); i++) { lp += (N() - lp) * 0.05f; b[i] += 0.6f * lp * (float)Math.Exp(-i / (double)S(0.02)); }
        }, 0.35f));
        #endregion

        #region Public
        public static AudioClip Clip(string name, float[] data)
        {
            var c = AudioClip.Create(name, Math.Max(1, data.Length), 1, SR, false);
            c.SetData(data, 0);
            return c;
        }
        #endregion

        #region Private
        private static float N() => (float)((_random ??= new System.Random(20261111)).NextDouble() * 2 - 1);

        private static int S(double sec) => (int)(sec * SR);

        //───────── 악기 ─────────
        private static void Kick(float[] b, int at, float amp, double f0 = 150, double f1 = 45, double sweep = 0.11, double dec = 0.32)
        {
            double ph = 0;
            int len = S(dec * 3);
            for (int i = 0; i < len && at + i < b.Length; i++)
            {
                double t = i / (double)SR;
                double f = f1 + (f0 - f1) * Math.Exp(-t / (sweep / 3));
                ph += 2 * Math.PI * f / SR;
                float env = (float)Math.Exp(-t / dec);
                float click = i < 90 ? N() * (1 - i / 90f) * 0.5f : 0;
                b[at + i] += amp * (env * (float)Math.Sin(ph) + click);
            }
        }

        private static void Snare(float[] b, int at, float amp, double dec = 0.14)
        {
            int len = S(dec * 4);
            double ph = 0;
            float lp = 0;
            for (int i = 0; i < len && at + i < b.Length; i++)
            {
                double t = i / (double)SR;
                ph += 2 * Math.PI * 190 / SR;
                float n = N();
                lp += (n - lp) * 0.55f;
                float env = (float)Math.Exp(-t / dec), tenv = (float)Math.Exp(-t / 0.05);
                b[at + i] += amp * (0.75f * lp * env + 0.45f * tenv * (float)Math.Sin(ph));
            }
        }

        private static void Hat(float[] b, int at, float amp, double dec = 0.035)
        {
            int len = S(dec * 5);
            float prev = 0;
            for (int i = 0; i < len && at + i < b.Length; i++)
            {
                double t = i / (double)SR;
                float n = N(), hp = n - prev;
                prev = n;
                b[at + i] += amp * 0.5f * hp * (float)Math.Exp(-t / dec);
            }
        }

        private static void Crash(float[] b, int at, float amp, double dec = 1.4)
        {
            int len = S(dec * 3);
            float prev = 0;
            for (int i = 0; i < len && at + i < b.Length; i++)
            {
                double t = i / (double)SR;
                float n = N(), hp = n - prev * 0.6f;
                prev = n;
                b[at + i] += amp * 0.4f * hp * (float)Math.Exp(-t / dec);
            }
        }

        /// <summary>톱니 비슷한 소리(배음 몇 개) + 한 극 저역 통과.</summary>
        private static void Tone(float[] b, int at, double freq, double dur, float amp, int harm = 4, double att = 0.005, double rel = 0.08, float cut = 0.25f, double detune = 0)
        {
            int len = S(dur + rel);
            float lp = 0;
            double ph = 0, ph2 = 0;
            for (int i = 0; i < len && at + i < b.Length; i++)
            {
                double t = i / (double)SR;
                ph += 2 * Math.PI * freq / SR;
                ph2 += 2 * Math.PI * freq * (1 + detune) / SR;
                double v = 0;
                for (int h = 1; h <= harm; h++) v += Math.Sin(ph * h) / h + (detune != 0 ? Math.Sin(ph2 * h) / h : 0);
                if (detune != 0) v *= 0.5;
                float env = t < att ? (float)(t / att) : t < dur ? 1f : (float)Math.Exp(-(t - dur) / (rel / 3));
                lp += ((float)v - lp) * cut;
                b[at + i] += amp * env * lp;
            }
        }

        private static void Finish(float[] b, float gain)
        {
            float peak = 0;
            foreach (var v in b) peak = Math.Max(peak, Math.Abs(v));
            float k = peak > 0 ? gain / peak : 1;
            for (int i = 0; i < b.Length; i++) b[i] = (float)Math.Tanh(b[i] * k * 1.15) * 0.92f;
        }

        private static AudioClip Make(string name, double sec, Action<float[]> f, float gain)
        {
            var b = new float[S(sec)];
            f(b);
            Finish(b, gain);
            return Clip(name, b);
        }
        #endregion
    }
}
