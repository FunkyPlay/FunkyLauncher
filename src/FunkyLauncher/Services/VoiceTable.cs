// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Text;

namespace FunkyLauncher.Services;

/// <summary>
/// takes lines out of a Cyberpunk voice table (voiceovermap.json, a "CR2W" file: which line
/// number speaks which recording). The names of recordings nobody uses any more go with them, the rest is renumbered: the same
/// bytes as WolvenKit (MIT) writes. Anything not as expected and the answer is null: the table is left alone.
/// </summary>
public static class VoiceTable
{
    private const int Tables = 160; // the header and ten table records

    /// <summary>The table without these lines, and how many were taken out; null when it is not such a table or has none of them.</summary>
    public static (byte[] Table, int Removed)? Without(byte[] a, IReadOnlySet<ulong> lines)
    {
        try { return Make(a, lines); }
        catch (Exception ex) when (ex is ArgumentException or IndexOutOfRangeException or KeyNotFoundException or OverflowException) { return null; }
    }

    private static uint Crc(byte[] d)
    {
        var c = uint.MaxValue;
        foreach (var b in d)
        {
            c ^= b;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? (c >> 1) ^ 0xEDB88320 : c >> 1;
        }
        return ~c;
    }

    private sealed record Line(int From, int To, ulong Id, List<int> Refs);

    private static (byte[], int)? Make(byte[] a, IReadOnlySet<ulong> lines)
    {
        uint U(int at) => BitConverter.ToUInt32(a, at);
        ushort H(int at) => BitConverter.ToUInt16(a, at);
        (int At, int N) T(int i) => ((int)U(40 + 12 * i), (int)U(44 + 12 * i));
        if (a.Length < Tables || Encoding.ASCII.GetString(a, 0, 4) != "CR2W" || U(24) != a.Length || U(28) != a.Length) return null;
        var (strAt, strLen) = T(0); var (nameAt, names) = T(1); var (impAt, imports) = T(2); var (propAt, props) = T(3); var (expAt, exports) = T(4);
        if (strAt != Tables || nameAt != strAt + strLen || impAt != nameAt + 8 * names || propAt != impAt + 8 * imports || expAt != propAt + 16 * props || exports != 2) return null;
        for (var i = 5; i < 10; i++) if (T(i) != (0, 0)) return null;

        int End(int off) => Array.IndexOf(a, (byte)0, strAt + off) + 1;
        string Name(int i) { var at = strAt + (int)U(nameAt + 8 * i); return Encoding.UTF8.GetString(a, at, Array.IndexOf(a, (byte)0, at) - at); }
        int Ex(int i, int field) => (int)U(expAt + 24 * i + 8 + 4 * field); // 0 size, 1 place
        var (aSize, aAt, bSize, bAt) = (Ex(0, 0), Ex(0, 1), Ex(1, 0), Ex(1, 1));
        if (aAt != expAt + 48 || bAt != aAt + aSize || bAt + bSize != a.Length) return null;

        // the only field of the object: entries, an array of lines (number + the recordings)
        if (a[bAt] != 0 || Name(H(bAt + 1)) != "entries" || Name(H(bAt + 3)) != "array:locVoLineEntry") return null;
        var count = (int)U(bAt + 9);
        var p = bAt + 13;
        var all = new List<Line>(count);
        for (var i = 0; i < count; i++)
        {
            var from = p;
            if (a[p++] != 0) return null;
            ulong id = 0;
            var refs = new List<int>();
            for (int n; (n = H(p)) != 0;)
            {
                var size = (int)U(p + 4);
                var (name, type) = (Name(n), Name(H(p + 2)));
                if (name == "stringId" && type == "CRUID" && size == 12) id = BitConverter.ToUInt64(a, p + 8);
                else if (type == "raRef:locVoResource" && size == 6) refs.Add(p + 8 - from);
                else return null;
                p += 4 + size;
            }
            p += 2;
            all.Add(new Line(from, p, id, refs));
        }
        var tail = a.AsSpan(p, a.Length - p).ToArray();
        if (tail.Length != 2 || U(bAt + 5) != p - (bAt + 5)) return null;

        var kept = all.Where(l => !lines.Contains(l.Id)).ToList();
        if (kept.Count == all.Count) return null;

        // the recordings still used, in their old order, with their new numbers
        var used = new bool[imports + 1];
        foreach (var l in kept) foreach (var r in l.Refs) used[H(l.From + r)] = true;
        var number = new ushort[imports + 1];
        var strings = new MemoryStream();
        strings.Write(a, strAt, (int)U(impAt)); // the names come first, then the paths of the recordings
        var imp = new MemoryStream();
        ushort next = 0;
        for (var i = 1; i <= imports; i++)
        {
            if (!used[i]) continue;
            number[i] = ++next;
            var off = (int)U(impAt + 8 * (i - 1));
            imp.Write(BitConverter.GetBytes((uint)strings.Length));
            imp.Write(a, impAt + 8 * (i - 1) + 4, 4);
            strings.Write(a, strAt + off, End(off) - strAt - off);
        }

        var body = new MemoryStream();
        body.Write(a, bAt, 5);
        body.Write(BitConverter.GetBytes(8 + kept.Sum(l => l.To - l.From)));
        body.Write(BitConverter.GetBytes(kept.Count));
        foreach (var l in kept)
        {
            var x = a.AsSpan(l.From, l.To - l.From).ToArray();
            foreach (var r in l.Refs) BitConverter.GetBytes(number[H(l.From + r)]).CopyTo(x, r);
            body.Write(x);
        }
        body.Write(tail);

        var parts = new[] { strings.ToArray(), a.AsSpan(nameAt, 8 * names).ToArray(), imp.ToArray(), a.AsSpan(propAt, 16 * props).ToArray(), a.AsSpan(expAt, 48).ToArray() };
        var counts = new[] { parts[0].Length, names, next, props, exports };
        var objects = Tables + parts.Sum(x => x.Length);
        BitConverter.GetBytes(objects).CopyTo(parts[4], 12);
        BitConverter.GetBytes((int)body.Length).CopyTo(parts[4], 24 + 8);
        BitConverter.GetBytes(objects + aSize).CopyTo(parts[4], 24 + 12);
        var total = objects + aSize + (int)body.Length;
        var head = a.AsSpan(0, Tables).ToArray();
        BitConverter.GetBytes(total).CopyTo(head, 24);
        BitConverter.GetBytes(total).CopyTo(head, 28);
        for (int i = 0, at = Tables; i < 5; at += parts[i++].Length)
        {
            BitConverter.GetBytes(at).CopyTo(head, 40 + 12 * i);
            BitConverter.GetBytes(counts[i]).CopyTo(head, 44 + 12 * i);
            BitConverter.GetBytes(Crc(parts[i])).CopyTo(head, 48 + 12 * i);
        }
        BitConverter.GetBytes(0xDEADBEEF).CopyTo(head, 32);
        BitConverter.GetBytes(Crc(head)).CopyTo(head, 32);

        var o = new MemoryStream(total);
        o.Write(head);
        foreach (var x in parts) o.Write(x);
        o.Write(a, aAt, aSize);
        body.WriteTo(o);
        return (o.ToArray(), all.Count - kept.Count);
    }
}
