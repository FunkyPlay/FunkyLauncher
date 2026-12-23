// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.IO.Compression;
using System.Text;

namespace FunkyLauncher.Services;

/// <summary>
/// a Bethesda strings file (.strings / .dlstrings / .ilstrings) made from the
/// files the player has (the author's plugin, the translator's file). The header and the directory (ids and offsets,
/// numbers only) are carried as they are; every string is a reference into a basis where the same bytes are, or our own
/// bytes. Format "FPSD" + version 1 + zlib(ops): 'h'/'l' length(4) bytes, 'r' basis(1) offset(4) length(4), '.' end.
/// Made by the tool strdelta.py (Моддинг\Starfield\Переводы разницей).
/// </summary>
public static class StringsDelta
{
    public static bool Is(byte[] delta) => delta.Length >= 5 && Encoding.ASCII.GetString(delta, 0, 4) == "FPSD";

    public static byte[] Apply(byte[] deltaFile, IReadOnlyList<byte[]> bases)
    {
        if (!Is(deltaFile) || deltaFile[4] != 1) throw new InvalidDataException("not a FunkyPlay strings delta");
        byte[] d;
        using (var z = new ZLibStream(new MemoryStream(deltaFile, 5, deltaFile.Length - 5), CompressionMode.Decompress))
        using (var ms = new MemoryStream()) { z.CopyTo(ms); d = ms.ToArray(); }
        var o = new MemoryStream();
        var p = 0;
        while (true)
        {
            var op = d[p++];
            switch (op)
            {
                case (byte)'h':
                case (byte)'l':
                {
                    var n = (int)BitConverter.ToUInt32(d, p); p += 4;
                    o.Write(d, p, n); p += n;
                    break;
                }
                case (byte)'r':
                {
                    var b = bases[d[p]]; var at = (int)BitConverter.ToUInt32(d, p + 1); var n = (int)BitConverter.ToUInt32(d, p + 5); p += 9;
                    if (at < 0 || n < 0 || at + n > b.Length) throw new InvalidDataException("the basis is shorter than the delta needs");
                    o.Write(b, at, n);
                    break;
                }
                case (byte)'.': return o.ToArray();
                default: throw new InvalidDataException("bad delta op");
            }
        }
    }
}
