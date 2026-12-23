using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace FunkyLauncher.Services;

/// <summary>
/// the Russian text of someone's translation made for another version of
/// a mod, written into OUR plugin on the player's PC. Our plugin is taken whole; only the player-facing text fields change,
/// and only where the translation has Russian text at the same place of the same record (type + owner by master name +
/// number). A record whose count of such fields differs is left as it is. <see cref="Verify"/> then compares everything but
/// the text with our plugin; any other difference throws the result away (the mod stays in English).
/// The same as our transfer.py for Fallout 4, byte for byte: recompressed records go through
/// <see cref="RecordDelta.Zlib"/> (zlib 1.3.1, level 6, as Python's zlib.compress).
/// </summary>
public static class PluginTextTransfer
{
    // (record type or "*", subrecord) pairs that carry text for the player
    private static readonly Dictionary<string, HashSet<string>> Text = new()
    {
        ["*"] = new() { "FULL", "DESC", "SHRT", "ATTX" },
        ["INFO"] = new() { "NAM1", "RNAM" },
        ["QUST"] = new() { "NNAM", "CNAM" },
        ["MESG"] = new() { "ITXT" },
        ["TERM"] = new() { "WNAM", "BTXT", "ITXT", "RNAM", "UNAM", "NAM0" },
        ["BOOK"] = new() { "CNAM" },
        ["AMMO"] = new() { "ONAM" },
        ["MGEF"] = new() { "DNAM" },
        ["INNR"] = new() { "WNAM" },
        ["BPTD"] = new() { "BPTN" },
        ["PERK"] = new() { "EPF2" },
        ["REGN"] = new() { "RDMP" },
        ["LSCR"] = new() { "DESC" },
        ["NOTE"] = new() { "TNAM" },
        ["CMPO"] = new() { "FULL" },
    };
    private static readonly Regex Cyr = new("[А-Яа-яЁё]", RegexOptions.CultureInvariant);
    private static readonly Encoding Strict = new UTF8Encoding(false, true);
    private static readonly Encoding Cp1252 = CodePagesEncoding(1252);

