using UnityEngine;

namespace ChargeAndSmash
{
    public class SoundManager : MonoBehaviour
    {
        public static SoundManager Instance { get; private set; }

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
            // Synthesize smash impact sound
            AudioClip clip = CreateToneClip(180f, 0.12f, ToneType.NoiseSmash);
            audioSource.PlayOneShot(clip, 0.8f);
        }

        public void PlayPerfect()
        {
            // Synthesize high chime
            AudioClip clip = CreateToneClip(880f, 0.35f, ToneType.SineChime);
            audioSource.PlayOneShot(clip, 1.0f);
        }

        public void PlayMiss()
        {
            // Synthesize miss buzz
            AudioClip clip = CreateToneClip(120f, 0.25f, ToneType.SquareBuzz);
            audioSource.PlayOneShot(clip, 0.7f);
        }

        public void StartChargeSound()
        {
            if (!chargeAudioSource.isPlaying)
            {
                AudioClip clip = CreateToneClip(440f, 1.0f, ToneType.SineHum);
                chargeAudioSource.clip = clip;
                chargeAudioSource.volume = 0.4f;
                chargeAudioSource.Play();
            }
        }

        public void StopChargeSound()
        {
            if (chargeAudioSource.isPlaying)
            {
                chargeAudioSource.Stop();
            }
        }

        private enum ToneType { SineHum, SineChime, SquareBuzz, NoiseSmash }

        private AudioClip CreateToneClip(float frequency, float duration, ToneType type)
        {
            int sampleRate = 44100;
            int sampleCount = Mathf.CeilToInt(sampleRate * duration);
            float[] samples = new float[sampleCount];

            for (int i = 0; i < sampleCount; i++)
            {
                float t = (float)i / sampleRate;
                float env = 1.0f - (t / duration); // Decay envelope

                if (type == ToneType.SineHum)
                {
                    samples[i] = Mathf.Sin(2 * Mathf.PI * (frequency + t * 200f) * t) * 0.3f;
                }
                else if (type == ToneType.SineChime)
                {
                    samples[i] = (Mathf.Sin(2 * Mathf.PI * frequency * t) + 0.5f * Mathf.Sin(2 * Mathf.PI * frequency * 1.5f * t)) * env * 0.5f;
                }
                else if (type == ToneType.SquareBuzz)
                {
                    float val = Mathf.Sin(2 * Mathf.PI * frequency * t) > 0 ? 0.3f : -0.3f;
                    samples[i] = val * env;
                }
                else if (type == ToneType.NoiseSmash)
                {
                    float noise = Random.Range(-0.5f, 0.5f);
                    float tone = Mathf.Sin(2 * Mathf.PI * frequency * t);
                    samples[i] = (noise * 0.7f + tone * 0.3f) * env;
                }
            }

            AudioClip clip = AudioClip.Create("SynthClip", sampleCount, 1, sampleRate, false);
            clip.SetData(samples, 0);
            return clip;
        }
    }
}
