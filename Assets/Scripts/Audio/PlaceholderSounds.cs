using System.Collections.Generic;
using UnityEngine;

namespace ArrowEscape.Audio
{
    /// <summary>
    /// Test sounds made from code: a short, different note/jingle for each SoundId, so you can hear every
    /// hook working before you have real files. Used automatically for any sound with no clips assigned.
    /// </summary>
    public static class PlaceholderSounds
    {
        private const int Rate = 44100;
        private static readonly Dictionary<SoundId, AudioClip> Cache = new Dictionary<SoundId, AudioClip>();

        private enum Wave { Sine, Triangle, Square }

        /// <summary>One note: frequency (Hz), start time and length (s). endFreq != 0 slides the pitch.</summary>
        private struct Note
        {
            public float Freq, Start, Length, EndFreq;
            public Note(float freq, float start, float length, float endFreq = 0f)
            { Freq = freq; Start = start; Length = length; EndFreq = endFreq; }
        }

        // Note frequencies (Hz)
        private const float C4 = 261.6f, E4 = 329.6f, G4 = 392f, C5 = 523.3f, E5 = 659.3f, G5 = 784f,
                            A5 = 880f, C6 = 1046.5f, D6 = 1174.7f;

        public static AudioClip Get(SoundId id)
        {
            if (Cache.TryGetValue(id, out var clip) && clip != null) return clip;
            clip = id switch
            {
                // quick rising "whoop" blip
                SoundId.ArrowEscape => Make(id, Wave.Sine, 0.35f, new Note(600f, 0f, 0.12f, 1300f)),
                // low dull thud, sliding down
                SoundId.ArrowBump   => Make(id, Wave.Square, 0.25f, new Note(160f, 0f, 0.14f, 90f)),
                // two notes going down: "uh-oh"
                SoundId.HeartLost   => Make(id, Wave.Triangle, 0.45f, new Note(E5, 0f, 0.12f), new Note(C5, 0.12f, 0.2f)),
                // one bright ping (pitch rises with the combo)
                SoundId.Combo       => Make(id, Wave.Triangle, 0.4f, new Note(A5, 0f, 0.12f)),
                // happy arpeggio up, last note held
                SoundId.Win         => Make(id, Wave.Triangle, 0.4f, new Note(C5, 0f, 0.1f), new Note(E5, 0.1f, 0.1f),
                                            new Note(G5, 0.2f, 0.1f), new Note(C6, 0.3f, 0.45f)),
                // sad three notes going down
                SoundId.Lose        => Make(id, Wave.Square, 0.18f, new Note(G4, 0f, 0.18f), new Note(E4, 0.18f, 0.18f),
                                            new Note(C4, 0.36f, 0.4f)),
                // soft two-note chord rising in
                SoundId.LevelStart  => Make(id, Wave.Sine, 0.3f, new Note(C5, 0f, 0.3f, E5), new Note(G5, 0.05f, 0.3f, C6)),
                // tiny tick
                SoundId.ButtonClick => Make(id, Wave.Sine, 0.35f, new Note(1500f, 0f, 0.035f)),
                // two quick high notes: "tik-tik"
                SoundId.Toggle      => Make(id, Wave.Sine, 0.35f, new Note(A5, 0f, 0.04f), new Note(D6, 0.05f, 0.05f)),
                _                   => Make(id, Wave.Sine, 0.3f, new Note(440f, 0f, 0.1f)),
            };
            Cache[id] = clip;
            return clip;
        }

        private static AudioClip _music;

