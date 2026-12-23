// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace FunkyLauncher.Services;

/// <summary>
/// our translation of a plugin
/// as a delta to the author's own file, record by record. The delta holds only what is ours: the new subrecords (our
/// texts) and a few changed bytes of data subrecords; every record and subrecord that is the author's is a reference
/// into the author's file the player downloaded from Nexus. Changed compressed records are compressed again on the
/// player's PC with the same zlib level (SharpCompress gives the same bytes as the zlib our files were made with;
/// .NET's own ZLibStream does not). The result is checked by SHA-256 against Funky's file.
/// Format: "FPRD" + version 1 + zlib(ops); made by the tool mkdeltas.py / recpatch.py (Моддинг\Starfield\Переводы разницей).
/// </summary>
public static class RecordDelta
{
    private const int Hdr = 24;

    private static readonly System.Reflection.FieldInfo? BaseF = typeof(SharpCompress.Compressors.Deflate.ZlibStream).GetField("_baseStream", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);

    /// <summary>zlib bytes as zlib 1.3.1 gives them (Python, xEdit). SharpCompress is a port of zlib 1.1.4, which also
    /// ends a block early at every 8192 symbols when that looks profitable; zlib 1.2 and later do not (TRUNCATE_BLOCK off).
    /// So once the header is out, its level is set to 2 (the check runs only above 2; matching uses the level's settings,
    /// taken at the start). Without that two big CELL records of Retrograde and NCC Pumpkin came out other bytes.</summary>
    public static byte[] Zlib(byte[] plain, int level)
    {
        var ms = new MemoryStream();
        using (var z = new SharpCompress.Compressors.Deflate.ZlibStream(ms, SharpCompress.Compressors.CompressionMode.Compress,
                   (SharpCompress.Compressors.Deflate.CompressionLevel)level, Encoding.UTF8))
        {
            var first = Math.Min(1, plain.Length);
            z.Write(plain, 0, first); // the header goes out with the level given
            if (level > 2) NoEarlyBlocks(z);
            z.Write(plain, first, plain.Length - first);
        }
        return ms.ToArray();
    }

    private static void NoEarlyBlocks(SharpCompress.Compressors.Deflate.ZlibStream z)
    {
        const System.Reflection.BindingFlags F = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance;
        var bs = BaseF?.GetValue(z);
        var codec = bs?.GetType().GetField("_z", F)?.GetValue(bs);
        var dm = codec?.GetType().GetField("dstate", F)?.GetValue(codec);
        var lf = dm?.GetType().GetField("compressionLevel", F);
        if (lf == null) throw new InvalidOperationException("SharpCompress changed: the zlib 1.3.1 bytes can't be made"); // caught: the mod stays English, a test says it
        lf.SetValue(dm, Enum.ToObject(lf.FieldType, 2));
    }

    private sealed record Rec(byte[] Buf, int Start, int DataLen)
    {
        public ReadOnlySpan<byte> Header => Buf.AsSpan(Start, Hdr);
        public ReadOnlySpan<byte> Data => Buf.AsSpan(Start + Hdr, DataLen);
        public ReadOnlySpan<byte> Whole => Buf.AsSpan(Start, Hdr + DataLen);
        public bool Compressed => (BitConverter.ToUInt32(Buf, Start + 8) & 0x00040000) != 0;
    }

