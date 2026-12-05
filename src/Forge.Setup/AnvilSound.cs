using System.IO;
using System.Media;

namespace BadcoolForge.Setup;

/// <summary>
/// A short anvil "ting", made in code (no sound file, no licence): a few inharmonic partials
/// like struck steel, each fading at its own speed, after a tiny hammer click. About 0.9 s, quiet.
/// </summary>
internal static class AnvilSound
{
    private static readonly Lazy<byte[]> Wav = new(Make);

    public static void Play()
    {
        try
        {
            using var player = new SoundPlayer(new MemoryStream(Wav.Value));
            player.Play();
        }
        catch
        {
            // No sound device (servers, remote sessions): silence is fine.
        }
    }

    private static byte[] Make()
    {
        const int rate = 44100;
        const double length = 0.9;
        var samples = (int)(rate * length);
        double[] freq = [1318, 2795, 4211, 6120];
        double[] amp = [1.0, 0.55, 0.32, 0.18];
        double[] decay = [3.4, 5.5, 8.0, 11.0];
        var noise = new Random(7);

        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        w.Write("RIFF"u8);
        w.Write(36 + samples * 2);
        w.Write("WAVEfmt "u8);
        w.Write(16);
        w.Write((short)1);
        w.Write((short)1);
        w.Write(rate);
        w.Write(rate * 2);
        w.Write((short)2);
        w.Write((short)16);
        w.Write("data"u8);
        w.Write(samples * 2);
        for (var i = 0; i < samples; i++)
        {
            var t = (double)i / rate;
            var attack = Math.Min(1, t / 0.002);
            var s = 0.0;
            for (var p = 0; p < freq.Length; p++)
            {
                s += amp[p] * Math.Exp(-decay[p] * t) * Math.Sin(2 * Math.PI * freq[p] * t);
            }

            var click = t < 0.008 ? (noise.NextDouble() * 2 - 1) * 0.35 * (1 - t / 0.008) : 0;
            var v = (s / 2.05 * attack + click) * 0.32;
            w.Write((short)Math.Clamp(v * short.MaxValue, short.MinValue, short.MaxValue));
        }

        w.Flush();
        return ms.ToArray();
    }
}
