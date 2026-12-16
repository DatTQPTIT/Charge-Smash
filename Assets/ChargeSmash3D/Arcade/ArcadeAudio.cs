using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace ChargeAndSmash.ThreeD.Arcade
{
    // ======================================================================================
    //  ARCADE AUDIO  -  every sound is synthesised from code (no audio files needed).
    //
    //  * One designed SFX per object: orange = juicy squelch, tin can = metallic clang,
    //    brick = heavy crunch, golden battery = coin-zap that climbs a scale during fever,
    //    ice capacitor = glass shatter, bomb = big explosion.  Plus weak hit, whiff, swing,
    //    overload, dodge, fever / slow-mo / game-over stingers and menu clicks.
    //  * Charge ticks (30 / 50 / 70 %) are mallet notes in the music's key instead of sine beeps.
    //  * Background music: 120 BPM, 8 bars, A minor (Am F C G).  Soft kick / hats / plucky bass /
    //    marimba arpeggio / pad with sidechain pump.  A second "energy" layer (claps, 16th hats,
    //    fast arpeggio, lead, snare fill) fades in with the director's intensity and during fever.
    // ======================================================================================
    public sealed class ArcadeAudio : MonoBehaviour
    {
        public enum Id
        {
            HitCam, HitCan, HitBrick, HitGold, HitIce, Explosion, Overload, Weak, Whiff, Swing, Dodge, Skip,
            Transfer, FeverStart, FeverEnd, FreezeStart, GameOver, UiHover, UiClick, UiStart, Milestone,
            Tick0, Tick1, Tick2, CountTick, Go,
            ItemFruitFail, ItemFruitHit, ItemCanFail, ItemCanHit, ItemGemFail, ItemGemHit, Trash, Count
        }

        public const int SR = 44100;
        // ---- player volume settings (Settings screen), 0..1, saved in PlayerPrefs
        public const string MasterKey = "ChargeSmash_Vol_Master", MusicKey = "ChargeSmash_Vol_Music", SfxKey = "ChargeSmash_Vol_Sfx";
        public static float Master = 1f, Music = 1f, Sfx = 1f;
        public static float SfxScale { get { return Master * Sfx; } }
        private static float SfxVolume { get { return .9f * Master * Sfx; } }

        public static void LoadVolumes()
        {
            Master = Mathf.Clamp01(PlayerPrefs.GetFloat(MasterKey, 1f));
            Music = Mathf.Clamp01(PlayerPrefs.GetFloat(MusicKey, 1f));
            Sfx = Mathf.Clamp01(PlayerPrefs.GetFloat(SfxKey, 1f));
        }

        public static void SaveVolumes()
        {
            PlayerPrefs.SetFloat(MasterKey, Master);
            PlayerPrefs.SetFloat(MusicKey, Music);
            PlayerPrefs.SetFloat(SfxKey, Sfx);
            PlayerPrefs.Save();
        }
        private static float MusicVolume { get { return .7f * Master * Music; } }

        public static ArcadeAudio Instance;

        public AudioClip ChargeLoop { get; private set; }
        public bool Ready { get; private set; }

        private ArcadeGame game;
        private readonly AudioClip[] clips = new AudioClip[(int)Id.Count];
        private AudioSource[] pool;
        // hit sounds: [object 0..4][streak level 0..4]; the clean "ting" climbs a scale with each consecutive hit
        private readonly AudioClip[][] hitClips = new AudioClip[5][];
        private static readonly int[] HitLadder = { 0, 2, 4, 7, 12 };
        private static readonly float[] HitBase = { 659.25f, 587.33f, 523.25f, 783.99f, 880f };
        private int poolIndex;
        private readonly AudioClip[] comboClips = new AudioClip[5];

        private AudioSource musicBase, musicEnergy;
        private AudioLowPassFilter lpBase, lpEnergy;
        private AudioClip baseClip, energyClip;
        private bool musicStarted, resyncPending, prevBegan, prevFever, prevFreeze;
        private float baseVol, energyVol, lpCut = 2400f, duck = 1f;
        private double latestBeat;

        private static readonly System.Random Rng = new System.Random(20260);

        // ================================================================ setup
        public void Init(ArcadeGame g)
        {
            game = g;
            Instance = this;
            LoadVolumes();
            pool = new AudioSource[14];
            for (int i = 0; i < pool.Length; i++)
            {
                AudioSource s = gameObject.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                pool[i] = s;
            }
            musicBase = MakeMusicSource("Music Base", out lpBase);
            musicEnergy = MakeMusicSource("Music Energy", out lpEnergy);
            StartCoroutine(BuildAll());
        }

        private AudioSource MakeMusicSource(string sourceName, out AudioLowPassFilter lp)
        {
            GameObject go = new GameObject(sourceName);
            go.transform.SetParent(transform, false);
            AudioSource s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.loop = true;
            s.spatialBlend = 0f;
            s.volume = 0f;
            lp = go.AddComponent<AudioLowPassFilter>();
            lp.cutoffFrequency = 2400f;
            return s;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        private IEnumerator BuildAll()
        {
            for (int i = 0; i < (int)Id.Count; i++)
            {
                clips[i] = BuildClip((Id)i);
                if (i % 3 == 2) yield return null;
            }
            for (int ty = 0; ty < 5; ty++)
            {
                hitClips[ty] = new AudioClip[5];
                for (int lv = 0; lv < 5; lv++) hitClips[ty][lv] = BuildHit(ty, lv);
                yield return null;
            }
            // the electric charging buzz was removed on purpose: the player reads the charge from the capacitor instead
            for (int lv = 0; lv < 5; lv++) comboClips[lv] = BuildCombo(lv);
            yield return null;
            yield return StartCoroutine(BuildMusic());
            Ready = true;
        }

        // ================================================================ playback
        public void Play(Id id, float volume = 1f, float pitch = 1f, float jitter = 0f)
        {
            if (game != null && !game.feedbackSounds) return;
            if (pool == null) return;
            AudioClip c = clips[(int)id];
            if (c == null) return;
            AudioSource s = pool[poolIndex];
            poolIndex = (poolIndex + 1) % pool.Length;
            s.clip = c;
            s.volume = Mathf.Clamp01(volume * SfxVolume);
            s.pitch = Mathf.Clamp(pitch * (1f + Random.Range(-jitter, jitter)), .3f, 3f);
            s.Play();
        }

        public static void PlayUi(Id id)
        {
            if (Instance != null) Instance.Play(id, id == Id.UiHover ? .45f : .8f, 1f, id == Id.UiHover ? .05f : 0f);
        }

        // mode: 0 = menu / tutorial, 1 = playing, 2 = result screen
        public void Tick(float dt, int mode, float intensity, bool fever, bool freeze, double songBeat, bool began)
        {
            latestBeat = songBeat;
            if (baseClip == null || energyClip == null) return;
            if (!musicStarted)
            {
                musicStarted = true;
                RestartMusic(0f);
            }

            if (began && !prevBegan) resyncPending = true; // line the music up with the beat when the run starts
            if (began && ((prevFever && !fever) || (prevFreeze && !freeze)))
            {
                // fever / slow-mo change the belt speed, so the beat drifts away from the music: re-sync if it did
                float expected = Mathf.Repeat((float)latestBeat, 32f);
                float actual = musicBase.time * 2f;
                float diff = Mathf.Abs(Mathf.Repeat(expected - actual + 16f, 32f) - 16f);
                if (diff > .15f) resyncPending = true;
            }
            prevBegan = began;
            prevFever = fever;
            prevFreeze = freeze;

            float bt, et, cut;
            if (mode == 1 && began)
            {
                bt = .55f;
                et = fever ? .6f : .10f + .42f * Mathf.Clamp01(intensity);
                cut = freeze ? 1300f : 22000f;
            }
            else if (mode == 2)
            {
                bt = .22f;
                et = 0f;
                cut = 900f;
            }
            else
            {
                bt = .28f;
                et = 0f;
                cut = 2400f;
            }
            float k = 1f - Mathf.Exp(-dt * 3f);
            baseVol = Mathf.Lerp(baseVol, bt, k);
            energyVol = Mathf.Lerp(energyVol, et, k);
            lpCut = Mathf.Exp(Mathf.Lerp(Mathf.Log(lpCut), Mathf.Log(cut), 1f - Mathf.Exp(-dt * 4f)));

            if (resyncPending)
            {
                duck = Mathf.MoveTowards(duck, 0f, dt * 10f);
                if (duck <= .03f)
                {
                    RestartMusic(Mathf.Repeat((float)latestBeat + .12f, 32f) * .5f);
                    resyncPending = false;
                }
            }
            else duck = Mathf.MoveTowards(duck, 1f, dt * 5f);

            musicBase.volume = baseVol * MusicVolume * duck;
            musicEnergy.volume = energyVol * MusicVolume * duck;
            lpBase.cutoffFrequency = lpCut;
            lpEnergy.cutoffFrequency = lpCut;
        }

        private void RestartMusic(float seconds)
        {
            seconds = Mathf.Clamp(seconds, 0f, baseClip.length - .05f);
            if (musicBase.clip != baseClip) musicBase.clip = baseClip;
            if (musicEnergy.clip != energyClip) musicEnergy.clip = energyClip;
            musicBase.Stop();
            musicEnergy.Stop();
            musicBase.time = seconds;
            musicEnergy.time = seconds;
            musicBase.Play();
            musicEnergy.Play();
        }

        // ================================================================ synthesis primitives
        private static float N() { return (float)(Rng.NextDouble() * 2.0 - 1.0); }

        private static float R() { return (float)Rng.NextDouble(); }

        private static float Mf(int midi) { return 440f * Mathf.Pow(2f, (midi - 69) / 12f); }

        private static float[] Buf(float seconds) { return new float[Mathf.CeilToInt(seconds * SR)]; }

        private static void AddNorm(float[] b, int s, float[] tmp, float gain)
        {
            if (s < 0) return;
            float peak = .0001f;
            for (int i = 0; i < tmp.Length; i++)
            {
                float a = Mathf.Abs(tmp[i]);
                if (a > peak) peak = a;
            }
            float k = gain / peak;
            for (int i = 0; i < tmp.Length && s + i < b.Length; i++) b[s + i] += tmp[i] * k;
        }

        // sine with an exponential pitch glide f0 -> f1 and exponential decay (thumps, pops, bubbles)
        private static void Thump(float[] b, float t0, float f0, float f1, float sweep, float decay, float gain)
        {
            int s = (int)(t0 * SR);
            if (s < 0 || s >= b.Length) return;
            int len = Mathf.Min(b.Length - s, (int)(decay * 7f * SR));
            float ph = 0f;
            float dk = Mathf.Exp(-1f / (decay * SR));
            float sk = Mathf.Exp(-1f / (sweep * SR));
            float glide = f0 - f1;
            float env = 1f;
            for (int i = 0; i < len; i++)
            {
                float f = f1 + glide;
                ph += 2f * Mathf.PI * f / SR;
                if (ph > 6.2831853f) ph -= 6.2831853f;
                b[s + i] += Mathf.Sin(ph) * env * gain;
                env *= dk;
                glide *= sk;
            }
        }

        // a single sine partial with a tiny attack (bells, marimba bars)
        private static void Partial(float[] b, float t0, float freq, float decay, float gain)
        {
            int s = (int)(t0 * SR);
            if (s < 0 || s >= b.Length) return;
            int len = Mathf.Min(b.Length - s, (int)(decay * 7f * SR));
            float w = 2f * Mathf.PI * freq / SR;
            float ph = 0f;
            float dk = Mathf.Exp(-1f / (decay * SR));
            float env = 1f;
            for (int i = 0; i < len; i++)
            {
                float att = i < 200 ? 1f - Mathf.Exp(-i / (.0015f * SR)) : 1f;
                b[s + i] += Mathf.Sin(ph) * env * att * gain;
                env *= dk;
                ph += w;
                if (ph > 6.2831853f) ph -= 6.2831853f;
            }
        }

        // two-operator FM bell (coins, zaps)
        private static void Fm(float[] b, float t0, float fc, float ratio, float index, float decay, float gain)
        {
            int s = (int)(t0 * SR);
            if (s < 0 || s >= b.Length) return;
            int len = Mathf.Min(b.Length - s, (int)(decay * 7f * SR));
            float wc = 2f * Mathf.PI * fc / SR;
            float wm = wc * ratio;
            float pc = 0f, pm = 0f;
            float dk = Mathf.Exp(-1f / (decay * SR));
            float env = 1f;
            for (int i = 0; i < len; i++)
            {
                float mod = Mathf.Sin(pm) * index * env;
                float att = i < 100 ? 1f - Mathf.Exp(-i / (.001f * SR)) : 1f;
                b[s + i] += Mathf.Sin(pc + mod) * env * att * gain;
                env *= dk;
                pc += wc;
                pm += wm;
                if (pc > 6.2831853f) pc -= 6.2831853f;
                if (pm > 6.2831853f) pm -= 6.2831853f;
            }
        }

        // filtered white-noise burst with exponential decay: lp > 0 low-passes, hp > 0 high-passes
        private static void NoiseB(float[] b, float t0, float decay, float gain, float lp, float hp)
        {
            int s = (int)(t0 * SR);
            if (s < 0 || s >= b.Length) return;
            int len = Mathf.Min(b.Length - s, (int)(decay * 6f * SR));
            if (len < 2) return;
            float aL = lp > 0f ? 1f - Mathf.Exp(-2f * Mathf.PI * lp / SR) : 1f;
            float aH = hp > 0f ? 1f - Mathf.Exp(-2f * Mathf.PI * hp / SR) : 0f;
            float yl = 0f, yh = 0f;
            float dk = Mathf.Exp(-1f / (decay * SR));
            float env = 1f;
            float[] tmp = new float[len];
            for (int i = 0; i < len; i++)
            {
                yl += aL * (N() - yl);
                float v = yl;
                if (hp > 0f)
                {
                    yh += aH * (v - yh);
                    v -= yh;
                }
                tmp[i] = v * env;
                env *= dk;
            }
            AddNorm(b, s, tmp, gain);
        }

        // band-passed noise whoosh: centre frequency f0 -> fPeak -> f1 under a hump-shaped envelope
        private static void Whoosh(float[] b, float t0, float dur, float gain, float f0, float fPeak, float f1, float q)
        {
            int s = (int)(t0 * SR);
            if (s < 0 || s >= b.Length) return;
            int len = Mathf.Min(b.Length - s, (int)(dur * SR));
            if (len < 4) return;
            float[] tmp = new float[len];
            float lo = 0f, bd = 0f;
            for (int i = 0; i < len; i++)
            {
                float u = (float)i / len;
                float fc = u < .5f ? Mathf.Lerp(f0, fPeak, u * 2f) : Mathf.Lerp(fPeak, f1, (u - .5f) * 2f);
                float f = 2f * Mathf.Sin(Mathf.PI * Mathf.Min(fc, 6000f) / SR);
                float hi = N() - lo - bd / q;
                bd += f * hi;
                lo += f * bd;
                tmp[i] = bd * Mathf.Pow(Mathf.Sin(Mathf.PI * u), 1.4f);
            }
            AddNorm(b, s, tmp, gain);
        }

        // low-passed noise whose cutoff glides f0 -> f1 while it decays (explosions, ice whoosh)
        private static void NoiseSweepLP(float[] b, float t0, float dur, float gain, float f0, float f1, float decay)
        {
            int s = (int)(t0 * SR);
            if (s < 0 || s >= b.Length) return;
            int len = Mathf.Min(b.Length - s, (int)(dur * SR));
            if (len < 4) return;
            float[] tmp = new float[len];
            float y = 0f;
            for (int i = 0; i < len; i++)
            {
                float u = (float)i / len;
                float fc = f0 * Mathf.Pow(f1 / f0, u);
                float a = 1f - Mathf.Exp(-2f * Mathf.PI * fc / SR);
                y += a * (N() - y);
                tmp[i] = y * Mathf.Exp(-(float)i / SR / decay);
            }
            AddNorm(b, s, tmp, gain);
        }

        // low-passed sawtooth that glides f0 -> f1 (power-ups / power-downs)
        private static void SawSweep(float[] b, float t0, float dur, float f0, float f1, float gain, float lpHz)
        {
            int s = (int)(t0 * SR);
            if (s < 0 || s >= b.Length) return;
            int len = Mathf.Min(b.Length - s, (int)(dur * SR));
            if (len < 4) return;
            float[] tmp = new float[len];
            float ph = 0f, y = 0f;
            float a = 1f - Mathf.Exp(-2f * Mathf.PI * lpHz / SR);
            for (int i = 0; i < len; i++)
            {
                float u = (float)i / len;
                float f = f0 * Mathf.Pow(f1 / f0, u);
                ph += f / SR;
                ph -= Mathf.Floor(ph);
                y += a * ((2f * ph - 1f) - y);
                float env = Mathf.Min(1f, i / (.012f * SR)) * (u < .85f ? 1f : (1f - u) / .15f);
                tmp[i] = y * env;
            }
            AddNorm(b, s, tmp, gain);
        }

        // many tiny noise grains: sparks, debris, glass
        private static void Crackle(float[] b, float t0, float t1, int count, float gain, float hpMin, float hpMax)
        {
            for (int k = 0; k < count; k++)
            {
                float t = t0 + (t1 - t0) * Mathf.Pow(R(), 1.7f);
                float fade = 1f - (t - t0) / Mathf.Max(.01f, t1 - t0) * .6f;
                NoiseB(b, t, .003f + R() * .008f, gain * fade * (.4f + .6f * R()), 0f, hpMin + (hpMax - hpMin) * R());
            }
        }

        private static void Marimba(float[] b, float t0, int midi, float decay, float gain)
        {
            float f = Mf(midi);
            Partial(b, t0, f, decay, gain);
            Partial(b, t0, f * 3.93f, decay * .3f, gain * .4f);
            Partial(b, t0, f * 9.1f, decay * .12f, gain * .12f);
        }

        private static AudioClip Finish(string clipName, float[] b, float peak, float drive)
        {
            float mx = .0001f;
            for (int i = 0; i < b.Length; i++)
            {
                float a = Mathf.Abs(b[i]);
                if (a > mx) mx = a;
            }
            float k = 1f / mx;
            if (drive > 1f)
            {
                float norm = (float)System.Math.Tanh(drive);
                for (int i = 0; i < b.Length; i++) b[i] = (float)System.Math.Tanh(b[i] * k * drive) / norm;
                k = 1f;
            }
            int fadeIn = Mathf.Min(b.Length, 24);
            int fadeOut = Mathf.Min(b.Length, (int)(.012f * SR));
            for (int i = 0; i < b.Length; i++)
            {
                float v = b[i] * k * peak;
                if (i < fadeIn) v *= (float)i / fadeIn;
                int fromEnd = b.Length - 1 - i;
                if (fromEnd < fadeOut) v *= (float)fromEnd / fadeOut;
                b[i] = v;
            }
            AudioClip clip = AudioClip.Create(clipName, b.Length, 1, SR, false);
            clip.SetData(b, 0);
            return clip;
        }

        // ================================================================ hit sounds (Valorant-style streak ladder)
        public void PlayHit(int type, int level, float volume = 1f)
        {
            if (game != null && !game.feedbackSounds) return;
            if (pool == null || type < 0 || type >= hitClips.Length) return;
            AudioClip[] set = hitClips[type];
            if (set == null) return;
            AudioClip c = set[Mathf.Clamp(level, 0, set.Length - 1)];
            if (c == null) return;
            AudioSource s = pool[poolIndex];
            poolIndex = (poolIndex + 1) % pool.Length;
            s.clip = c;
            s.volume = Mathf.Clamp01(volume * SfxVolume);
            s.pitch = 1f;
            s.Play();
        }

        // sound of the object itself: category 0 fruit, 1 can, 2 gem. success = smashed, otherwise the weak (cracking / denting) hit
        public void PlayItem(int category, bool success, float volume = 1f)
        {
            if (game != null && !game.feedbackSounds) return;
            Id id = category == 0 ? (success ? Id.ItemFruitHit : Id.ItemFruitFail)
                  : category == 1 ? (success ? Id.ItemCanHit : Id.ItemCanFail)
                  : (success ? Id.ItemGemHit : Id.ItemGemFail);
            Play(id, volume, 1f, .04f);
        }

        // combo "kill confirm" ladder: level 0..4 = 1st..5th consecutive hit. The caller clamps, so the 6th hit and up reuse the 5th sound.
        public void PlayCombo(int level)
        {
            if (game != null && !game.feedbackSounds) return;
            if (pool == null) return;
            AudioClip c = comboClips[Mathf.Clamp(level, 0, 4)];
            if (c == null) return;
            AudioSource s = pool[poolIndex];
            poolIndex = (poolIndex + 1) % pool.Length;
            s.clip = c;
            s.volume = Mathf.Clamp01((.55f + .09f * Mathf.Clamp(level, 0, 4)) * SfxVolume);
            s.pitch = 1f;
            s.Play();
        }

        // Original sound design (inspired by the feel of a tactical shooter's kill chime, no borrowed assets):
        // a hard click, a bright metallic ping, and each level stacks more notes, a sub hit and a longer shimmer.
        private AudioClip BuildCombo(int level)
        {
            int[] semis = { 0, 3, 7, 12, 15 };
            float f = 1046.5f * Mathf.Pow(2f, semis[level] / 12f);
            float[] b = Buf(.5f + .22f * level);
            NoiseB(b, 0f, .004f, .8f, 0f, 5200f);
            Fm(b, 0f, f, 3.5f, 1.8f, .15f + .03f * level, .85f);
            Partial(b, 0f, f * 2.01f, .12f, .3f);
            Partial(b, 0f, f * 3.99f, .07f, .16f);
            if (level >= 1)
            {
                Fm(b, .06f, f * 1.5f, 3.5f, 1.4f, .16f, .6f);
                Partial(b, .06f, f * 3f, .1f, .2f);
            }
            if (level >= 2)
            {
                Thump(b, 0f, 190f, 62f, .04f, .14f, .7f);
                Fm(b, .12f, f * 2f, 3.5f, 1.2f, .2f, .55f);
            }
            if (level >= 3)
            {
                Partial(b, .12f, f * 4f, .35f, .22f);
                Fm(b, .18f, f * 2.5f, 3.5f, 1.1f, .22f, .5f);
                NoiseB(b, .1f, .18f, .2f, 0f, 7000f);
            }
            if (level >= 4)
            {
                Thump(b, 0f, 120f, 40f, .08f, .3f, .9f);
                Whoosh(b, 0f, .22f, .35f, 1200f, 4200f, 6000f, 1f);
                Fm(b, .24f, f * 3f, 3.5f, 1f, .35f, .45f);
                for (int k = 0; k < 6; k++) Partial(b, .22f + k * .05f, f * (3f + k * .5f), .25f, .1f);
            }
            return Finish("Combo " + (level + 1), b, .9f, 1.35f);
        }

        // crisp, clean confirm "ting": FM bell + octave sparkle; higher streak levels add more shimmer
        private static void Ding(float[] b, float f, int level, float gain)
        {
            Fm(b, 0f, f, 2f, 1.1f, .16f, gain);
            Partial(b, 0f, f * 2f, .09f, gain * .35f);
            Partial(b, 0f, f * 5.4f, .05f, gain * .18f);
            if (level > 0)
            {
                float up = level / 4f;
                Partial(b, 0f, f * 3f, .14f + .1f * up, gain * .25f * up);
                Partial(b, .012f, f * 4f, .2f, gain * .3f * up);
                NoiseB(b, 0f, .05f, .12f * up, 0f, 6000f);
            }
        }

        // type: 0 orange, 1 tin can, 2 brick, 3 golden battery, 4 ice capacitor.  level 0 = plain hit, 4 = top of the streak ladder.
        private AudioClip BuildHit(int type, int level)
        {
            float f = HitBase[type] * Mathf.Pow(2f, HitLadder[level] / 12f);
            float[] b = Buf(.42f);
            switch (type)
            {
                case 0: // orange: tight wet pop
                    Thump(b, 0f, 520f, 180f, .025f, .06f, .8f);
                    NoiseB(b, 0f, .03f, .5f, 3500f, 400f);
                    NoiseB(b, 0f, .004f, .6f, 0f, 4000f);
                    Ding(b, f, level, .7f);
                    break;
                case 1: // tin can: dry knock + tiny metal tinks
                    Thump(b, 0f, 200f, 110f, .02f, .05f, .8f);
                    NoiseB(b, 0f, .01f, .6f, 0f, 2500f);
                    Partial(b, 0f, 766f, .08f, .3f);
                    Partial(b, 0f, 1400f, .05f, .25f);
                    Ding(b, f, level, .7f);
                    break;
                case 2: // brick: heavy thud + crack, short debris
                    Thump(b, 0f, 120f, 50f, .05f, .14f, 1f);
                    Thump(b, 0f, 260f, 100f, .02f, .05f, .5f);
                    NoiseB(b, 0f, .05f, .8f, 0f, 900f);
                    NoiseB(b, .015f, .04f, .6f, 0f, 1600f);
                    for (int k = 0; k < 6; k++) NoiseB(b, .03f + R() * .18f, .006f + R() * .008f, .22f, 3000f + R() * 4000f, 900f + R() * 1000f);
                    Ding(b, f, level, .55f);
                    break;
                case 3: // golden battery: click + coin zap
                    Thump(b, 0f, 200f, 110f, .02f, .04f, .6f);
                    NoiseB(b, 0f, .005f, .6f, 0f, 4000f);
                    Fm(b, 0f, f * 1.5f, 2f, 2f, .1f, .3f);
                    Ding(b, f, level, .8f);
                    break;
                default: // ice capacitor: glassy crack + shards
                    NoiseB(b, 0f, .02f, .8f, 0f, 3000f);
                    Thump(b, 0f, 130f, 70f, .03f, .08f, .4f);
                    for (int k = 0; k < 8; k++) NoiseB(b, .01f + R() * .12f, .004f + R() * .006f, .3f, 0f, 4500f + R() * 3000f);
                    Ding(b, f, level, .75f);
                    break;
            }
            return Finish("Hit " + type + " L" + (level + 1), b, .9f, 1.3f);
        }

        // ================================================================ sound effects
        private AudioClip BuildClip(Id id)
        {
            float[] b;
            switch (id)
            {
                case Id.HitCam:
                case Id.HitCan:
                case Id.HitBrick:
                case Id.HitGold:
                case Id.HitIce:
                    return null; // built per streak level by BuildHit

                case Id.ItemFruitFail: // fruit skin splits: soft wet crack
                    b = Buf(.3f);
                    Thump(b, 0f, 300f, 120f, .02f, .05f, .8f);
                    NoiseB(b, 0f, .05f, .6f, 2200f, 300f);
                    for (int k = 0; k < 4; k++) NoiseB(b, .02f + R() * .08f, .012f, .25f, 1800f, 500f);
                    return Finish("Fruit crack", b, .8f, 1.1f);

                case Id.ItemFruitHit: // splash: pop, wet burst, droplets
                    b = Buf(.7f);
                    Thump(b, 0f, 520f, 150f, .03f, .07f, .9f);
                    NoiseB(b, 0f, .16f, .9f, 3800f, 350f);
                    Whoosh(b, 0f, .22f, .5f, 900f, 2600f, 1500f, .9f);
                    for (int k = 0; k < 7; k++) Thump(b, .05f + R() * .3f, 500f + R() * 700f, 900f + R() * 600f, .02f, .02f + R() * .02f, .22f);
                    NoiseB(b, .03f, .3f, .3f, 1500f, 0f);
                    return Finish("Fruit splash", b, .9f, 1.2f);

                case Id.ItemCanFail: // dull metal dent
                    b = Buf(.4f);
                    Thump(b, 0f, 190f, 85f, .03f, .07f, .9f);
                    Partial(b, 0f, 520f, .09f, .4f);
                    Partial(b, 0f, 1180f, .06f, .25f);
                    NoiseB(b, 0f, .02f, .5f, 0f, 1800f);
                    return Finish("Can dent", b, .8f, 1.2f);

                case Id.ItemCanHit: // metal crush
                    b = Buf(.7f);
                    Thump(b, 0f, 130f, 45f, .05f, .12f, 1f);
                    NoiseB(b, 0f, .05f, .8f, 0f, 1500f);
                    Partial(b, 0f, 766f, .22f, .35f);
                    Partial(b, 0f, 1180f, .18f, .3f);
                    Partial(b, .01f, 1930f, .14f, .22f);
                    Crackle(b, .02f, .35f, 18, .4f, 2500f, 6500f);
                    return Finish("Can crush", b, .95f, 1.5f);

                case Id.ItemGemFail: // glassy crack
                    b = Buf(.4f);
                    NoiseB(b, 0f, .01f, .8f, 0f, 4000f);
                    Thump(b, 0f, 160f, 80f, .02f, .05f, .4f);
                    Fm(b, 0f, 2400f, 2.3f, 1.5f, .1f, .4f);
                    Crackle(b, .01f, .12f, 5, .3f, 5000f, 9000f);
                    return Finish("Gem crack", b, .8f, 1.1f);

                case Id.ItemGemHit: // gem shatter: bright strike, then a rain of shards
                    b = Buf(.9f);
                    NoiseB(b, 0f, .03f, .9f, 0f, 3000f);
                    Thump(b, 0f, 150f, 60f, .04f, .1f, .6f);
                    Fm(b, 0f, 1568f, 2.7f, 2f, .3f, .6f);
                    Partial(b, 0f, 3136f, .25f, .25f);
                    Crackle(b, .02f, .6f, 34, .4f, 4500f, 9500f);
                    return Finish("Gem shatter", b, .95f, 1.4f);

                case Id.Trash: // item lands in the bin
                    b = Buf(.35f);
                    Thump(b, 0f, 150f, 55f, .04f, .09f, .9f);
                    NoiseB(b, 0f, .05f, .5f, 900f, 0f);
                    Partial(b, .005f, 640f, .05f, .18f);
                    return Finish("Trash thud", b, .6f, 1.1f);

                case Id.Explosion: // bomb: deep boom + sweeping noise blast + debris
                    b = Buf(1.4f);
                    Thump(b, 0f, 95f, 28f, .2f, .55f, 1f);
                    NoiseB(b, 0f, .03f, .9f, 0f, 2000f);
                    NoiseSweepLP(b, 0f, 1.1f, .95f, 5000f, 160f, .4f);
                    Crackle(b, .05f, .9f, 30, .3f, 1500f, 6000f);
                    return Finish("Explosion", b, 1f, 2f);

                case Id.Overload: // capacitor blows: buzzing arc, whine, crackle, pop
                {
                    b = Buf(1f);
                    int len = (int)(.7f * SR);
                    float[] tmp = new float[len];
                    float ph = 0f, lp = 0f;
                    for (int i = 0; i < len; i++)
                    {
                        float t = (float)i / SR;
                        float f = Mathf.Lerp(190f, 80f, t / .7f);
                        ph += f / SR;
                        ph -= Mathf.Floor(ph);
                        lp += .35f * ((2f * ph - 1f) - lp);
                        float am = .65f + .35f * Mathf.Sin(2f * Mathf.PI * 48f * t);
                        tmp[i] = (lp * .9f + (ph < .5f ? .3f : -.3f)) * am * Mathf.Exp(-t / .4f);
                    }
                    AddNorm(b, 0, tmp, .8f);
                    Crackle(b, 0f, .55f, 40, .5f, 2000f, 6000f);
                    Thump(b, 0f, 1400f, 180f, .25f, .3f, .35f);
                    NoiseB(b, .45f, .05f, .7f, 2500f, 0f);
                    Thump(b, .45f, 150f, 50f, .04f, .12f, .8f);
                    return Finish("Overload", b, .9f, 1.4f);
                }

                case Id.Weak: // dull "bonk": the hit did not have enough power
                    b = Buf(.3f);
                    Thump(b, 0f, 210f, 95f, .03f, .06f, .9f);
                    NoiseB(b, 0f, .03f, .6f, 1200f, 0f);
                    NoiseB(b, 0f, .12f, .25f, 500f, 0f);
                    return Finish("Weak", b, .8f, 1.2f);

                case Id.Whiff: // hammer swings through air
                    b = Buf(.4f);
                    Whoosh(b, 0f, .34f, 1f, 500f, 2400f, 700f, 1.2f);
                    return Finish("Whiff", b, .6f, 1f);

                case Id.Swing: // short swish as the hammer drops
                    b = Buf(.15f);
                    Whoosh(b, 0f, .13f, 1f, 700f, 2800f, 1200f, 1.4f);
                    return Finish("Swing", b, .7f, 1f);

                case Id.Dodge: // bomb floats past: airy whoosh + two bright mallet notes
                    b = Buf(.8f);
                    Whoosh(b, 0f, .38f, .7f, 400f, 1500f, 500f, 1f);
                    Marimba(b, .12f, 79, .22f, .5f);
                    Marimba(b, .22f, 86, .3f, .55f);
                    return Finish("Dodge", b, .75f, 1f);

                case Id.Skip: // tactical skip: soft swipe
                    b = Buf(.32f);
                    Whoosh(b, 0f, .26f, .6f, 600f, 1800f, 800f, 1f);
                    Thump(b, .12f, 260f, 140f, .03f, .05f, .25f);
                    return Finish("Skip", b, .45f, 1f);

                case Id.Transfer: // energy runs from the capacitor into the hammer
                    b = Buf(.5f);
                    Whoosh(b, 0f, .3f, .6f, 350f, 2000f, 3500f, 1.1f);
                    SawSweep(b, 0f, .3f, 110f, 420f, .45f, 900f);
                    Crackle(b, 0f, .3f, 7, .35f, 3000f, 8000f);
                    Thump(b, .28f, 170f, 72f, .04f, .1f, .7f);
                    NoiseB(b, .28f, .015f, .5f, 0f, 2500f);
                    return Finish("Transfer", b, .7f, 1.2f);

                case Id.FeverStart: // power-up riser into a big hit, chord and sparkle
                    b = Buf(1.6f);
                    SawSweep(b, 0f, .55f, 140f, 1300f, .7f, 2600f);
                    Whoosh(b, 0f, .5f, .5f, 500f, 2500f, 5000f, 1f);
                    Thump(b, .52f, 105f, 36f, .1f, .5f, 1f);
                    NoiseB(b, .52f, .5f, .55f, 0f, 4500f);
                    Marimba(b, .52f, 69, .5f, .55f);
                    Marimba(b, .52f, 72, .5f, .5f);
                    Marimba(b, .52f, 76, .5f, .5f);
                    Marimba(b, .52f, 81, .5f, .5f);
                    Fm(b, .52f, 1760f, 1.5f, 2.5f, .5f, .3f);
                    for (int k = 0; k < 5; k++) Partial(b, .55f + k * .06f, 2200f + k * 520f, .35f, .12f);
                    return Finish("Fever Start", b, .95f, 1.4f);

                case Id.FeverEnd: // power-down
                    b = Buf(.8f);
                    SawSweep(b, 0f, .55f, 1000f, 110f, .6f, 1800f);
                    NoiseB(b, 0f, .3f, .2f, 3000f, 0f);
                    Thump(b, .4f, 120f, 50f, .06f, .2f, .5f);
                    return Finish("Fever End", b, .7f, 1f);

                case Id.FreezeStart: // time slows down: falling saw, icy whoosh, glassy shimmer
                    b = Buf(1.3f);
                    SawSweep(b, 0f, .8f, 650f, 80f, .5f, 1200f);
                    NoiseSweepLP(b, 0f, .9f, .6f, 7000f, 400f, .35f);
                    Partial(b, 0f, 3300f, .5f, .18f);
                    Partial(b, .05f, 4950f, .45f, .14f);
                    Marimba(b, 0f, 88, .4f, .3f);
                    Marimba(b, .12f, 83, .4f, .3f);
                    return Finish("Freeze Start", b, .8f, 1f);

                case Id.GameOver: // time's up: falling mallet run, warm chord, cymbal
                    b = Buf(2.6f);
                    Marimba(b, 0f, 81, .4f, .6f);
                    Marimba(b, .14f, 76, .4f, .6f);
                    Marimba(b, .28f, 72, .4f, .6f);
                    Marimba(b, .42f, 69, .5f, .65f);
                    Marimba(b, .7f, 57, 1.1f, .6f);
                    Marimba(b, .7f, 60, 1.1f, .5f);
                    Marimba(b, .7f, 64, 1.1f, .5f);
                    Marimba(b, .7f, 69, 1.1f, .5f);
                    Fm(b, .7f, 880f, 2.4f, 1.5f, 1.1f, .3f);
                    NoiseB(b, .7f, .9f, .35f, 0f, 5000f);
                    return Finish("Game Over", b, .9f, 1f);

                case Id.UiHover:
                    b = Buf(.08f);
                    NoiseB(b, 0f, .012f, .7f, 0f, 1800f);
                    Thump(b, 0f, 1100f, 800f, .01f, .02f, .3f);
                    return Finish("Ui Hover", b, .5f, 1f);

                case Id.UiClick:
                    b = Buf(.22f);
                    Thump(b, 0f, 430f, 170f, .03f, .07f, .9f);
                    NoiseB(b, 0f, .02f, .5f, 0f, 1500f);
                    Marimba(b, 0f, 76, .12f, .25f);
                    return Finish("Ui Click", b, .8f, 1.2f);

                case Id.UiStart:
                    b = Buf(1.1f);
                    Whoosh(b, 0f, .45f, .6f, 400f, 2200f, 4500f, 1f);
                    Thump(b, .4f, 110f, 42f, .08f, .3f, .9f);
                    NoiseB(b, .4f, .25f, .4f, 0f, 4000f);
                    Marimba(b, .4f, 69, .5f, .5f);
                    Marimba(b, .4f, 76, .5f, .5f);
                    Marimba(b, .4f, 81, .5f, .5f);
                    return Finish("Ui Start", b, .9f, 1.2f);

                case Id.Milestone: // combo milestone: sparkling mallet arpeggio
                    b = Buf(1f);
                    Marimba(b, 0f, 81, .35f, .6f);
                    Marimba(b, .055f, 84, .35f, .6f);
                    Marimba(b, .11f, 88, .35f, .6f);
                    Marimba(b, .165f, 93, .45f, .65f);
                    Fm(b, .17f, 1760f, 2f, 2f, .5f, .25f);
                    NoiseB(b, .12f, .4f, .22f, 0f, 6000f);
                    return Finish("Milestone", b, .8f, 1f);

                case Id.CountTick: // countdown: a drum-like "tock" with a mallet note (no beeps)
                    b = Buf(.4f);
                    Thump(b, 0f, 240f, 150f, .02f, .09f, 1f);
                    NoiseB(b, 0f, .012f, .6f, 0f, 2500f);
                    Marimba(b, 0f, 76, .25f, .55f);
                    return Finish("Count Tick", b, .85f, 1.2f);

                case Id.Go: // "Bắt đầu!": whoosh into a big hit with a bright chord
                    b = Buf(1.1f);
                    Whoosh(b, 0f, .3f, .6f, 500f, 2400f, 4500f, 1f);
                    Thump(b, .22f, 110f, 42f, .08f, .3f, 1f);
                    NoiseB(b, .22f, .45f, .5f, 0f, 5000f);
                    Marimba(b, .22f, 69, .5f, .55f);
                    Marimba(b, .22f, 76, .5f, .55f);
                    Marimba(b, .22f, 81, .5f, .55f);
                    Marimba(b, .22f, 88, .5f, .5f);
                    Fm(b, .22f, 1760f, 1.5f, 2f, .4f, .25f);
                    return Finish("Go", b, .95f, 1.4f);

                case Id.Tick0:
                case Id.Tick1:
                case Id.Tick2: // charge level reached: contact click + mallet note, rising with the level
                {
                    int tier = id - Id.Tick0;
                    int[] notes = { 76, 81, 88 };
                    b = Buf(.55f);
                    NoiseB(b, 0f, .008f, .6f, 0f, 3000f);
                    Thump(b, 0f, 300f, 150f, .015f, .03f, .3f);
                    Marimba(b, 0f, notes[tier], .3f + tier * .05f, .8f);
                    if (tier == 2)
                    {
                        Fm(b, 0f, 2637f, 1.5f, 2f, .12f, .35f);
                        Whoosh(b, 0f, .15f, .3f, 1500f, 4000f, 5500f, 1f);
                    }
                    return Finish("Charge Tick " + (tier + 1), b, .75f, 1f);
                }
            }
            return null;
        }

        // electric buzz while charging; every component has a whole number of cycles in 0.5 s so it loops cleanly
        private AudioClip BuildChargeLoop()
        {
            int len = SR / 2;
            float[] b = new float[len];
            float lp = 0f;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < len; i++)
                {
                    float t = (float)i / SR;
                    float ph = t * 110f;
                    ph -= Mathf.Floor(ph);
                    float ph2 = t * 220f;
                    ph2 -= Mathf.Floor(ph2);
                    float am = .7f + .3f * Mathf.Sin(2f * Mathf.PI * 50f * t);
                    lp += .18f * (((2f * ph - 1f) * .8f + (ph2 < .5f ? .25f : -.25f)) - lp);
                    if (pass == 1) b[i] = lp * am;
                }
            }
            for (int k = 0; k < 14; k++)
            {
                int s = Rng.Next(len);
                for (int j = 0; j < 140; j++) b[(s + j) % len] += N() * Mathf.Exp(-j / 45f) * .5f;
            }
            float mx = .0001f;
            for (int i = 0; i < len; i++) mx = Mathf.Max(mx, Mathf.Abs(b[i]));
            for (int i = 0; i < len; i++) b[i] = b[i] / mx * .8f;
            AudioClip clip = AudioClip.Create("Charge Buzz", len, 1, SR, false);
            clip.SetData(b, 0);
            return clip;
        }

        // ================================================================ music
        private readonly Dictionary<int, float[]> noteCache = new Dictionary<int, float[]>();

        private float[] Note(int midi, int kind)
        {
            int key = midi * 10 + kind;
            float[] n;
            if (noteCache.TryGetValue(key, out n)) return n;
            if (kind == 4) n = BassNote(midi);
            else
            {
                float d = kind == 1 ? .2f : (kind == 2 ? .14f : .28f);
                n = new float[(int)(d * 4.5f * SR) + 1000];
                Marimba(n, 0f, midi, d, 1f);
            }
            noteCache[key] = n;
            return n;
        }

        private static float[] BassNote(int midi)
        {
            float f = Mf(midi);
            int len = (int)(.32f * SR);
            float[] n = new float[len];
            float lp = 0f, ph = 0f;
            for (int i = 0; i < len; i++)
            {
                float t = (float)i / SR;
                ph += f / SR;
                ph -= Mathf.Floor(ph);
                float cutoff = 220f + 2200f * Mathf.Exp(-t / .06f);
                lp += (1f - Mathf.Exp(-2f * Mathf.PI * cutoff / SR)) * ((2f * ph - 1f) - lp);
                float env = (1f - Mathf.Exp(-t / .003f)) * Mathf.Exp(-t / .16f);
                n[i] = (lp * .7f + Mathf.Sin(2f * Mathf.PI * f * t) * .6f) * env;
            }
            return n;
        }

        private static void Put(float[] l, float[] r, float[] src, int start, float gain, float pan)
        {
            int n = l.Length;
            float a = (pan + 1f) * .25f * Mathf.PI;
            float gl = Mathf.Cos(a) * gain * 1.4142f;
            float gr = Mathf.Sin(a) * gain * 1.4142f;
            int idx = start % n;
            if (idx < 0) idx += n;
            for (int i = 0; i < src.Length; i++)
            {
                l[idx] += src[i] * gl;
                r[idx] += src[i] * gr;
                idx++;
                if (idx >= n) idx = 0;
            }
        }

        private static void PutStereo(float[] l, float[] r, float[] srcL, float[] srcR, int start, float gain)
        {
            int n = l.Length;
            int idx = start % n;
            for (int i = 0; i < srcL.Length; i++)
            {
                l[idx] += srcL[i] * gain;
                r[idx] += srcR[i] * gain;
                idx++;
                if (idx >= n) idx = 0;
            }
        }

        private IEnumerator BuildMusic()
        {
            const int bpm = 120;
            const int bars = 8;
            double step = SR * 60.0 / bpm / 4.0; // one 16th note
            int total = (int)System.Math.Round(step * 16 * bars); // 16 seconds
            float[] bdL = new float[total], bdR = new float[total], bmL = new float[total], bmR = new float[total];
            float[] edL = new float[total], edR = new float[total], emL = new float[total], emR = new float[total];

            // drum hits
            float[] kick = Buf(.4f);
            Thump(kick, 0f, 135f, 48f, .03f, .13f, 1f);
            NoiseB(kick, 0f, .006f, .25f, 0f, 2500f);
            float[] hatC = Buf(.1f);
            NoiseB(hatC, 0f, .022f, 1f, 0f, 7000f);
            float[] hatO = Buf(.4f);
            NoiseB(hatO, 0f, .11f, 1f, 0f, 6000f);
            float[] clap = Buf(.3f);
            NoiseB(clap, 0f, .01f, .8f, 5000f, 1000f);
            NoiseB(clap, .011f, .01f, .7f, 5000f, 1000f);
            NoiseB(clap, .022f, .012f, .8f, 5000f, 1000f);
            NoiseB(clap, .03f, .11f, .7f, 6000f, 900f);
            float[] snare = Buf(.3f);
            NoiseB(snare, 0f, .07f, 1f, 0f, 1800f);
            Thump(snare, 0f, 230f, 160f, .02f, .05f, .45f);
            float[] crash = Buf(1.4f);
            NoiseB(crash, 0f, .45f, 1f, 0f, 5500f);
            yield return null;

            // Am - F - C - G
            int[] roots = { 45, 41, 48, 43 };
            int[][] tris = { new[] { 57, 60, 64 }, new[] { 53, 57, 60 }, new[] { 60, 64, 67 }, new[] { 55, 59, 62 } };

            // warm pad, one pre-rendered stereo bar per chord
            float[][] padL = new float[4][];
            float[][] padR = new float[4][];
            for (int c = 0; c < 4; c++)
            {
                int plen = (int)(2.6f * SR);
                padL[c] = new float[plen];
                padR[c] = new float[plen];
                for (int m = 0; m < 3; m++)
                {
                    float f = Mf(tris[c][m]);
                    float w1 = 2f * Mathf.PI * f * .997f / SR;
                    float w2 = 2f * Mathf.PI * f * 1.003f / SR;
                    float p1 = 0f, p2 = 0f;
                    for (int i = 0; i < plen; i++)
                    {
                        float t = (float)i / SR;
                        float env = (1f - Mathf.Exp(-t / .15f)) * (t < 2f ? 1f : Mathf.Exp(-(t - 2f) / .12f)) * .33f;
                        padL[c][i] += (Mathf.Sin(p1) + .25f * Mathf.Sin(p1 * 2f)) * env;
                        padR[c][i] += (Mathf.Sin(p2) + .25f * Mathf.Sin(p2 * 2f)) * env;
                        p1 += w1;
                        p2 += w2;
                        if (p1 > 6.2831853f) p1 -= 6.2831853f;
                        if (p2 > 6.2831853f) p2 -= 6.2831853f;
                    }
                }
                yield return null;
            }

            int[] arpA = { 0, 1, 2, 1, 2, 1, 2, 3 };
            int[] arpB = { 1, 2, 3, 2, 4, 3, 2, 1 };
            List<int> kickPos = new List<int>();

            for (int bar = 0; bar < bars; bar++)
            {
                int c = bar % 4;
                int[] tri = tris[c];
                int root = roots[c];
                bool second = bar >= 4;
                int barStart = (int)System.Math.Round(step * 16 * bar);
                PutStereo(bmL, bmR, padL[c], padR[c], barStart, .16f);

                for (int s = 0; s < 16; s++)
                {
                    int pos = (int)System.Math.Round(step * (bar * 16 + s));

                    // ---- base layer: soft four-on-the-floor, off-beat hats, bouncing bass, 8th-note mallet arpeggio
                    if (s % 4 == 0)
                    {
                        Put(bdL, bdR, kick, pos, .62f, 0f);
                        kickPos.Add(pos);
                    }
                    else if ((bar % 2 == 1 && s == 10) || (bar % 4 == 3 && s == 14)) Put(bdL, bdR, kick, pos, .3f, 0f);
                    if (s % 4 == 2) Put(bdL, bdR, hatC, pos, .2f, .25f);
                    else if (s % 2 == 1) Put(bdL, bdR, hatC, pos, s % 4 == 3 ? .09f : .05f, -.3f);

                    int bass = -1;
                    switch (s)
                    {
                        case 0: case 3: case 8: case 12: bass = root; break;
                        case 6: case 14: bass = root + 12; break;
                        case 10: bass = root + 7; break;
                    }
                    if (bass > 0) Put(bdL, bdR, Note(bass, 4), pos, .5f, 0f);

                    if (s % 2 == 0)
                    {
                        int k = s / 2;
                        int idx = arpA[k];
                        int m = idx < 3 ? tri[idx] + 12 : tri[0] + 24;
                        Put(bmL, bmR, Note(m, 1), pos, .12f, k % 2 == 0 ? -.35f : .35f);
                    }

                    // ---- energy layer: claps, open + 16th hats, fast arpeggio, lead riff, snare fill
                    if (s == 4 || s == 12) Put(edL, edR, clap, pos, .36f, 0f);
                    if (s % 4 == 2) Put(edL, edR, hatO, pos, .15f, -.2f);
                    if (s % 2 == 1) Put(edL, edR, hatC, pos, .11f, s % 4 == 1 ? .3f : -.3f);
                    if (bar == 7 && s >= 8) Put(edL, edR, snare, pos, .12f + .045f * (s - 8), 0f);
                    if (bar == 3 && s >= 14) Put(edL, edR, snare, pos, .25f, 0f);

                    if (s % 2 == 1)
                    {
                        int k = s / 2;
                        int idx = arpB[k];
                        int m = idx < 3 ? tri[idx] + 12 : (idx == 3 ? tri[0] + 24 : tri[1] + 24);
                        Put(emL, emR, Note(m, 2), pos, .09f, k % 2 == 0 ? .4f : -.4f);
                    }
                    if (second && (s == 0 || s == 3 || s == 6 || s == 8 || s == 11 || s == 14))
                        Put(emL, emR, Note(tri[(s / 3) % 3] + 24, 3), pos, .10f, .15f);
                }
                if (bar == 0) Put(edL, edR, crash, barStart, .16f, 0f);
                yield return null;
            }

            // sidechain "pump": melodic parts duck on every main kick
            float[] duckEnv = new float[total];
            for (int i = 0; i < total; i++) duckEnv[i] = 1f;
            int tail = (int)(.3f * SR);
            for (int k = 0; k < kickPos.Count; k++)
                for (int i = 0; i < tail; i++)
                {
                    float d = 1f - .6f * Mathf.Exp(-i / (.09f * SR));
                    int idx = (kickPos[k] + i) % total;
                    if (d < duckEnv[idx]) duckEnv[idx] = d;
                }
            float pk = .001f;
            for (int i = 0; i < total; i++)
            {
                bdL[i] += bmL[i] * duckEnv[i];
                bdR[i] += bmR[i] * duckEnv[i];
                edL[i] += emL[i] * duckEnv[i];
                edR[i] += emR[i] * duckEnv[i];
                pk = Mathf.Max(pk, Mathf.Abs(bdL[i] + edL[i]), Mathf.Abs(bdR[i] + edR[i]));
            }
            float g = .8f / pk;
            yield return null;

            float[] inter = new float[total * 2];
            for (int i = 0; i < total; i++)
            {
                inter[2 * i] = bdL[i] * g;
                inter[2 * i + 1] = bdR[i] * g;
            }
            AudioClip bc = AudioClip.Create("Music Base", total, 2, SR, false);
            bc.SetData(inter, 0);
            yield return null;

            for (int i = 0; i < total; i++)
            {
                inter[2 * i] = edL[i] * g;
                inter[2 * i + 1] = edR[i] * g;
            }
            AudioClip ec = AudioClip.Create("Music Energy", total, 2, SR, false);
            ec.SetData(inter, 0);
            baseClip = bc;
            energyClip = ec;
            yield return null;
        }
    }
}
