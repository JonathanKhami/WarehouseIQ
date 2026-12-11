using UnityEngine;

namespace WarehouseIQ.Runtime
{
    /// <summary>
    /// Procedurally generated audio, so the project needs no audio asset files:
    ///  - an ambient "warehouse floor" loop (low machinery hum + soft synth pad),
    ///  - short sound effects for deliveries, priority orders, alerts, charging and UI clicks.
    /// Every clip is synthesized once at startup with AudioClip.Create from sine waves and envelopes.
    /// </summary>
    public sealed class AudioManager : MonoBehaviour
    {
        [Range(0f, 1f)] public float musicVolume = 0.22f;
        [Range(0f, 1f)] public float effectsVolume = 0.55f;

        private AudioSource musicSource;
        private AudioSource effectsSource;
        private AudioClip ambient, delivery, priority, alert, charged, click, winJingle, loseJingle;
        private float lastAlertTime = -10f, lastDeliveryTime = -10f;
        private const int SampleRate = 44100;

        public bool Muted { get; private set; }

        private void Awake()
        {
            musicSource = gameObject.AddComponent<AudioSource>();
            musicSource.loop = true;
            musicSource.playOnAwake = false;
            musicSource.volume = musicVolume;
            effectsSource = gameObject.AddComponent<AudioSource>();
            effectsSource.playOnAwake = false;
            effectsSource.volume = effectsVolume;

            ambient = BuildAmbientLoop();
            delivery = Tones("delivery", new[] { 880f, 1318.5f }, 0.09f, 0.35f);
            priority = Tones("priority", new[] { 659.3f, 987.8f, 659.3f }, 0.08f, 0.3f);
            alert = Tones("alert", new[] { 440f, 349.2f }, 0.14f, 0.35f, square: true);
            charged = Tones("charged", new[] { 523.3f, 659.3f, 784f, 1046.5f }, 0.07f, 0.3f);
            click = Tones("click", new[] { 1500f }, 0.025f, 0.2f);
            winJingle = Tones("win", new[] { 523.3f, 659.3f, 784f, 1046.5f, 1318.5f }, 0.13f, 0.35f);
            loseJingle = Tones("lose", new[] { 392f, 349.2f, 311.1f, 261.6f }, 0.18f, 0.35f);
        }

        private void Start()
        {
            musicSource.clip = ambient;
            musicSource.Play();
        }

        public void ToggleMute()
        {
            Muted = !Muted;
            AudioListener.volume = Muted ? 0f : 1f;
        }

        public void PlayDelivery()
        {
            // Rate-limit so 8x speed does not turn into a wall of chimes.
            if (Time.unscaledTime - lastDeliveryTime < 0.15f) return;
            lastDeliveryTime = Time.unscaledTime;
            Play(delivery, 0.8f);
        }

        public void PlayPriorityOrder() => Play(priority, 0.7f);
        public void PlayChargeComplete() => Play(charged, 0.5f);
        public void PlayUiClick() => Play(click, 0.5f);

        public void PlayAlert()
        {
            if (Time.unscaledTime - lastAlertTime < 1.0f) return;
            lastAlertTime = Time.unscaledTime;
            Play(alert, 0.6f);
        }

        public void PlayShiftEnd(bool won) => Play(won ? winJingle : loseJingle, 0.9f);

        private void Play(AudioClip clip, float volume)
        {
            if (clip != null && effectsSource != null) effectsSource.PlayOneShot(clip, volume);
        }

        // ---- Synthesis ----

        /// <summary>A sequence of short tones with a quick attack and exponential decay.</summary>
        private static AudioClip Tones(string name, float[] frequencies, float noteLength, float amplitude, bool square = false)
        {
            int noteSamples = Mathf.CeilToInt(noteLength * SampleRate);
            int tail = Mathf.CeilToInt(0.12f * SampleRate);
            var data = new float[noteSamples * frequencies.Length + tail];
            for (int n = 0; n < frequencies.Length; n++)
            {
                int offset = n * noteSamples;
                int length = noteSamples + tail;
                for (int i = 0; i < length && offset + i < data.Length; i++)
                {
                    float t = i / (float)SampleRate;
                    float envelope = Mathf.Min(1f, t / 0.005f) * Mathf.Exp(-t * 18f);
                    float phase = 2f * Mathf.PI * frequencies[n] * t;
                    float wave = square ? Mathf.Sign(Mathf.Sin(phase)) * 0.5f : Mathf.Sin(phase) + 0.3f * Mathf.Sin(phase * 2f);
                    data[offset + i] += wave * envelope * amplitude;
                }
            }
            var clip = AudioClip.Create(name, data.Length, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>
        /// 8-second seamless loop: a 55 Hz machinery hum with slow tremolo, plus a soft minor-seventh
        /// pad (A, C, E, G) whose voices fade in and out. All frequencies complete whole cycles in
        /// 8 s, so the loop point has no click.
        /// </summary>
        private static AudioClip BuildAmbientLoop()
        {
            const float seconds = 8f;
            int count = Mathf.RoundToInt(seconds * SampleRate);
            var data = new float[count];
            float[] pad = { 220f, 261.625f, 329.625f, 392f };
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)SampleRate;
                float hum = 0.30f * Mathf.Sin(2f * Mathf.PI * 55f * t) * (0.8f + 0.2f * Mathf.Sin(2f * Mathf.PI * 0.25f * t));
                hum += 0.08f * Mathf.Sin(2f * Mathf.PI * 110f * t);
                float padSum = 0f;
                for (int v = 0; v < pad.Length; v++)
                {
                    // Each voice swells at a different time in the loop.
                    float swell = 0.5f - 0.5f * Mathf.Cos(2f * Mathf.PI * (t / seconds + v * 0.25f));
                    padSum += Mathf.Sin(2f * Mathf.PI * pad[v] * t) * swell;
                }
                data[i] = (hum + 0.06f * padSum) * 0.5f;
            }
            var clip = AudioClip.Create("ambient", count, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
