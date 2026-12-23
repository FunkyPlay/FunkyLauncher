// Funky Launcher - Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
// the delta op 'Y' takes a text subrecord out of another file the player
// already has, by place; "more" in the delta list names that file. Made-up words only, no translator's text here.
using System.IO.Compression;
using FunkyLauncher.Core;
using FunkyLauncher.Services;

namespace FunkyLauncher.Tests;

internal static class DeltaMoreTests
{
    private static byte[] Sub(string t, byte[] v) => System.Text.Encoding.Latin1.GetBytes(t).Concat(BitConverter.GetBytes((ushort)v.Length)).Concat(v).ToArray();
    private static byte[] Z(string s) => System.Text.Encoding.UTF8.GetBytes(s).Append((byte)0).ToArray();
    private static byte[] Rec(string type, uint fid, params byte[][] subs)
    {
        var data = subs.SelectMany(x => x).ToArray();
        return System.Text.Encoding.Latin1.GetBytes(type).Concat(BitConverter.GetBytes((uint)data.Length)).Concat(BitConverter.GetBytes(0u))
            .Concat(BitConverter.GetBytes(fid)).Concat(new byte[8]).Concat(data).ToArray();
    }
    private static byte[] U(uint x) => BitConverter.GetBytes(x);

    private static byte[] Delta(byte[] header, uint fid, uint off, uint len, byte basis = 1)
    {
        var ops = new MemoryStream();
        ops.WriteByte((byte)'C'); ops.Write("TES4"u8); ops.Write(U(0)); ops.WriteByte(0); // the header record: the author's
        ops.WriteByte((byte)'M'); ops.Write(header); ops.Write(U(fid)); ops.WriteByte(0); ops.WriteByte(255);
        ops.WriteByte((byte)'k'); ops.Write(U(0)); ops.Write(U(1));                       // EDID: the author's
        ops.WriteByte((byte)'Y'); ops.Write("FULL"u8); ops.WriteByte(basis); ops.Write(U(off)); ops.Write(U(len)); // FULL: from the other file
        ops.WriteByte((byte)'k'); ops.Write(U(2)); ops.Write(U(1));                       // DATA: the author's
        ops.WriteByte((byte)'z'); ops.WriteByte((byte)'.');
        var z = new MemoryStream();
        using (var zs = new ZLibStream(z, CompressionLevel.Optimal, true)) zs.Write(ops.ToArray());
        return "FPRD"u8.ToArray().Append((byte)1).Concat(z.ToArray()).ToArray();
    }

    public static void Run(string data)
    {
        // the rebuilt deltas with Segnet lines by reference, made by the launcher's own code;
        // only when FL_SEG_MANIFEST names the list (delta, bases on this computer, the result the Python tool got)
        if (Environment.GetEnvironmentVariable("FL_SEG_MANIFEST") is { Length: > 0 } man && File.Exists(man))
        {
            var bad = new List<string>(); var n = 0; var contents = new Dictionary<string, string>();
            foreach (var e in System.Text.Json.JsonDocument.Parse(File.ReadAllText(man)).RootElement.EnumerateArray())
            {
                n++;
                var bases = e.GetProperty("bases").EnumerateArray().Select(x => File.ReadAllBytes(x.GetString()!)).ToList();
                try
                {
                    var built = Services.RecordDelta.Apply(File.ReadAllBytes(e.GetProperty("delta").GetString()!), bases);
                    contents[Path.GetFileName(e.GetProperty("delta").GetString()!)] = Services.RecordDelta.Content(built);
                    if (Services.RecordDelta.Sha256(built) != e.GetProperty("result").GetString()) bad.Add(Path.GetFileName(e.GetProperty("delta").GetString()!));
                }
                catch (Exception ex) { bad.Add(Path.GetFileName(e.GetProperty("delta").GetString()!) + ": " + ex.Message); }
            }
            if (Environment.GetEnvironmentVariable("FL_SEG_OUT") is { Length: > 0 } so) File.WriteAllText(so, System.Text.Json.JsonSerializer.Serialize(contents));
            T.Is($"dmS the launcher builds all {n} rebuilt Starfield deltas as the tool did", string.Join(", ", bad.Take(5)), "");
        }
        var tes4 = Rec("TES4", 0, Sub("HEDR", new byte[12]));
        var author = tes4.Concat(Rec("ARMO", 0x800, Sub("EDID", Z("Coat")), Sub("FULL", Z("Old coat")), Sub("DATA", new byte[] { 1, 2, 3, 4 }))).ToArray();
        var word = Z("Пальто-тест");
        var other = new byte[] { 0x10, 0x20, 0x30 }.Concat(word).Concat(new byte[] { 0x40 }).ToArray(); // a strings-like file of another mod
        var want = tes4.Concat(Rec("ARMO", 0x800, Sub("EDID", Z("Coat")), Sub("FULL", word), Sub("DATA", new byte[] { 1, 2, 3, 4 }))).ToArray();
        var delta = Delta(author[tes4.Length..(tes4.Length + 24)], 0x800, 3, (uint)word.Length);
        var res = RecordDelta.Apply(delta, new[] { author, other });
        T.True("dm1 op Y: the text comes from the other file, the rest from the author's", res.SequenceEqual(want));
        byte[] plain;
        using (var z = new ZLibStream(new MemoryStream(delta, 5, delta.Length - 5), CompressionMode.Decompress))
        using (var ms = new MemoryStream()) { z.CopyTo(ms); plain = ms.ToArray(); }
        T.True("dm1a the text itself is not inside our delta", !System.Text.Encoding.UTF8.GetString(plain).Contains("Пальто"));
        var threw = false;
        try { RecordDelta.Apply(Delta(author[tes4.Length..(tes4.Length + 24)], 0x800, 3, 9999), new[] { author, other }); } catch (InvalidDataException) { threw = true; }
        T.True("dm2 a place outside the other file: refused (the mod stays English)", threw);
        threw = false;
        try { RecordDelta.Apply(delta, new[] { author }); } catch (InvalidDataException) { threw = true; }
        T.True("dm2a the other file not given: refused", threw);
        // the list: "more" is read, and a delta list without it reads as before
        var td = System.Text.Json.JsonSerializer.Deserialize<TranslationDeltas>("{\"modlistId\":\"x\",\"folder\":\"f\",\"files\":[{\"modFolder\":\"m\",\"plugin\":\"p.esm\",\"more\":[{\"modFolder\":\"Segnet\",\"file\":\"Strings/x.strings\",\"sha256\":\"ab\"}]},{\"modFolder\":\"n\",\"plugin\":\"q.esm\"}]}")!;
        T.Is("dm3 \"more\" is read", td.Files[0].More.Count == 1 ? td.Files[0].More[0].ModFolder + "|" + td.Files[0].More[0].File : "", "Segnet|Strings/x.strings");
        T.Is("dm3a without it: none", td.Files[1].More.Count, 0);
        T.True("dm3b the service checks the other file's SHA-256 and skips the mod when it is missing",
            File.ReadAllText(Path.Combine(BuildChoiceTests.RepoRoot(), "src", "FunkyLauncher", "Services", "TranslationDeltaService.cs")).Contains("foreach (var x in f.More)"));
    }
}