        /// <summary>
        /// A calm 16-second loop made in code: soft pad chords (C - Am - F - G, 4 s each) with a slow, gentle
        /// arpeggio on top. Seamless: the fading tail of the last chord wraps onto the start.
        /// </summary>
        public static AudioClip Music()
        {
            if (_music != null) return _music;

            const float chordLength = 4f;
            float[][] chords =
            {
                new[] { 130.8f, 164.8f, 196.0f, 246.9f }, // Cmaj7 (C3 E3 G3 B3)
                new[] { 110.0f, 130.8f, 164.8f, 196.0f }, // Am7   (A2 C3 E3 G3)
                new[] { 87.3f, 110.0f, 130.8f, 164.8f },  // Fmaj7 (F2 A2 C3 E3)
                new[] { 98.0f, 123.5f, 146.8f, 196.0f },  // G     (G2 B2 D3 G3)
            };
            int samples = Mathf.RoundToInt(chordLength * chords.Length * Rate);
            var data = new float[samples];

            for (int c = 0; c < chords.Length; c++)
            {
                int start = Mathf.RoundToInt(c * chordLength * Rate);

                // Pad: each chord note as two slightly detuned sines (warm, slowly beating), slow swell in and out.
                int padLength = Mathf.RoundToInt((chordLength + 1.5f) * Rate); // overlaps into the next chord
                foreach (float f in chords[c])
                {
                    for (int i = 0; i < padLength; i++)
                    {
                        float t = i / (float)Rate;
                        float env = Mathf.Clamp01(t / 1.2f) * Mathf.Clamp01((chordLength + 1.5f - t) / 1.8f);
                        float s = Mathf.Sin(2f * Mathf.PI * f * t) + 0.6f * Mathf.Sin(2f * Mathf.PI * f * 1.003f * t);
                        data[(start + i) % samples] += s * env * 0.045f; // % = wrap the tail to the start (seamless)
                    }
                }

                // Arpeggio: chord notes two octaves up, one every 0.5 s, soft bell-like pluck.
                for (int k = 0; k < 8; k++)
                {
                    float f = chords[c][(k % 2 == 0 ? k / 2 : 3 - k / 2) % 4] * 4f; // up and down the chord
                    int noteStart = start + Mathf.RoundToInt(k * 0.5f * Rate);
                    int length = Mathf.RoundToInt(1.4f * Rate);
                    for (int i = 0; i < length; i++)
                    {
                        float t = i / (float)Rate;
                        float env = Mathf.Clamp01(t / 0.01f) * Mathf.Exp(-3.2f * t);
                        float s = Mathf.Sin(2f * Mathf.PI * f * t) + 0.25f * Mathf.Sin(4f * Mathf.PI * f * t);
                        data[(noteStart + i) % samples] += s * env * 0.05f;
                    }
                }
            }

            _music = AudioClip.Create("Placeholder_Music", samples, 1, Rate, false);
            _music.SetData(data, 0);
            return _music;
        }

        private static AudioClip Make(SoundId id, Wave wave, float volume, params Note[] notes)
        {
            float length = 0f;
            foreach (var n in notes) length = Mathf.Max(length, n.Start + n.Length);
            int samples = Mathf.CeilToInt((length + 0.02f) * Rate);
            var data = new float[samples];

            foreach (var n in notes)
            {
                int start = Mathf.RoundToInt(n.Start * Rate);
                int count = Mathf.RoundToInt(n.Length * Rate);
                double phase = 0;
                for (int i = 0; i < count && start + i < samples; i++)
                {
                    float t = i / (float)count;                                    // 0..1 through the note
                    float freq = n.EndFreq > 0f ? Mathf.Lerp(n.Freq, n.EndFreq, t) : n.Freq;
                    phase += freq / Rate;
                    float p = (float)(phase - System.Math.Floor(phase));          // 0..1 through one wave
                    float s = wave switch
                    {
                        Wave.Square   => p < 0.5f ? 1f : -1f,
                        Wave.Triangle => 4f * Mathf.Abs(p - 0.5f) - 1f,
                        _             => Mathf.Sin(p * Mathf.PI * 2f),
                    };
                    // Envelope: 5 ms fade in (no click), then an exponential fade out.
                    float attack = Mathf.Clamp01(i / (0.005f * Rate));
                    float decay = Mathf.Exp(-4f * t);
                    float tail = Mathf.Clamp01((count - i) / (0.01f * Rate)); // fade the very end to zero
                    data[start + i] += s * attack * decay * tail * volume;
                }
            }

            var clip = AudioClip.Create("Placeholder_" + id, samples, 1, Rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
