using System.Diagnostics;
using Microsoft.Xna.Framework.Audio;

namespace HexClash.Audio;

/// <summary>Turns the synthesised effects into MonoGame SoundEffects and plays them, optionally delayed.</summary>
public sealed class SoundBank : IDisposable
{
    private readonly Dictionary<Sfx, SoundEffect> _effects = new();
    private readonly SoundEffect[] _flips = new SoundEffect[SfxSynth.FlipVariants];
    private readonly List<(double At, SoundEffect Fx, float Gain)> _pending = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    public bool Enabled { get; set; } = true;
    public float Volume { get; set; } = 0.7f;
    public bool Available { get; }

    public SoundBank()
    {
        try
        {
            foreach (Sfx s in Enum.GetValues<Sfx>()) _effects[s] = ToEffect(SfxSynth.Create(s));
            for (int i = 0; i < _flips.Length; i++) _flips[i] = ToEffect(SfxSynth.Flip(i));
            Available = true;
        }
        catch (Exception)
        {
            // No audio device (e.g. headless or broken driver) - play silently.
            Available = false;
        }
    }

    public void Play(Sfx sfx, int delayMs = 0, float gain = 1f)
    {
        if (Available) Queue(_effects[sfx], delayMs, gain);
    }

    public void PlayFlip(int n, int delayMs)
    {
        if (Available) Queue(_flips[Math.Clamp(n, 0, _flips.Length - 1)], delayMs, 0.8f);
    }

    /// <summary>Drops any sounds scheduled for the future (e.g. when leaving a game).</summary>
    public void CancelPending() => _pending.Clear();

    private void Queue(SoundEffect fx, int delayMs, float gain)
    {
        if (!Enabled) return;
        if (delayMs <= 0) Fire(fx, gain);
        else _pending.Add((_clock.Elapsed.TotalMilliseconds + delayMs, fx, gain));
    }

    public void Update()
    {
        if (_pending.Count == 0) return;
        double now = _clock.Elapsed.TotalMilliseconds;
        for (int i = _pending.Count - 1; i >= 0; i--)
        {
            if (_pending[i].At > now) continue;
            Fire(_pending[i].Fx, _pending[i].Gain);
            _pending.RemoveAt(i);
        }
    }

    private void Fire(SoundEffect fx, float gain)
    {
        if (!Enabled) return;
        try { fx.Play(Math.Clamp(Volume * gain, 0f, 1f), 0f, 0f); }
        catch (InstancePlayLimitException) { /* too many at once; skip */ }
    }

    private static SoundEffect ToEffect(float[] samples)
    {
        var bytes = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            short s = (short)(Math.Clamp(samples[i], -1f, 1f) * short.MaxValue);
            bytes[i * 2] = (byte)s;
            bytes[i * 2 + 1] = (byte)(s >> 8);
        }
        return new SoundEffect(bytes, SfxSynth.Rate, AudioChannels.Mono);
    }

    public void Dispose()
    {
        foreach (var e in _effects.Values) e.Dispose();
        foreach (var e in _flips) e?.Dispose();
    }
}
