using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace HexClash;

public enum Sfx { Select, Deselect, Grow, Jump, Invalid, Start, Win, Lose, Claim }

/// <summary>
/// Procedurally synthesised sound effects mixed through a single NAudio output,
/// so several effects (e.g. a chain of piece flips) can overlap.
/// </summary>
public sealed class SoundEngine : IDisposable
{
    private const int Rate = 44100;
    private static readonly WaveFormat Format = WaveFormat.CreateIeeeFloatWaveFormat(Rate, 1);

    private readonly WaveOutEvent? _out;
    private readonly MixingSampleProvider? _mixer;
    private readonly Dictionary<Sfx, float[]> _sounds = new();
    private readonly float[][] _flips; // conversion chimes, rising in pitch

    public bool Muted { get; set; }
    public float Volume { get; set; } = 0.6f;
    public bool Available => _out != null;

    public SoundEngine()
    {
        _sounds[Sfx.Select] = Select();
        _sounds[Sfx.Deselect] = Deselect();
        _sounds[Sfx.Grow] = Grow();
        _sounds[Sfx.Jump] = Jump();
        _sounds[Sfx.Invalid] = Invalid();
        _sounds[Sfx.Start] = Start();
        _sounds[Sfx.Win] = Win();
        _sounds[Sfx.Lose] = Lose();
        _sounds[Sfx.Claim] = Claim();

        // Major-pentatonic ladder so successive flips climb musically.
        int[] steps = { 0, 2, 4, 7, 9, 12, 14 };
        _flips = steps.Select(s => Flip(659.25f * MathF.Pow(2f, s / 12f))).ToArray();

        try
        {
            _mixer = new MixingSampleProvider(Format) { ReadFully = true };
            _out = new WaveOutEvent { DesiredLatency = 70, NumberOfBuffers = 3 };
            _out.Init(_mixer);
            _out.Play();
        }
        catch
        {
            // No audio device - run silently.
            _out?.Dispose();
            _out = null;
            _mixer = null;
        }
    }

    public void Play(Sfx sfx, int delayMs = 0, float gain = 1f) => Enqueue(_sounds[sfx], delayMs, gain);

    /// <summary>Plays the n-th chime in a capture chain (pitch rises with n).</summary>
    public void PlayFlip(int n, int delayMs) => Enqueue(_flips[Math.Min(n, _flips.Length - 1)], delayMs, 0.8f);

    private void Enqueue(float[] data, int delayMs, float gain)
    {
        if (Muted || _mixer == null) return;
        ISampleProvider src = new BufferProvider(data, Volume * gain);
        if (delayMs > 0) src = new OffsetSampleProvider(src) { DelayBy = TimeSpan.FromMilliseconds(delayMs) };
        _mixer.AddMixerInput(src);
    }

    public void Dispose()
    {
        _out?.Stop();
        _out?.Dispose();
    }

    private sealed class BufferProvider : ISampleProvider
    {
        private readonly float[] _data;
        private readonly float _gain;
        private int _pos;
        public BufferProvider(float[] data, float gain) { _data = data; _gain = gain; }
        public WaveFormat WaveFormat => Format;
        public int Read(float[] buffer, int offset, int count)
        {
            int n = Math.Min(count, _data.Length - _pos);
            for (int i = 0; i < n; i++) buffer[offset + i] = _data[_pos + i] * _gain;
            _pos += n;
            return n;
        }
    }

    // =====================================================================
    // Synthesis
    // =====================================================================

    private static float[] Buffer(float seconds) => new float[(int)(Rate * seconds)];

    /// <summary>Adds a tone whose pitch glides exponentially from f0 to f1, with attack/exponential-decay envelope.</summary>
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
            env *= MathF.Min(1f, (dur - t) / 0.005f); // de-click tail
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
            float a = 1f - MathF.Exp(-2f * MathF.PI * cutoff / Rate); // one-pole low-pass
            lp += a * ((float)rng.NextDouble() * 2f - 1f - lp);
            float env = MathF.Sin(MathF.PI * MathF.Min(1f, u * 4f) / 2f) * MathF.Exp(-decay * u);
            buf[s0 + i] += amp * env * lp;
        }
    }

    private static float Sine(float p) => MathF.Sin(2f * MathF.PI * p);
    private static float Tri(float p) => 4f * MathF.Abs(p - 0.5f) - 1f;
    private static float Square(float p) => p < 0.5f ? 0.6f : -0.6f;

    /// <summary>Inharmonic partials give a glassy bell.</summary>
    private static void Bell(float[] buf, float start, float f, float amp, float dur = 0.45f)
    {
        Tone(buf, start, dur, f, f, amp, Sine, 0.002f, 7f);
        Tone(buf, start, dur * 0.7f, f * 2.76f, f * 2.76f, amp * 0.35f, Sine, 0.002f, 10f);
        Tone(buf, start, dur * 0.4f, f * 5.4f, f * 5.4f, amp * 0.15f, Sine, 0.001f, 14f);
    }

    private static float[] Normalize(float[] buf, float peak = 0.9f)
    {
        float max = buf.Max(MathF.Abs);
        if (max > 0) for (int i = 0; i < buf.Length; i++) buf[i] *= peak / max;
        return buf;
    }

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

    private static float[] Grow()
    {
        var b = Buffer(0.32f);
        // Bubbly "bloop": fast upward glide with wobble, plus soft sub thump.
        Tone(b, 0, 0.22f, 260, 880, 0.7f, Sine, 0.003f, 3.5f, vibrato: 28f);
        Tone(b, 0, 0.18f, 520, 1760, 0.18f, Tri, 0.003f, 5f);
        Tone(b, 0, 0.12f, 110, 90, 0.5f, Sine, 0.002f, 6f);
        Bell(b, 0.12f, 1318.5f, 0.2f, 0.2f);
        return Normalize(b, 0.75f);
    }

    private static float[] Jump()
    {
        var b = Buffer(0.45f);
        // Whoosh up and over...
        Noise(b, 0, 0.26f, 0.9f, 600, 5000, 1.5f);
        Tone(b, 0, 0.24f, 400, 1500, 0.35f, Sine, 0.01f, 1.5f);
        // ...and land.
        Tone(b, 0.24f, 0.18f, 180, 70, 0.9f, Sine, 0.002f, 6f);
        Noise(b, 0.24f, 0.08f, 0.4f, 2500, 400, 6f);
        Bell(b, 0.26f, 987.8f, 0.2f, 0.18f);
        return Normalize(b, 0.8f);
    }

    private static float[] Flip(float f)
    {
        var b = Buffer(0.5f);
        Tone(b, 0, 0.05f, f * 0.5f, f, 0.3f, Tri, 0.002f, 4f); // quick "zip" into the chime
        Bell(b, 0.03f, f, 0.6f, 0.45f);
        return Normalize(b, 0.6f);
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

    private static float[] Win()
    {
        var b = Buffer(1.6f);
        float[] notes = { 523.25f, 659.25f, 783.99f, 1046.5f, 1318.5f };
        for (int i = 0; i < notes.Length; i++) Bell(b, i * 0.11f, notes[i], 0.5f, 0.6f);
        // Sustained final chord.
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
