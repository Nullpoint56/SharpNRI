// The loader tests' data: bytes computed here, and the same bytes compressed by DirectStorage's codec,
// committed as LoaderData/<name>.gdeflate, since the codec exists on Windows only and the format is the
// same for every backend. Regenerate after changing the data (Windows, dstorage.dll beside the tests):
//
//     $env:SHARPNRI_TEST_CHILD = 'loader-data'; tests/SharpNRI.Tests/bin/Release/net11.0/SharpNRI.Tests.exe

using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using SharpNRI.Native;

namespace SharpNRI.Tests;

internal static unsafe class LoaderData
{
    private const string ChildVariable = "SHARPNRI_TEST_CHILD";
    private const string ChildName = "loader-data";

    /// <summary>A few 64 KiB GDEFLATE tiles, the last one partial.</summary>
    public static readonly byte[] Buffer = Bytes(300_000, 1);

    /// <summary>The whole mip chain of <see cref="Texture"/>, one layer.</summary>
    public static readonly byte[] Mips = Bytes(MipLayout(Texture, 0, Texture.mipNum).Last().End, 2);

    /// <summary>Two sparse tiles, whatever their shape is on the device.</summary>
    public static readonly byte[] Tiles = Bytes(2 * (int)NriApi.SPARSE_TILE_SIZE, 3);

    /// <summary>Neither side a power of 2, so rows and mips need their alignment.</summary>
    public static TextureDesc Texture => new()
    {
        type = TextureType.TEXTURE_2D, usage = TextureUsageBits.SHADER_RESOURCE, format = Format.RGBA8_UNORM,
        width = 100, height = 60, depth = 1, mipNum = 7, layerNum = 2, sampleNum = 1,
    };

    /// <summary>One mip in a request's data: rows at multiples of 256 bytes, mips at multiples of 512, the last row not padded.</summary>
    internal readonly record struct Mip(int Index, int Width, int Height, int Offset, int RowPitch, int End);

    internal static List<Mip> MipLayout(TextureDesc texture, int mipOffset, int mipNum)
    {
        var mips = new List<Mip>();
        var end = 0;
        for (var i = mipOffset; i < mipOffset + mipNum; i++)
        {
            int width = Math.Max(texture.width >> i, 1), height = Math.Max(texture.height >> i, 1);
            var offset = (end + 511) / 512 * 512;
            var rowPitch = (width * 4 + 255) / 256 * 256;
            end = offset + rowPitch * (height - 1) + width * 4;
            mips.Add(new Mip(i, width, height, offset, rowPitch, end));
        }
        return mips;
    }

