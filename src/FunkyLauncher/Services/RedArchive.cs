// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Text;
using FunkyLauncher.Core;

namespace FunkyLauncher.Services;

/// <summary>
/// The Cyberpunk chat 16.12: takes files out of a game archive (.archive, "RDAR" version 12) without rewriting it.
/// Only the file table at the end of the archive is written again, without the named files; the data of every other file stays where
/// it is, so a 1.2 GB voice-over is changed in a moment. The table layout and its CRC-64 (XZ) are as in WolvenKit (MIT).
/// Any doubt about the file (another version, table not at the end, a CRC that does not match) and nothing is changed.
/// </summary>
public static class RedArchive
{
    private const uint Magic = 0x52414452; // "RDAR"
    private const int EntrySize = 56;      // hash, time, 5 × uint, SHA-1

    private sealed record Index(uint Version, long Pos, uint Size, ulong DebugPos, uint DebugSize, long FileSize, byte[] Table)
    {
        public uint Files => BitConverter.ToUInt32(Table, 0);
        public uint Segments => BitConverter.ToUInt32(Table, 4);
        public int EntryAt(uint i) => 12 + (int)i * EntrySize;
        public int SegmentAt(uint i) => 12 + (int)Files * EntrySize + (int)i * 16;
    }

    /// <summary>The file table, checked; null when anything about the file is not as expected.</summary>
    private static Index? Read(Stream f)
    {
        f.Position = 0;
        var r = new BinaryReader(f);
        if (f.Length < 40 || r.ReadUInt32() != Magic) return null;
        var version = r.ReadUInt32();
        var pos = r.ReadUInt64();
        var size = r.ReadUInt32();
        var debugPos = r.ReadUInt64();
        var debugSize = r.ReadUInt32();
        var fileSize = r.ReadUInt64();
        if (version != 12 || debugSize != 0 || fileSize != (ulong)f.Length || pos > fileSize || size > fileSize - pos || size < 28) return null;
        f.Position = (long)pos;
        var tableOffset = r.ReadUInt32();
        var tableSize = r.ReadUInt32();
        var crc = r.ReadUInt64();
        if (tableOffset != 8 || tableSize < 20 || tableSize - 8 > size - 16) return null;
        var table = r.ReadBytes((int)tableSize - 8);
        if (table.Length != tableSize - 8 || Crc64(table) != crc) return null;
        var i = new Index(version, (long)pos, size, debugPos, debugSize, (long)fileSize, table);
        return 12 + (long)i.Files * EntrySize + (long)i.Segments * 16 > table.Length ? null : i;
    }

    private static HashSet<ulong> Hashes(IEnumerable<string> paths) =>
        paths.Select(p => Fnv1a64(p.Replace('/', '\\').ToLowerInvariant())).ToHashSet();

    /// <summary>The table is whole and can be read.</summary>
    public static bool Good(string archive)
    {
        using var f = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return Read(f) != null;
    }

    /// <summary>How many of these files the archive has; -1 when its table can't be read.</summary>
    public static int Count(string archive, IEnumerable<string> paths)
    {
        var want = Hashes(paths);
        using var f = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (Read(f) is not { } x) return -1;
        var n = 0;
        for (var i = 0u; i < x.Files; i++) if (want.Contains(BitConverter.ToUInt64(x.Table, x.EntryAt(i)))) n++;
        return n;
    }

