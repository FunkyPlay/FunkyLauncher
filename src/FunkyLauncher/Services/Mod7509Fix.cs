// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.IO.Compression;
using System.Text;

namespace FunkyLauncher.Services;

/// <summary>
/// our fix "FunkyPlay - Mod Armor Distribution Fix" v2, made on the player's PC from the author's
/// own "Starfield Extended - Mod Armor Distribution" 1.11 (Nexus 7509), so no file of the author's is handed out.
/// A line-for-line port of our tool Моддинг\Starfield\Инструменты\mkfix_7509.py: the author wrote the
/// links as if CrimsonX_Z.esm (a light plugin) were a full master, full master indices 3 and up are one too high and FE000
/// points at CrimsonX_Z instead of Crimson X Distributed [SM]. Only the links are fixed (NPC_ DOFT, LVLI LVLO, OTFT INAM),
/// plus the Vigilant list gets the Vigilant suit of the Pathfinder SE patch. The result is checked by SHA-256 by the caller.
/// </summary>
public static class Mod7509Fix
{
    public const string Kind = "mkfix7509";

    private static readonly string[] Masters =
    {
        "Starfield.esm", "SFBGS00D.esm", "Banshee.esm", "CrimsonX_Z.esm", "Crimson X Distributed [SM].esm", "Exile.esm", "MarkM.esm",
        "Starfield Extended - Craftable Quality.esm", "Starfield Extended - Craftable Quality Extended.esm", "Pathfinder - Starfield Extended Patch.esm",
    };
    private static readonly Dictionary<uint, uint> FullMap = new() { [0] = 0, [1] = 1, [2] = 2, [4] = 3, [5] = 4, [6] = 5, [7] = 6, [8] = 7, [9] = 8 };

    private static uint Rm(uint x)
    {
        var hi = x >> 24;
        if (hi == 0xFE)
        {
            if (((x >> 12) & 0xFFF) != 0) throw new InvalidDataException($"unexpected light link {x:X8}");
            return 0xFE001000 | (x & 0xFFF);
        }
        if (!FullMap.TryGetValue(hi, out var to)) throw new InvalidDataException($"unmapped link {x:X8}");
        return (to << 24) | (x & 0xFFFFFF);
    }

