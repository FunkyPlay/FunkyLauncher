// Funky Launcher — Copyright (C) 2026 Funky. Licensed under GPL-3.0-or-later.
using System.IO;
using System.Runtime.InteropServices;

namespace FunkyLauncher.Services;

/// <summary>
/// packs and unpacks a file of a Cyberpunk archive with the library of the player's own game (bin\x64\oo2ext_7_win64.dll).
/// The library is not ours: it is neither shipped nor copied, only loaded from the game folder for the moment it is needed.
/// </summary>
public sealed class GamePacking : IDisposable
{
    private const uint Mark = 0x4B52414B; // "KARK"
    private const int Kraken = 8, Normal = 4;

    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate long Unpacker(byte[] src, long srcLen, byte[] dst, long dstLen, int fuzz, int crc, int verbose, IntPtr dBase, long dSize, IntPtr cb, IntPtr cbData, IntPtr mem, long memSize, int phase);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    private delegate long Packer(int codec, byte[] src, long srcLen, byte[] dst, int level, IntPtr options, IntPtr dBase, IntPtr lrm, IntPtr mem, long memSize);

    private readonly IntPtr _lib;
    private readonly Unpacker _unpack;
    private readonly Packer _pack;

    private GamePacking(IntPtr lib)
    {
        _lib = lib;
        _unpack = Marshal.GetDelegateForFunctionPointer<Unpacker>(NativeLibrary.GetExport(lib, "OodleLZ_Decompress"));
        _pack = Marshal.GetDelegateForFunctionPointer<Packer>(NativeLibrary.GetExport(lib, "OodleLZ_Compress"));
    }

    public static string? Library(string? gameDir) =>
        gameDir != null && Path.Combine(gameDir, "bin", "x64", "oo2ext_7_win64.dll") is var f && File.Exists(f) ? f : null;

    /// <summary>Null when the game folder is not known or has no such library.</summary>
    public static GamePacking? Open(string? gameDir)
    {
        if (Library(gameDir) is not { } file || !NativeLibrary.TryLoad(file, out var lib)) return null;
        try { return new GamePacking(lib); }
        catch (EntryPointNotFoundException) { NativeLibrary.Free(lib); return null; }
    }

    public byte[]? Unpack(byte[] packed, int size)
    {
        if (packed.Length == size) return packed; // kept without packing
        if (packed.Length < 9 || BitConverter.ToUInt32(packed, 0) != Mark || BitConverter.ToInt32(packed, 4) != size) return null;
        var o = new byte[size];
        return _unpack(packed[8..], packed.Length - 8, o, size, 1, 0, 0, IntPtr.Zero, 0, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, 3) == size ? o : null;
    }

    /// <summary>Packed and unpacked again to check; null when it does not come back the same.</summary>
    public byte[]? Pack(byte[] plain)
    {
        var o = new byte[plain.Length + 274 * ((plain.Length + 0x3FFFF) / 0x40000) + 65536];
        var n = _pack(Kraken, plain, plain.Length, o, Normal, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0);
        if (n <= 0 || n + 8 >= plain.Length) return null;
        var all = new byte[n + 8];
        BitConverter.GetBytes(Mark).CopyTo(all, 0);
        BitConverter.GetBytes(plain.Length).CopyTo(all, 4);
        Array.Copy(o, 0, all, 8, n);
        return Unpack(all, plain.Length) is { } back && back.AsSpan().SequenceEqual(plain) ? all : null;
    }

    public void Dispose() => NativeLibrary.Free(_lib);
}