    /// <summary>The committed compressed form of <see cref="Buffer"/>, <see cref="Mips"/> or <see cref="Tiles"/>.</summary>
    public static byte[] Compressed(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "LoaderData", name + ".gdeflate"));

    /// <summary>The full tiles of a compressed stream repeated until there are <paramref name="tileNum"/>.</summary>
    public static byte[] RepeatTiles(byte[] compressed, int tileNum)
    {
        // TileStream: id, id ^ 0xFF, tile number (16 bits); tile size index (2 bits), size of the last tile
        // (18 bits, 0 when full); per tile the offset of its data after this table, the first one's entry
        // being the size of the last tile's data
        const int header = 8;
        var words = MemoryMarshal.Cast<byte, uint>(compressed);
        int sourceNum = (int)(words[0] >> 16), fullNum = words[1] >> 2 == 0 ? sourceNum : sourceNum - 1, table = header + sourceNum * 4;
        static int Begin(int tile, ReadOnlySpan<uint> w) => tile == 0 ? 0 : (int)w[2 + tile];
        var stream = new List<byte>();
        var offsets = new uint[tileNum];
        var size = 0;
        for (var i = 0; i < tileNum; i++)
        {
            var tile = i % fullNum;
            var begin = Begin(tile, words);
            size = (tile + 1 == sourceNum ? begin + (int)words[2] : Begin(tile + 1, words)) - begin;
            offsets[i] = (uint)stream.Count;
            stream.AddRange(compressed.AsSpan(table + begin, size));
        }
        offsets[0] = (uint)size;
        uint[] head = [(words[0] & 0xFFFF) | ((uint)tileNum << 16), words[1] & 3];
        return [.. MemoryMarshal.AsBytes(head.AsSpan()), .. MemoryMarshal.AsBytes(offsets.AsSpan()), .. stream];
    }

    // Deterministic, and compressible in every way a decoder has to handle: literals of different entropy,
    // runs (matches of distance 1), copies from far back, and incompressible stretches.
    private static byte[] Bytes(int size, uint seed)
    {
        var data = new byte[size];
        var state = seed * 2654435761u + 1;
        uint Next()
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return state;
        }
        for (var i = 0; i < size;)
        {
            var length = Math.Min(16 + (int)(Next() % 700), size - i);
            switch (Next() % 6)
            {
                case 0: // random
                    for (var j = 0; j < length / 4; j++) data[i + j] = (byte)Next();
                    length = Math.Max(length / 4, 1);
                    break;
                case 1: // a run
                    data.AsSpan(i, length).Fill((byte)Next());
                    break;
                case 2: // few symbols
                    for (var j = 0; j < length; j++) data[i + j] = (byte)('a' + Next() % 5);
                    break;
                case 3: // a ramp
                    for (var j = 0; j < length; j++) data[i + j] = (byte)(i + j);
                    break;
                default: // a copy
                    if (i == 0) break;
                    var distance = 1 + (int)(Next() % (uint)Math.Min(i, 60_000));
                    for (var j = 0; j < length; j++) data[i + j] = data[i + j - distance];
                    break;
            }
            i += length;
        }
        return data;
    }

    [ModuleInitializer]
    [System.Diagnostics.CodeAnalysis.SuppressMessage("Usage", "CA2255", Justification = "the child mode must run before xunit's entry point")]
    internal static void WriteIfAsked()
    {
        if (Environment.GetEnvironmentVariable(ChildVariable) != ChildName) return;
        var root = typeof(LoaderData).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == "RepoRoot").Value!;
        var folder = Path.GetFullPath(Path.Combine(root, "tests", "SharpNRI.Tests", "LoaderData"));
        Directory.CreateDirectory(folder);
        foreach (var (name, data) in new[] { ("buffer", Buffer), ("mips", Mips), ("tiles", Tiles) })
        {
            var compressed = Compress(data);
            File.WriteAllBytes(Path.Combine(folder, name + ".gdeflate"), compressed);
            Console.WriteLine($"{name}: {data.Length} -> {compressed.Length} bytes");
        }
        Console.Out.Flush();
        Environment.Exit(0);
    }

    // IDStorageCompressionCodec: 0-2 IUnknown, 3 CompressBuffer, 4 DecompressBuffer, 5 CompressBufferBound
    private static byte[] Compress(byte[] data)
    {
        const byte gdeflate = 1;
        const int bestRatio = 1;
        var iid = new Guid("84ef5121-9b43-4d03-b5c1-cc34606b262d");
        void* codec = null;
        Marshal.ThrowExceptionForHR(DStorageCreateCompressionCodec(gdeflate, 1, &iid, &codec));
        var table = *(void***)codec;
        try
        {
            var bound = ((delegate* unmanaged[Stdcall]<void*, nuint, nuint>)table[5])(codec, (nuint)data.Length);
            var compressed = new byte[bound];
            nuint size = 0;
            fixed (byte* source = data)
            fixed (byte* destination = compressed)
                Marshal.ThrowExceptionForHR(((delegate* unmanaged[Stdcall]<void*, void*, nuint, int, void*, nuint, nuint*, int>)table[3])(codec, source, (nuint)data.Length, bestRatio, destination, bound, &size));
            return compressed[..(int)size];
        }
        finally
        {
            ((delegate* unmanaged[Stdcall]<void*, uint>)table[2])(codec);
        }
    }

    [DllImport("dstorage", ExactSpelling = true)]
    private static extern int DStorageCreateCompressionCodec(byte format, uint threads, Guid* iid, void** codec);
}
