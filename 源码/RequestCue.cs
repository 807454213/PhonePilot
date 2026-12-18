using System;
using System.IO;
using System.Media;

internal static class RequestCue
{
    private static readonly MemoryStream sound = new MemoryStream(Wave());
    private static readonly SoundPlayer player = new SoundPlayer(sound);
    internal static byte[] Wave()
    {
        const int rate = 16000, count = 2880;
        using (var memory = new MemoryStream())
        using (var writer = new BinaryWriter(memory))
        {
            writer.Write(new[] { (byte)'R', (byte)'I', (byte)'F', (byte)'F' }); writer.Write(36 + count * 2);
            writer.Write(new[] { (byte)'W', (byte)'A', (byte)'V', (byte)'E', (byte)'f', (byte)'m', (byte)'t', (byte)' ' });
            writer.Write(16); writer.Write((short)1); writer.Write((short)1); writer.Write(rate); writer.Write(rate * 2); writer.Write((short)2); writer.Write((short)16);
            writer.Write(new[] { (byte)'d', (byte)'a', (byte)'t', (byte)'a' }); writer.Write(count * 2);
            for (int i = 0; i < count; i++)
            {
                double time = (double)i / rate, local = time < 0.09 ? time : time - 0.09;
                double envelope = Math.Max(0, Math.Min(1, Math.Min(local / 0.008, (0.09 - local) / 0.035)));
                writer.Write((short)(Math.Sin(2 * Math.PI * (time < 0.09 ? 660 : 880) * local) * envelope * 3900));
            }
            return memory.ToArray();
        }
    }
    internal static void Play()
    {
        try { player.Play(); }
        catch (InvalidOperationException) { }
        catch (System.ComponentModel.Win32Exception) { }
    }
}
