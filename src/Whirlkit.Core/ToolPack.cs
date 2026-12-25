using System.Buffers.Binary;
using System.Formats.Tar;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace Whirlkit.Core;

/// <summary>
/// FFmpeg, yt-dlp and QuickJS, packed tightly and put behind the program in Whirlkit.exe itself. They are
/// unpacked once, the first time one is needed, so nothing has to be downloaded.
/// </summary>
/// <remarks>
/// Layout: the packed parts one after the other, a table with two 32-bit numbers for each part (size before and
/// after packing), and at the end: number of parts (32 bit), total length of parts and table (64 bit), 32 bytes
/// SHA-256 of both, and <see cref="Mark"/>.
/// Packing is Windows' own LZMS. It makes programs about half as big as ZIP does.
/// </remarks>
public sealed class ToolPack
{
    private const int PartSize = 48 << 20;
    private const int EndSize = 4 + 8 + 32 + 8;
    private static ReadOnlySpan<byte> Mark => "WHIRLPAK"u8;

    private readonly string _file;
    private readonly long _start;
    private readonly long _length;
    private readonly int _parts;
    private readonly byte[] _hash;

    private ToolPack(string file, long start, long length, int parts, byte[] hash) => (_file, _start, _length, _parts, _hash) = (file, start, length, parts, hash);

    /// <summary>Changes whenever the tools inside do.</summary>
    public string Id => Convert.ToHexString(_hash)[..16];