    /// <summary>Takes the given files ("base\localization\…", any slashes and case) out of the archive. Returns how many were in it.</summary>
    public static int RemoveFiles(string archive, IReadOnlyCollection<string> paths)
    {
        var want = Hashes(paths);
        using var f = SafeFile.Open(archive, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        if (Read(f) is not { } x) return 0;
        var kept = new MemoryStream(x.Table.Length);
        var removed = 0u;
        for (var i = 0u; i < x.Files; i++)
        {
            if (want.Contains(BitConverter.ToUInt64(x.Table, x.EntryAt(i)))) { removed++; continue; }
            kept.Write(x.Table, x.EntryAt(i), EntrySize);
        }
        if (removed == 0) return 0;

        var t = new MemoryStream(x.Table.Length);
        t.Write(BitConverter.GetBytes(x.Files - removed));
        t.Write(x.Table, 4, 8); // segment and dependency counts stay: unused segments of the removed files are harmless
        t.Write(kept.GetBuffer(), 0, (int)kept.Length);
        t.Write(x.Table, x.SegmentAt(0), x.Table.Length - x.SegmentAt(0));
        var index = IndexBytes(t.ToArray());
        var end = x.Pos + index.Length;
        var newSize = (end + 4095) / 4096 * 4096;
        f.Position = x.Pos;
        f.Write(index);
        f.Write(new byte[newSize - end]);
        f.SetLength(newSize);
        f.Position = 0;
        f.Write(Header(x.Version, x.Pos, index.Length, x.DebugPos, x.DebugSize, newSize));
        f.Flush(true);
        return (int)removed;
    }

    private static byte[] IndexBytes(byte[] table)
    {
        var m = new MemoryStream();
        var w = new BinaryWriter(m);
        w.Write(8u); w.Write((uint)table.Length + 8); w.Write(Crc64(table)); w.Write(table);
        w.Flush();
        return m.ToArray();
    }

    private static byte[] Header(uint version, long pos, int size, ulong debugPos, uint debugSize, long fileSize)
    {
        var m = new MemoryStream();
        var w = new BinaryWriter(m);
        w.Write(Magic); w.Write(version); w.Write((ulong)pos); w.Write((uint)size); w.Write(debugPos); w.Write(debugSize); w.Write((ulong)fileSize);
        w.Flush();
        return m.ToArray();
    }

    /// <summary>The start of the archive and its file table as they are: kept aside, they put the archive back as it was (<see cref="PutBack"/>).</summary>
    public static byte[]? Ends(string archive)
    {
        using var f = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (Read(f) is not { } x) return null;
        var all = new byte[40 + (int)(x.FileSize - x.Pos)];
        f.Position = 0; f.ReadExactly(all, 0, 40);
        f.Position = x.Pos; f.ReadExactly(all, 40, all.Length - 40);
        return all;
    }

    /// <summary>Puts the archive back as it was when <see cref="Ends"/> was taken (the data of the files was never touched).</summary>
    public static bool PutBack(string archive, byte[] ends)
    {
        if (ends.Length < 68 || BitConverter.ToUInt32(ends, 0) != Magic) return false;
        var pos = BitConverter.ToInt64(ends, 8);
        if (pos < 40 || BitConverter.ToInt64(ends, 32) != pos + ends.Length - 40) return false;
        using var f = SafeFile.Open(archive, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
        if (f.Length < pos) return false;
        f.Position = pos;
        f.Write(ends, 40, ends.Length - 40);
        f.SetLength(pos + ends.Length - 40);
        f.Position = 0;
        f.Write(ends, 0, 40);
        f.Flush(true);
        return Read(f) != null;
    }

    /// <summary>Tests: where the first piece of this file starts.</summary>
    internal static long PlaceOf(Stream f, string path)
    {
        var x = Read(f)!;
        var want = Hashes(new[] { path }).First();
        for (var i = 0u; i < x.Files; i++)
            if (BitConverter.ToUInt64(x.Table, x.EntryAt(i)) == want) return BitConverter.ToInt64(x.Table, x.SegmentAt(BitConverter.ToUInt32(x.Table, x.EntryAt(i) + 20)));
        return -1;
    }

    /// <summary>One file of the archive as it lies in it ("KARK" + size + the game's own packing), its size unpacked; null when it
    /// is not there or is kept in several pieces.</summary>
    public static (byte[] Packed, int Size)? Piece(string archive, string path)
    {
        var want = Hashes(new[] { path }).First();
        using var f = new FileStream(archive, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        if (Read(f) is not { } x) return null;
        for (var i = 0u; i < x.Files; i++)
        {
            var at = x.EntryAt(i);
            if (BitConverter.ToUInt64(x.Table, at) != want) continue;
            var first = BitConverter.ToUInt32(x.Table, at + 20);
            if (BitConverter.ToUInt32(x.Table, at + 24) != first + 1 || first >= x.Segments) return null;
            var sg = x.SegmentAt(first);
            var pos = BitConverter.ToInt64(x.Table, sg);
            var len = BitConverter.ToInt32(x.Table, sg + 8);
            var size = BitConverter.ToInt32(x.Table, sg + 12);
            if (pos < 40 || len <= 0 || size <= 0 || pos + len > x.Pos) return null;
            var b = new byte[len];
            f.Position = pos;
            f.ReadExactly(b);
            return (b, size);
        }
        return null;
    }

    /// <summary>A new archive with one packed file in it, byte for byte as WolvenKit's "pack" makes it.</summary>
    public static byte[] One(string path, byte[] packed, int size)
    {
        const int dataAt = 172, time = 0;
        var t = new MemoryStream();
        var w = new BinaryWriter(t);
        w.Write(1u); w.Write(1u); w.Write(0u);
        w.Write(Hashes(new[] { path }).First()); w.Write((long)time);
        w.Write(0u); w.Write(0u); w.Write(1u); w.Write(0u); w.Write(0u);
        w.Write(System.Security.Cryptography.SHA1.HashData(Array.Empty<byte>()));
        w.Write((long)dataAt); w.Write(packed.Length); w.Write(size);
        w.Flush();
        var index = IndexBytes(t.ToArray());
        long Page(long n) => (n + 4095) / 4096 * 4096;
        var at = Page(dataAt + packed.Length);
        var all = new byte[Page(at + index.Length)];
        Array.Fill(all, (byte)0xD9);
        Array.Clear(all, 0, dataAt);
        Header(12, at, index.Length, 0, 0, all.Length).CopyTo(all, 0);
        packed.CopyTo(all, dataAt);
        index.CopyTo(all, at);
        return all;
    }

    /// <summary>The game's file name hash: FNV-1a 64 of the path in lower case with backslashes.</summary>
    public static ulong Fnv1a64(string s)
    {
        var h = 0xCBF29CE484222325UL;
        foreach (var b in Encoding.UTF8.GetBytes(s)) { h ^= b; h *= 0x100000001B3UL; }
        return h;
    }

    private static readonly ulong[] Table = MakeTable();
    private static ulong[] MakeTable()
    {
        var t = new ulong[256];
        for (var i = 0UL; i < 256; i++)
        {
            var c = i;
            for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? (c >> 1) ^ 0xC96C5795D7870F42UL : c >> 1;
            t[i] = c;
        }
        return t;
    }

    internal static ulong Crc64(byte[] data)
    {
        var c = ulong.MaxValue;
        foreach (var b in data) c = (c >> 8) ^ Table[(byte)(c ^ b)];
        return ~c;
    }
}
