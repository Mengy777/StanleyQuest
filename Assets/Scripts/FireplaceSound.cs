using UnityEngine;

namespace OfficeQuest
{
    // A short, spatial mechanical effect for the moving fireplace panels.
    public static class FireplaceSound
    {
        private static AudioClip clip;
        public static AudioClip Clip
        {
            get
            {
                if (clip != null) return clip;
                const int rate = 24000;
                const float duration = 4.1f;
                var samples = new float[(int)(rate * duration)];
                uint seed = 1731;
                float low = 0, grit = 0, phase = 0;
                float[] onsets = { .02f, .51f, 2.02f, 3.65f };
                for (int i = 0; i < samples.Length; i++)
                {
                    float t = i / (float)rate;
                    seed = 1664525u * seed + 1013904223u;
                    float noise = ((seed >> 8) / 8388607.5f) - 1;
                    low += .018f * (noise - low);
                    grit += .22f * (noise - grit);
                    float envelope = Mathf.Clamp01(t / .09f) * Mathf.Clamp01((duration - t) / .45f);
                    float motion = .65f + .35f * Mathf.Sin(2 * Mathf.PI * (1.7f * t + .08f * t * t));
                    phase += (2 * Mathf.PI / rate) * (54 + 11 * Mathf.Sin(2 * Mathf.PI * .8f * t));
                    float impact = 0;
                    foreach (float onset in onsets)
                    {
                        float age = t - onset;
                        if (age >= 0 && age < .28f)
                            impact += Mathf.Exp(-age * 24) * (Mathf.Sin(2 * Mathf.PI * 112 * age) * .18f + grit * .1f);
                    }
                    samples[i] = Mathf.Clamp(envelope * (motion * (low * 1.9f + grit * .09f +
                        Mathf.Sin(phase) * .10f) + impact), -.9f, .9f);
                }
                clip = AudioClip.Create("Fireplace stone mechanism", samples.Length, 1, rate, false);
                clip.SetData(samples, 0);
                return clip;
            }
        }

        public static AudioSource CreateSource(Transform anchor)
        {
            var source = anchor.gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 1;
            source.minDistance = .8f;
            source.maxDistance = 16f;
            source.volume = .7f;
            return source;
        }
    }
}