    /// <summary>Builds the translated plugin from the author's file(s) and the delta; null if the delta is not ours or broken.</summary>
    public static byte[] Apply(byte[] deltaFile, IReadOnlyList<byte[]> bases)
    {
        if (deltaFile.Length < 5 || Encoding.ASCII.GetString(deltaFile, 0, 4) != "FPRD" || deltaFile[4] != 1)
            throw new InvalidDataException("not a FunkyPlay record delta");
        byte[] d;
        using (var z = new ZLibStream(new MemoryStream(deltaFile, 5, deltaFile.Length - 5), CompressionMode.Decompress))
        using (var ms = new MemoryStream()) { z.CopyTo(ms); d = ms.ToArray(); }

        // the records of the bases by (type, FormID), in file order (as the tool numbered them)
        var idx = new Dictionary<(uint, uint), List<Rec>>();
        var ordered = new List<List<Rec>>(); // each basis's records in file order (the op 'X')
        foreach (var b in bases)
        {
            var list = new List<Rec>();
            ordered.Add(list);
            if (b.Length < Hdr || !b.AsSpan(0, 4).SequenceEqual("TES4"u8)) continue; // not a plugin (a strings file for the op 'Y')
            Walk(b, 0, b.Length, r =>
            {
                list.Add(r);
                var k = (BitConverter.ToUInt32(b, r.Start), BitConverter.ToUInt32(b, r.Start + 12));
                if (!idx.TryGetValue(k, out var l)) idx[k] = l = new List<Rec>();
                l.Add(r);
            });
        }

        var p = 0;
        var outp = new MemoryStream();
        Items(outp);
        return outp.ToArray();

        void Items(MemoryStream o)
        {
            while (true)
            {
                var op = d[p++];
                if (op is (byte)'E' or (byte)'.') return;
                switch (op)
                {
                    case (byte)'G':
                    {
                        var tail = d.AsSpan(p, 16).ToArray(); p += 16;
                        var body = new MemoryStream();
                        Items(body);
                        o.Write("GRUP"u8);
                        o.Write(BitConverter.GetBytes((uint)(Hdr + body.Length)));
                        o.Write(tail);
                        body.Position = 0; body.CopyTo(o);
                        break;
                    }
                    case (byte)'C':
                    {
                        var t = BitConverter.ToUInt32(d, p); var fid = BitConverter.ToUInt32(d, p + 4); var ci = d[p + 8]; p += 9;
                        o.Write(idx[(t, fid)][ci].Whole);
                        break;
                    }
                    case (byte)'N':
                    {
                        var n = (int)BitConverter.ToUInt32(d, p + 4);
                        o.Write(d, p, Hdr + n); p += Hdr + n;
                        break;
                    }
                    case (byte)'M':
                    {
                        var h = d.AsSpan(p, Hdr).ToArray();
                        var fid = BitConverter.ToUInt32(d, p + Hdr); var ci = d[p + Hdr + 4]; var level = d[p + Hdr + 5]; p += Hdr + 6;
                        var cands = idx[(BitConverter.ToUInt32(h, 0), fid)];
                        var bs = Subs(Plain(cands[ci]));
                        var body = new MemoryStream();
                        while (true)
                        {
                            var o2 = d[p++];
                            if (o2 == (byte)'z') break;
                            switch (o2)
                            {
                                case (byte)'k':
                                {
                                    var i = (int)BitConverter.ToUInt32(d, p); var n = (int)BitConverter.ToUInt32(d, p + 4); p += 8;
                                    for (var j = i; j < i + n; j++) Put(body, bs[j]);
                                    break;
                                }
                                case (byte)'P':
                                {
                                    var ix = (int)BitConverter.ToUInt32(d, p); var n = BitConverter.ToUInt16(d, p + 4); p += 6;
                                    var raw = (byte[])bs[ix].Clone();
                                    for (var j = 0; j < n; j++) { raw[(int)BitConverter.ToUInt32(d, p)] = d[p + 4]; p += 5; }
                                    Put(body, raw);
                                    break;
                                }
                                case (byte)'K':
                                {
                                    var cj = d[p]; var ix = (int)BitConverter.ToUInt32(d, p + 1); p += 5;
                                    Put(body, Subs(Plain(cands[cj]))[ix]);
                                    break;
                                }
                                case (byte)'X':
                                {
                                    // the translator's text of another record (a translation made for an older version of the
                                    // mod has other FormIDs): basis, record in file order, subrecord
                                    var bj = d[p]; var ord = (int)BitConverter.ToUInt32(d, p + 1); var ix = (int)BitConverter.ToUInt32(d, p + 5); p += 9;
                                    Put(body, Subs(Plain(ordered[bj][ord]))[ix]);
                                    break;
                                }
                                case (byte)'Y':
                                {
                                    // a text subrecord made of bytes of a file the player has (the Segnet
                                    // translation's strings): type(4) basis(1) offset(4) length(4); nothing of that text is in our delta
                                    var ty = d.AsSpan(p, 4).ToArray(); var bj = d[p + 4]; var off = (int)BitConverter.ToUInt32(d, p + 5); var n = (int)BitConverter.ToUInt32(d, p + 9); p += 13;
                                    if (bj >= bases.Count || off < 0 || n < 0 || (long)off + n > bases[bj].Length) throw new InvalidDataException("bad delta op");
                                    var raw = new byte[6 + n];
                                    ty.CopyTo(raw, 0); BitConverter.GetBytes((ushort)Math.Min(n, 65535)).CopyTo(raw, 4);
                                    bases[bj].AsSpan(off, n).CopyTo(raw.AsSpan(6));
                                    Put(body, raw);
                                    break;
                                }
                                case (byte)'l':
                                {
                                    var n = (int)BitConverter.ToUInt32(d, p);
                                    Put(body, d.AsSpan(p + 4, n).ToArray()); p += 4 + n;
                                    break;
                                }
                                default: throw new InvalidDataException("bad delta op");
                            }
                        }
                        var plain = body.ToArray();
                        byte[] data;
                        if (level == 255) data = plain;
                        else
                        {
                            var ms = new MemoryStream();
                            ms.Write(BitConverter.GetBytes((uint)plain.Length));
                            ms.Write(Zlib(plain, level));
                            data = ms.ToArray();
                        }
                        BitConverter.GetBytes((uint)data.Length).CopyTo(h, 4);
                        o.Write(h); o.Write(data);
                        break;
                    }
                    default: throw new InvalidDataException("bad delta op");
                }
            }
        }
    }