    public static byte[] Build(byte[] xb)
    {
        var hs = (int)BitConverter.ToUInt32(xb, 4);
        // the masters of the author's file must be the ones the fix was made for
        var ms = new List<string>();
        for (int p = 24; p + 6 <= 24 + hs;)
        {
            var s = BitConverter.ToUInt16(xb, p + 4);
            if (Encoding.ASCII.GetString(xb, p, 4) == "MAST") ms.Add(Encoding.Latin1.GetString(xb, p + 6, s).TrimEnd('\0'));
            p += 6 + s;
        }
        if (!ms.SequenceEqual(Masters)) throw new InvalidDataException("not Mod Armor Distribution 1.11");

        var outRecs = new Dictionary<string, List<(uint Fid, byte[] Hdr, List<(string T, byte[] D)> Subs)>> { ["NPC_"] = new(), ["LVLI"] = new(), ["OTFT"] = new() };
        var i = 24 + hs;
        while (i + 24 <= xb.Length)
        {
            var t = Encoding.Latin1.GetString(xb, i, 4);
            if (t == "GRUP") { i += 24; continue; }
            var sz = (int)BitConverter.ToUInt32(xb, i + 4); var fl = BitConverter.ToUInt32(xb, i + 8); var fid = BitConverter.ToUInt32(xb, i + 12);
            var hdr = xb.AsSpan(i, 24).ToArray();
            var d = xb.AsSpan(i + 24, sz).ToArray();
            if ((fl & 0x40000) != 0)
            {
                using var z = new ZLibStream(new MemoryStream(d, 4, d.Length - 4), CompressionMode.Decompress);
                using var m = new MemoryStream(); z.CopyTo(m); d = m.ToArray();
            }
            var subs = new List<(string T, byte[] D)>();
            for (int j = 0; j < d.Length;)
            {
                var l = BitConverter.ToUInt16(d, j + 4);
                subs.Add((Encoding.Latin1.GetString(d, j, 4), d.AsSpan(j + 6, l).ToArray()));
                j += 6 + l;
            }
            var newFid = Rm(fid);
            foreach (var (st, sd) in subs)
            {
                if (t == "LVLI" && st == "LVLO") BitConverter.GetBytes(Rm(BitConverter.ToUInt32(sd, 4))).CopyTo(sd, 4);
                if (t == "OTFT" && st == "INAM") for (var k = 0; k + 4 <= sd.Length; k += 4) BitConverter.GetBytes(Rm(BitConverter.ToUInt32(sd, k))).CopyTo(sd, k);
                if (t == "NPC_" && st == "DOFT") BitConverter.GetBytes(Rm(BitConverter.ToUInt32(sd, 0))).CopyTo(sd, 0);
            }
            if (t == "LVLI" && newFid == ((8u << 24) | 0x811)) // Vigilant: the Vigilant suit of the Pathfinder SE patch instead of the Scout one
            {
                var lv = subs.Where(x => x.T == "LVLO").ToList();
                if (BitConverter.ToUInt32(lv[1].D, 4) != ((7u << 24) | 0x80e)) throw new InvalidDataException("Vigilant list is not as expected");
                BitConverter.GetBytes((7u << 24) | 0x832).CopyTo(lv[1].D, 4);
            }
            if (!outRecs.TryGetValue(t, out var list)) throw new InvalidDataException("unexpected record " + t);
            list.Add((newFid, hdr, subs));
            i += 24 + sz;
        }

        var body = new MemoryStream(); var n = 0;
        foreach (var t in new[] { "NPC_", "LVLI", "OTFT" })
        {
            var rs = new MemoryStream();
            foreach (var (fid, hdr, subs) in outRecs[t])
            {
                var data = new MemoryStream();
                foreach (var (st, sd) in subs) { data.Write(Encoding.Latin1.GetBytes(st)); data.Write(BitConverter.GetBytes((ushort)sd.Length)); data.Write(sd); }
                var h = (byte[])hdr.Clone();
                BitConverter.GetBytes((uint)data.Length).CopyTo(h, 4);
                BitConverter.GetBytes(BitConverter.ToUInt32(h, 8) & ~0x40000u).CopyTo(h, 8);
                BitConverter.GetBytes(fid).CopyTo(h, 12);
                rs.Write(h); data.Position = 0; data.CopyTo(rs);
            }
            n += outRecs[t].Count;
            body.Write("GRUP"u8); body.Write(BitConverter.GetBytes((uint)(24 + rs.Length))); body.Write(Encoding.ASCII.GetBytes(t)); body.Write(new byte[12]);
            rs.Position = 0; rs.CopyTo(body);
        }
        var hd = new MemoryStream();
        void Sub(string st, byte[] v) { hd.Write(Encoding.ASCII.GetBytes(st)); hd.Write(BitConverter.GetBytes((ushort)v.Length)); hd.Write(v); }
        var hedr = new byte[12];
        Array.Copy(xb, 24 + 6, hedr, 0, 4);
        BitConverter.GetBytes((uint)n).CopyTo(hedr, 4); BitConverter.GetBytes(0x800u).CopyTo(hedr, 8);
        Sub("HEDR", hedr);
        Sub("CNAM", Encoding.ASCII.GetBytes("FunkyPlay\0"));
        Sub("SNAM", Encoding.ASCII.GetBytes("v2: fix master indices of Starfield Extended - Mod Armor Distribution 1.11 (pirate outfits, armor lists)\0"));
        foreach (var mst in Masters.Append("Starfield Extended - Mod Armor Distribution.esm")) Sub("MAST", Encoding.Latin1.GetBytes(mst + "\0"));
        var tes4 = xb.AsSpan(0, 24).ToArray();
        BitConverter.GetBytes((uint)hd.Length).CopyTo(tes4, 4); BitConverter.GetBytes(0x101u).CopyTo(tes4, 8);
        var res = new MemoryStream();
        res.Write(tes4); hd.Position = 0; hd.CopyTo(res); body.Position = 0; body.CopyTo(res);
        return res.ToArray();
    }
}
