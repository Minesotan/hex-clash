namespace HexClash;

public enum Sfx { Select, Deselect, Grow, Jump, Invalid, Start, Win, Lose, Claim, Click, Connect }

/// <summary>
/// Procedurally synthesised sound effects (mono, 44.1 kHz float samples in [-1, 1]).
/// Everything is generated from oscillators and noise - no audio files are shipped.
/// </summary>
public static class SfxSynth
{
    public const int Rate = 44100;
    public const int FlipVariants = 7;

    public static float[] Create(Sfx sfx) => sfx switch
    {
        Sfx.Select => Select(),
        Sfx.Deselect => Deselect(),
        Sfx.Grow => Grow(),
        Sfx.Jump => Jump(),
        Sfx.Invalid => Invalid(),
        Sfx.Start => Start(),
        Sfx.Win => Win(),
        Sfx.Lose => Lose(),
        Sfx.Claim => Claim(),
        Sfx.Click => Click(),
        Sfx.Connect => Connect(),
        _ => new float[1],
    };

    /// <summary>The n-th chime in a capture chain; pitch climbs a major-pentatonic ladder.</summary>
    public static float[] Flip(int n)
    {
        int[] steps = { 0, 2, 4, 7, 9, 12, 14 };
        float f = 659.25f * MathF.Pow(2f, steps[Math.Clamp(n, 0, steps.Length - 1)] / 12f);
        var b = Buffer(0.5f);
        Tone(b, 0, 0.05f, f * 0.5f, f, 0.3f, Tri, 0.002f, 4f);
        Bell(b, 0.03f, f, 0.6f, 0.45f);
        return Normalize(b, 0.6f);
    }

    // ------------------------------------------------------------------ primitives

    private static float[] Buffer(float seconds) => new float[(int)(Rate * seconds)];

    private static void Tone(float[] buf, float start, float dur, float f0, float f1, float amp,
                             Func<float, float> wave, float attack = 0.004f, float decay = 6f, float vibrato = 0f)
    {
        int s0 = (int)(start * Rate), n = (int)(dur * Rate);
        double phase = 0;
        for (int i = 0; i < n && s0 + i < buf.Length; i++)
        {
            float t = i / (float)Rate, u = t / dur;
            float f = f0 * MathF.Pow(f1 / f0, u);
            if (vibrato > 0) f *= 1f + 0.06f * MathF.Sin(2 * MathF.PI * vibrato * t);
            phase += f / Rate;
            float env = MathF.Min(1f, t / attack) * MathF.Exp(-decay * u);
            env *= MathF.Min(1f, (dur - t) / 0.005f);
            buf[s0 + i] += amp * env * wave((float)(phase % 1.0));
        }
    }

    private static void Noise(float[] buf, float start, float dur, float amp, float cutoff0, float cutoff1, float decay = 3f)
    {
        var rng = new Random(1234);
        int s0 = (int)(start * Rate), n = (int)(dur * Rate);
        float lp = 0;
        for (int i = 0; i < n && s0 + i < buf.Length; i++)
        {
            float u = i / (float)n;
            float cutoff = cutoff0 * MathF.Pow(cutoff1 / cutoff0, u);
            float a = 1f - MathF.Exp(-2f * MathF.PI * cutoff / Rate);
            lp += a * ((float)rng.NextDouble() * 2f - 1f - lp);
            float env = MathF.Sin(MathF.PI * MathF.Min(1f, u * 4f) / 2f) * MathF.Exp(-decay * u);
            buf[s0 + i] += amp * env * lp;
        }
    }

    private static float Sine(float p) => MathF.Sin(2f * MathF.PI * p);
    private static float Tri(float p) => 4f * MathF.Abs(p - 0.5f) - 1f;
    private static float Square(float p) => p < 0.5f ? 0.6f : -0.6f;

    private static void Bell(float[] buf, float start, float f, float amp, float dur = 0.45f)
    {
        Tone(buf, start, dur, f, f, amp, Sine, 0.002f, 7f);
        Tone(buf, start, dur * 0.7f, f * 2.76f, f * 2.76f, amp * 0.35f, Sine, 0.002f, 10f);
        Tone(buf, start, dur * 0.4f, f * 5.4f, f * 5.4f, amp * 0.15f, Sine, 0.001f, 14f);
    }

    private static float[] Normalize(float[] buf, float peak = 0.9f)
    {
        float max = 0;
        foreach (var s in buf) max = MathF.Max(max, MathF.Abs(s));
        if (max > 0) for (int i = 0; i < buf.Length; i++) buf[i] *= peak / max;
        return buf;
    }