    /// <summary>A subrecord as the tool keeps it: type + size field + data (size 0 for the big ones that follow an XXXX).</summary>
    private static void Put(MemoryStream body, byte[] raw)
    {
        var n = raw.Length - 6;
        if (n >= 65536)
        {
            body.Write("XXXX"u8); body.Write(BitConverter.GetBytes((ushort)4)); body.Write(BitConverter.GetBytes((uint)n));
            body.Write(raw, 0, 4); body.Write(new byte[2]); body.Write(raw, 6, n);
        }
        else body.Write(raw);
    }

    private static void Walk(byte[] b, int pos, int end, Action<Rec> rec)
    {
        while (pos < end)
        {
            var size = (int)BitConverter.ToUInt32(b, pos + 4);
            if (b[pos] == (byte)'G' && b[pos + 1] == (byte)'R' && b[pos + 2] == (byte)'U' && b[pos + 3] == (byte)'P')
            {
                Walk(b, pos + Hdr, pos + size, rec);
                pos += size;
            }
            else
            {
                rec(new Rec(b, pos, size));
                pos += Hdr + size;
            }
        }
    }

    private static byte[] Plain(Rec r)
    {
        if (!r.Compressed) return r.Data.ToArray();
        using var z = new ZLibStream(new MemoryStream(r.Buf, r.Start + Hdr + 4, r.DataLen - 4), CompressionMode.Decompress);
        using var ms = new MemoryStream();
        z.CopyTo(ms);
        return ms.ToArray();
    }

    private static List<byte[]> Subs(byte[] data)
    {
        var res = new List<byte[]>();
        int p = 0; long big = -1;
        while (p < data.Length)
        {
            var n = (long)BitConverter.ToUInt16(data, p + 4);
            if (data[p] == (byte)'X' && data[p + 1] == (byte)'X' && data[p + 2] == (byte)'X' && data[p + 3] == (byte)'X')
            {
                big = BitConverter.ToUInt32(data, p + 6); p += 10; continue;
            }
            if (big >= 0) { n = big; big = -1; }
            res.Add(data.AsSpan(p, (int)(6 + n)).ToArray());
            p += (int)(6 + n);
        }
        return res;
    }

    /// <summary>the plugin's content: records unpacked, the compression left out. A record compressed a little
    /// differently (SharpCompress against the zlib our files were made with) has the same content for the game.</summary>
    public static string Content(byte[] b)
    {
        using var h = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Walk(int pos, int end)
        {
            while (pos < end)
            {
                var size = (int)BitConverter.ToUInt32(b, pos + 4);
                if (b[pos] == (byte)'G' && b[pos + 1] == (byte)'R' && b[pos + 2] == (byte)'U' && b[pos + 3] == (byte)'P')
                {
                    h.AppendData("GRUP"u8); h.AppendData(b, pos + 8, 16);
                    Walk(pos + Hdr, pos + size);
                    h.AppendData("END!"u8);
                    pos += size;
                }
                else
                {
                    var r = new Rec(b, pos, size);
                    h.AppendData(b, pos, 4);
                    h.AppendData(BitConverter.GetBytes(BitConverter.ToUInt32(b, pos + 8) & ~0x40000u));
                    h.AppendData(b, pos + 12, 12);
                    var d = Plain(r);
                    h.AppendData(BitConverter.GetBytes((uint)d.Length)); h.AppendData(d);
                    pos += Hdr + size;
                }
            }
        }
        Walk(0, b.Length);
        return Convert.ToHexString(h.GetHashAndReset()).ToLowerInvariant();
    }

    public static string Sha256(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
}