    private static Encoding CodePagesEncoding(int cp)
    {
        try { Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); return Encoding.GetEncoding(cp); }
        catch { return Encoding.Latin1; }
    }

    public static bool IsText(string rtype, string sub) => Text["*"].Contains(sub) || (Text.TryGetValue(rtype, out var s) && s.Contains(sub));

    private sealed class Rec
    {
        public string Type = "";
        public byte[] Hdr = [];
        public uint Flags, Fid;
        public ReadOnlyMemory<byte> Raw;
        public List<(string T, byte[] V)>? Subs;
        public bool Changed;
    }

    private sealed class Item
    {
        public Rec? R;
        public byte[]? GrupHdr;
        public List<Item>? Children;
    }

    private static List<Item> ReadTree(byte[] d)
    {
        List<Item> Walk(int off, int end)
        {
            var items = new List<Item>();
            while (off < end)
            {
                var typ = Encoding.Latin1.GetString(d, off, 4);
                var size = (int)BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(off + 4));
                if (typ == "GRUP")
                {
                    items.Add(new Item { GrupHdr = d.AsSpan(off, 24).ToArray(), Children = Walk(off + 24, off + size) });
                    off += size;
                    continue;
                }
                var r = new Rec
                {
                    Type = typ, Hdr = d.AsSpan(off, 24).ToArray(),
                    Flags = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(off + 8)), Fid = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(off + 12)),
                    Raw = d.AsMemory(off + 24, size),
                };
                items.Add(new Item { R = r });
                off += 24 + size;
            }
            if (off != end) throw new InvalidDataException("group overrun");
            return items;
        }
        return Walk(0, d.Length);
    }

    private static List<(string T, byte[] V)> Subs(Rec r)
    {
        if (r.Subs != null) return r.Subs;
        var data = r.Raw.Span;
        byte[] plain;
        if ((r.Flags & 0x40000) != 0)
        {
            using var z = new ZLibStream(new MemoryStream(data[4..].ToArray()), CompressionMode.Decompress);
            using var ms = new MemoryStream();
            z.CopyTo(ms);
            plain = ms.ToArray();
        }
        else plain = data.ToArray();
        var res = new List<(string, byte[])>();
        var o = 0; uint? big = null;
        while (o + 6 <= plain.Length)
        {
            var t = Encoding.Latin1.GetString(plain, o, 4);
            int s = BinaryPrimitives.ReadUInt16LittleEndian(plain.AsSpan(o + 4));
            o += 6;
            if (t == "XXXX") { big = BinaryPrimitives.ReadUInt32LittleEndian(plain.AsSpan(o)); o += s; continue; }
            if (big is { } b) { s = (int)b; big = null; }
            res.Add((t, plain.AsSpan(o, s).ToArray()));
            o += s;
        }
        if (o != plain.Length) throw new InvalidDataException("subrecord overrun");
        return r.Subs = res;
    }

    private static byte[] BuildSubs(List<(string T, byte[] V)> subs)
    {
        using var b = new MemoryStream();
        Span<byte> n = stackalloc byte[4];
        foreach (var (t, v) in subs)
        {
            if (v.Length > 0xFFFF)
            {
                b.Write("XXXX"u8); BinaryPrimitives.WriteUInt16LittleEndian(n, 4); b.Write(n[..2]);
                BinaryPrimitives.WriteUInt32LittleEndian(n, (uint)v.Length); b.Write(n);
                b.Write(Encoding.Latin1.GetBytes(t)); BinaryPrimitives.WriteUInt16LittleEndian(n, 0); b.Write(n[..2]);
            }
            else { b.Write(Encoding.Latin1.GetBytes(t)); BinaryPrimitives.WriteUInt16LittleEndian(n, (ushort)v.Length); b.Write(n[..2]); }
            b.Write(v);
        }
        return b.ToArray();
    }

    private static void WriteTree(List<Item> items, Stream o)
    {
        foreach (var it in items)
        {
            if (it.R is not { } r)
            {
                using var body = new MemoryStream();
                WriteTree(it.Children!, body);
                var h = (byte[])it.GrupHdr!.Clone();
                BinaryPrimitives.WriteUInt32LittleEndian(h.AsSpan(4), (uint)(24 + body.Length));
                o.Write(h); body.Position = 0; body.CopyTo(o);
                continue;
            }
            if (!r.Changed) { o.Write(r.Hdr); o.Write(r.Raw.Span); continue; }
            var data = BuildSubs(r.Subs!);
            byte[] payload;
            if ((r.Flags & 0x40000) != 0)
            {
                var z = RecordDelta.Zlib(data, 6);
                payload = new byte[4 + z.Length];
                BinaryPrimitives.WriteUInt32LittleEndian(payload, (uint)data.Length);
                z.CopyTo(payload, 4);
            }
            else payload = data;
            var hh = (byte[])r.Hdr.Clone();
            BinaryPrimitives.WriteUInt32LittleEndian(hh.AsSpan(4), (uint)payload.Length);
            o.Write(hh); o.Write(payload);
        }
    }

    private static List<Rec> All(List<Item> items, List<Rec> acc)
    {
        foreach (var it in items)
            if (it.R is { } r) acc.Add(r); else All(it.Children!, acc);
        return acc;
    }

    private static List<string> Masters(Rec tes4) =>
        Subs(tes4).Where(x => x.T == "MAST").Select(x => Encoding.Latin1.GetString(x.V).TrimEnd('\0').ToLowerInvariant()).ToList();

    private static (string, string, uint) Key(Rec r, List<string> m)
    {
        var idx = (int)(r.Fid >> 24);
        return (r.Type, idx < m.Count ? m[idx] : "<self>", r.Fid & 0xFFFFFF);
    }

    private static string? TextOf(byte[] v, bool fallback)
    {
        var n = v.Length; while (n > 0 && v[n - 1] == 0) n--;
        try { return Strict.GetString(v, 0, n); }
        catch (DecoderFallbackException) { return fallback ? Cp1252.GetString(v, 0, n) : null; }
    }

    /// <summary>Our plugin with the translation's Russian text; the count of lines put in.</summary>
    public static (byte[] Result, int Lines) Transfer(byte[] ours, byte[] translation)
    {
        var otree = ReadTree(ours);
        var orecs = All(otree, new());
        var trecs = All(ReadTree(translation), new());
        var om = Masters(orecs[0]);
        var tm = Masters(trecs[0]);
        var tidx = new Dictionary<(string, string, uint), Rec>();
        foreach (var r in trecs.Skip(1)) tidx[Key(r, tm)] = r; // the last one wins, as in a Python dict
        var lines = 0;
        foreach (var r in orecs.Skip(1))
        {
            if (!tidx.TryGetValue(Key(r, om), out var t)) continue;
            var osubs = Subs(r);
            var tsubs = Subs(t);
            var oby = new Dictionary<string, List<int>>(); var order = new List<string>();
            var tby = new Dictionary<string, List<byte[]>>();
            for (var i = 0; i < osubs.Count; i++)
                if (IsText(r.Type, osubs[i].T)) { if (!oby.TryGetValue(osubs[i].T, out var l)) { oby[osubs[i].T] = l = new(); order.Add(osubs[i].T); } l.Add(i); }
            foreach (var (s, v) in tsubs)
                if (IsText(r.Type, s)) (tby.TryGetValue(s, out var l) ? l : tby[s] = new()).Add(v);
            foreach (var s in order)
            {
                var idxs = oby[s];
                var tv = tby.TryGetValue(s, out var x) ? x : new();
                if (tv.Count != idxs.Count) continue;
                for (var k = 0; k < idxs.Count; k++)
                {
                    var i = idxs[k]; var nv = tv[k]; var ov = osubs[i].V;
                    if (nv.AsSpan().SequenceEqual(ov)) continue;
                    var ot = TextOf(ov, true); var nt = TextOf(nv, false);
                    if (ot == null || nt == null || !Cyr.IsMatch(nt) || Cyr.IsMatch(ot)) continue;
                    if (!(nv.Length > 0 && nv[^1] == 0) && ov.Length > 0 && ov[^1] == 0) nv = [.. nv, 0];
                    osubs[i] = (s, nv);
                    r.Changed = true;
                    lines++;
                }
            }
        }
        using var o = new MemoryStream();
        WriteTree(otree, o);
        return (o.ToArray(), lines);
    }

    /// <summary>True when everything but the text fields is our plugin byte for byte (same records, same order, same flags).</summary>
    public static bool Verify(byte[] ours, byte[] made)
    {
        var a = All(ReadTree(ours), new());
        var b = All(ReadTree(made), new());
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
        {
            var x = a[i]; var y = b[i];
            if (x.Type != y.Type || x.Fid != y.Fid || x.Flags != y.Flags) return false;
            var xs = Subs(x).Where(s => !IsText(x.Type, s.T)).ToList();
            var ys = Subs(y).Where(s => !IsText(y.Type, s.T)).ToList();
            if (xs.Count != ys.Count) return false;
            for (var k = 0; k < xs.Count; k++)
                if (xs[k].T != ys[k].T || !xs[k].V.AsSpan().SequenceEqual(ys[k].V)) return false;
        }
        return true;
    }
}