    // ------------------------------------------------------------------ effects

    private static float[] Select()
    {
        var b = Buffer(0.12f);
        Tone(b, 0, 0.06f, 880, 990, 0.5f, Tri, decay: 4f);
        Tone(b, 0.05f, 0.07f, 1320, 1400, 0.4f, Tri, decay: 5f);
        return Normalize(b, 0.45f);
    }

    private static float[] Deselect()
    {
        var b = Buffer(0.1f);
        Tone(b, 0, 0.09f, 990, 700, 0.5f, Tri, decay: 5f);
        return Normalize(b, 0.3f);
    }

    private static float[] Click()
    {
        var b = Buffer(0.06f);
        Tone(b, 0, 0.05f, 1500, 1100, 0.5f, Tri, 0.001f, 8f);
        return Normalize(b, 0.3f);
    }

    private static float[] Grow()
    {
        var b = Buffer(0.32f);
        Tone(b, 0, 0.22f, 260, 880, 0.7f, Sine, 0.003f, 3.5f, vibrato: 28f);
        Tone(b, 0, 0.18f, 520, 1760, 0.18f, Tri, 0.003f, 5f);
        Tone(b, 0, 0.12f, 110, 90, 0.5f, Sine, 0.002f, 6f);
        Bell(b, 0.12f, 1318.5f, 0.2f, 0.2f);
        return Normalize(b, 0.75f);
    }

    private static float[] Jump()
    {
        var b = Buffer(0.45f);
        Noise(b, 0, 0.26f, 0.9f, 600, 5000, 1.5f);
        Tone(b, 0, 0.24f, 400, 1500, 0.35f, Sine, 0.01f, 1.5f);
        Tone(b, 0.24f, 0.18f, 180, 70, 0.9f, Sine, 0.002f, 6f);
        Noise(b, 0.24f, 0.08f, 0.4f, 2500, 400, 6f);
        Bell(b, 0.26f, 987.8f, 0.2f, 0.18f);
        return Normalize(b, 0.8f);
    }

    private static float[] Invalid()
    {
        var b = Buffer(0.2f);
        Tone(b, 0, 0.08f, 160, 150, 0.6f, Square, 0.003f, 2f);
        Tone(b, 0.09f, 0.1f, 120, 110, 0.6f, Square, 0.003f, 2f);
        return Normalize(b, 0.3f);
    }

    private static float[] Start()
    {
        var b = Buffer(0.7f);
        float[] notes = { 523.25f, 659.25f, 783.99f };
        for (int i = 0; i < notes.Length; i++) Bell(b, i * 0.09f, notes[i], 0.5f, 0.45f);
        Noise(b, 0, 0.3f, 0.15f, 300, 4000, 2f);
        return Normalize(b, 0.65f);
    }

    private static float[] Connect()
    {
        var b = Buffer(0.5f);
        Bell(b, 0, 783.99f, 0.5f, 0.3f);
        Bell(b, 0.1f, 1174.66f, 0.5f, 0.4f);
        return Normalize(b, 0.55f);
    }

    private static float[] Win()
    {
        var b = Buffer(1.6f);
        float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f, 1318.5f };
        for (int i = 0; i < notes.Length; i++) Bell(b, i * 0.11f, notes[i], 0.5f, 0.6f);
        foreach (var f in new[] { 523.25f, 659.25f, 783.99f, 1046.5f })
            Tone(b, 0.55f, 1.0f, f, f, 0.18f, Tri, 0.02f, 3f, vibrato: 5f);
        return Normalize(b, 0.8f);
    }

    private static float[] Lose()
    {
        var b = Buffer(1.4f);
        float[] notes = { 392f, 349.23f, 311.13f, 261.63f };
        for (int i = 0; i < notes.Length; i++)
            Tone(b, i * 0.22f, i == notes.Length - 1 ? 0.7f : 0.3f, notes[i], notes[i] * 0.98f, 0.5f, Tri, 0.01f, 2.5f, vibrato: 4f);
        Tone(b, 0.66f, 0.7f, 130.8f, 120f, 0.4f, Sine, 0.01f, 2f);
        return Normalize(b, 0.7f);
    }

    private static float[] Claim()
    {
        var b = Buffer(0.9f);
        Noise(b, 0, 0.8f, 0.4f, 200, 6000, 1.2f);
        Tone(b, 0, 0.8f, 200, 1200, 0.3f, Tri, 0.05f, 1.5f);
        return Normalize(b, 0.55f);
    }
}