    /// <summary>Finds the pack in a file. Null if it has none, such as while working on Whirlkit.</summary>
    public static ToolPack? Find(string file)
    {
        // A signature may have been added behind the pack, so look a little further back than the very end.
        const int reach = 64 * 1024;
        try
        {
            using var stream = Open(file);
            var tail = new byte[Math.Min(reach, stream.Length)];
            stream.Position = stream.Length - tail.Length;
            stream.ReadExactly(tail);
            var mark = tail.AsSpan().LastIndexOf(Mark);
            if (mark < EndSize - Mark.Length) return null;

            var end = tail.AsSpan(mark + Mark.Length - EndSize, EndSize);
            var parts = BinaryPrimitives.ReadInt32LittleEndian(end);
            var length = BinaryPrimitives.ReadInt64LittleEndian(end[4..]);
            var start = stream.Length - tail.Length + mark + Mark.Length - EndSize - length;
            return parts is > 0 and < 1000 && length > 0 && start >= 0 ? new ToolPack(file, start, length, parts, end.Slice(12, 32).ToArray()) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Unpacks into a folder. Throws, and leaves no half folder, if the pack is damaged.</summary>
    public void Unpack(string folder)
    {
        var packed = new byte[_length];
        using (var stream = Open(_file))
        {
            stream.Position = _start;
            stream.ReadExactly(packed);
        }

        if (!SHA256.HashData(packed).AsSpan().SequenceEqual(_hash)) throw new InvalidDataException("Whirlkit.exe is damaged. Download it again.");

        var table = packed.AsSpan(packed.Length - _parts * 8).ToArray();
        var sizes = Enumerable.Range(0, _parts).Select(part => (
            Raw: BinaryPrimitives.ReadInt32LittleEndian(table.AsSpan(part * 8)),
            Packed: BinaryPrimitives.ReadInt32LittleEndian(table.AsSpan(part * 8 + 4)))).ToArray();
        var parts = new byte[_parts][];
        Parallel.For(0, _parts, part =>
            parts[part] = Lzms.Unpack(packed.AsSpan(sizes[..part].Sum(size => size.Packed), sizes[part].Packed).ToArray(), sizes[part].Raw));

        Directory.CreateDirectory(Path.GetDirectoryName(folder)!);
        var temp = SafeFile.TempPathIn(Path.GetDirectoryName(folder)!);
        try
        {
            Directory.CreateDirectory(temp);
            using (var tar = new MemoryStream(sizes.Sum(size => size.Raw)))
            {
                foreach (var part in parts) tar.Write(part);
                tar.Position = 0;
                TarFile.ExtractToDirectory(tar, temp, overwriteFiles: false);
            }

            if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true);
            Directory.Move(temp, folder);
        }
        finally
        {
            if (Directory.Exists(temp)) SafeFile.TryDelete(temp);
        }
    }

    /// <summary>Packs a folder and writes it behind a program. Used when a release is made.</summary>
    public static void Append(string folder, string program)
    {
        using var tar = new MemoryStream();
        TarFile.CreateFromDirectory(folder, tar, includeBaseDirectory: false);
        var parts = tar.ToArray().Chunk(PartSize).ToArray();
        var packed = new byte[parts.Length][];
        Parallel.For(0, parts.Length, part => packed[part] = Lzms.Pack(parts[part]));

        using var body = new MemoryStream();
        foreach (var part in packed) body.Write(part);
        Span<byte> number = stackalloc byte[8];
        for (var part = 0; part < parts.Length; part++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(number, parts[part].Length);
            BinaryPrimitives.WriteInt32LittleEndian(number[4..], packed[part].Length);
            body.Write(number);
        }

        var bytes = body.ToArray();
        using var file = new FileStream(program, FileMode.Append, FileAccess.Write);
        file.Write(bytes);
        BinaryPrimitives.WriteInt32LittleEndian(number, parts.Length);
        file.Write(number[..4]);
        BinaryPrimitives.WriteInt64LittleEndian(number, bytes.Length);
        file.Write(number);
        file.Write(SHA256.HashData(bytes));
        file.Write(Mark);
    }

    /// <summary>The running program's file can be read, but others may be reading it too.</summary>
    private static FileStream Open(string file) => new(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

    /// <summary>Windows' Compression API, in Windows since version 8.</summary>
    private static class Lzms
    {
        private const uint Algorithm = 5;

        public static byte[] Pack(byte[] raw)
        {
            const int blockSize = 1;
            uint wholePart = 64 << 20;
            Check(CreateCompressor(Algorithm, 0, out var packer));
            try
            {
                Check(SetCompressorInformation(packer, blockSize, ref wholePart, sizeof(uint)));
                var packed = new byte[raw.Length + 65536];
                Check(Compress(packer, raw, raw.Length, packed, packed.Length, out var length));
                return packed[..(int)length];
            }
            finally
            {
                CloseCompressor(packer);
            }
        }

        public static byte[] Unpack(byte[] packed, int size)
        {
            Check(CreateDecompressor(Algorithm, 0, out var unpacker));
            try
            {
                var raw = new byte[size];
                Check(Decompress(unpacker, packed, packed.Length, raw, raw.Length, out var length));
                return length == size ? raw : throw new InvalidDataException("The tools in Whirlkit.exe are damaged");
            }
            finally
            {
                CloseDecompressor(unpacker);
            }
        }

        private static void Check(bool worked)
        {
            if (!worked) throw new InvalidDataException($"Windows could not unpack the tools (error {Marshal.GetLastPInvokeError()})");
        }

        [DllImport("cabinet.dll", SetLastError = true)]
        private static extern bool CreateCompressor(uint algorithm, nint allocation, out nint compressor);

        [DllImport("cabinet.dll", SetLastError = true)]
        private static extern bool SetCompressorInformation(nint compressor, int what, ref uint value, nint size);

        [DllImport("cabinet.dll", SetLastError = true)]
        private static extern bool Compress(nint compressor, byte[] from, nint fromSize, byte[] to, nint toSize, out nint used);

        [DllImport("cabinet.dll")]
        private static extern bool CloseCompressor(nint compressor);

        [DllImport("cabinet.dll", SetLastError = true)]
        private static extern bool CreateDecompressor(uint algorithm, nint allocation, out nint decompressor);

        [DllImport("cabinet.dll", SetLastError = true)]
        private static extern bool Decompress(nint decompressor, byte[] from, nint fromSize, byte[] to, nint toSize, out nint used);

        [DllImport("cabinet.dll")]
        private static extern bool CloseDecompressor(nint decompressor);
    }
}
