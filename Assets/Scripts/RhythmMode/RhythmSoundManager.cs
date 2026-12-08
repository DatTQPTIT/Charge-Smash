using UnityEngine;

namespace ChargeAndSmash.RhythmMode
{
    public class RhythmSoundManager : MonoBehaviour
    {
        public static RhythmSoundManager Instance { get; private set; }

        private AudioSource audioSource;
        private AudioSource chargeAudioSource;

        private void Awake()
        {
            if (Instance == null) Instance = this;
            else Destroy(gameObject);

            audioSource = gameObject.AddComponent<AudioSource>();
            chargeAudioSource = gameObject.AddComponent<AudioSource>();
            chargeAudioSource.loop = true;
        }

        public void PlaySmash()
        {
            AudioClip clip = CreateToneClip(160f, 0.14f, ToneType.NoiseSmash);
            audioSource.PlayOneShot(clip, 0.9f);
        }

        public void PlayPerfect()
        {
            AudioClip clip = CreateToneClip(988f, 0.4f, ToneType.SineChime);
            audioSource.PlayOneShot(clip, 1.0f);
        }

        public void PlayWeakSmash()
        {
            AudioClip clip = CreateToneClip(130f, 0.18f, ToneType.ThudCrack);
            audioSource.PlayOneShot(clip, 0.85f);
        }

        public void PlayOvercharge()
        {
            AudioClip clip = CreateToneClip(220f, 0.35f, ToneType.ZapOvercharge);
            audioSource.PlayOneShot(clip, 0.95f);
        }

        public void PlayMiss()
        {
            AudioClip clip = CreateToneClip(150f, 0.28f, ToneType.MissBuzz);
            audioSource.PlayOneShot(clip, 0.75f);
        }

        public void StartChargeSound()
        {
            if (!chargeAudioSource.isPlaying)
            {
                AudioClip clip = CreateToneClip(360f, 1.0f, ToneType.SineHum);
                chargeAudioSource.clip = clip;
                chargeAudioSource.volume = 0.35f;
                chargeAudioSource.pitch = 1.0f;
                chargeAudioSource.Play();
            }
        }

        public void UpdateChargePitch(float progress)
        {
            if (chargeAudioSource.isPlaying)
            {
                chargeAudioSource.pitch = Mathf.Lerp(1.0f, 1.8f, Mathf.Clamp01(progress));
            }
        }

        public void StopChargeSound()
        {
            if (chargeAudioSource.isPlaying)
            {
                chargeAudioSource.Stop();
            }
        }

        private enum ToneType { SineHum, SineChime, ThudCrack, ZapOvercharge, MissBuzz, NoiseSmash }

        private AudioClip CreateToneClip(float frequency, float duration, ToneType type)
        {
            int sampleRate = 44100;
            int sampleCount = Mathf.CeilToInt(sampleRate * duration);
            float[] samples = new float[sampleCount];

            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / sampleRate;
                float env = 1.0f - (t / duration);

                switch (type)
                {
                    case ToneType.SineHum:
                        samples[i] = Mathf.Sin(2 * Mathf.PI * (frequency + t * 300f) * t) * 0.3f;
                        break;
                    case ToneType.SineChime:
                        float harmonic1 = Mathf.Sin(2 * Mathf.PI * frequency * t);
                        float harmonic2 = 0.5f * Mathf.Sin(2 * Mathf.PI * frequency * 1.5f * t);
                        float harmonic3 = 0.3f * Mathf.Sin(2 * Mathf.PI * frequency * 2.0f * t);
                        samples[i] = (harmonic1 + harmonic2 + harmonic3) * env * 0.5f;
                        break;
                    case ToneType.ThudCrack:
                        float thud = Mathf.Sin(2 * Mathf.PI * (frequency - t * 40f) * t);
                        float crack = (Random.Range(-1f, 1f) * 0.3f);
                        samples[i] = (thud * 0.7f + crack * 0.3f) * env * 0.8f;
                        break;
                    case ToneType.ZapOvercharge:
                        float zap = Mathf.Sign(Mathf.Sin(2 * Mathf.PI * (frequency + t * 400f) * t));
                        float distortion = Random.Range(-0.4f, 0.4f);
                        samples[i] = (zap * 0.4f + distortion * 0.6f) * Mathf.Min(1f, env * 1.4f) * 0.7f;
                        break;
                    case ToneType.MissBuzz:
                        float freqSlide = Mathf.Lerp(frequency, 80f, t / duration);
                        float buzz = Mathf.Sign(Mathf.Sin(2 * Mathf.PI * freqSlide * t)) * 0.3f;
                        samples[i] = buzz * env;
                        break;
                    case ToneType.NoiseSmash:
                        float noise = Random.Range(-0.6f, 0.6f);
                        float lowBoom = Mathf.Sin(2 * Mathf.PI * 90f * t) * 0.7f;
                        samples[i] = (noise * 0.5f + lowBoom * 0.5f) * env;
                        break;
                }
            }

            AudioClip clip = AudioClip.Create("RhythmSfx_" + type, sampleCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
