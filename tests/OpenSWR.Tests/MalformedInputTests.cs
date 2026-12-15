using System.Buffers.Binary;
using OpenSWR.Data;
using OpenSWR.Data.Media;

namespace OpenSWR.Tests;

/// <summary>
/// Corrupt headers must fail with InvalidDataException, not hang, crash or allocate gigabytes (no game install needed).
/// </summary>
public class MalformedInputTests
{
    static byte[] Bytes(params uint[] words)
    {
        byte[] b = new byte[words.Length * 4];
        for (int i = 0; i < words.Length; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(i * 4), words[i]);
        }

        return b;
    }

    /// <summary>A facility file with no records reads as empty.</summary>
    [Fact]
    public void AFacilityFileWithNoRecordsIsEmpty() => Assert.Empty(FacilityRecord.Read(Bytes(1, 0, 0, 0)));

    /// <summary>An RLE header claiming a huge image is refused.</summary>
    [Fact]
    public void ARleHeaderClaimingAHugeImageIsRefused() =>
        Assert.Throws<InvalidDataException>(() => RleImage.Decode(Bytes(30000, 30000)));

    /// <summary>An SPT step count beyond the end of the file is refused.</summary>
    [Fact]
    public void ASptStepCountBeyondTheFileIsRefused() =>
        Assert.Throws<InvalidDataException>(() => SptFile.Read(Bytes(1, 7, 0, 4294967280u, 0)));

    /// <summary>A Smacker header with too many frames is refused.</summary>
    [Fact]
    public void ASmackerHeaderWithTooManyFramesIsRefused()
    {
        byte[] file = new byte[104];
        "SMK2"u8.CopyTo(file);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), 64);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(8), 64);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(12), int.MaxValue);
        Assert.Throws<InvalidDataException>(() => new SmackerVideo(file));
    }

    /// <summary>A Smacker header with a huge frame size is refused before allocating.</summary>
    [Fact]
    public void ASmackerHeaderWithAHugeFrameSizeIsRefusedBeforeAllocating()
    {
        byte[] file = new byte[104];
        "SMK2"u8.CopyTo(file);
        // Width x height would overflow.
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), int.MaxValue);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(8), int.MaxValue);
        Assert.Throws<InvalidDataException>(() => new SmackerVideo(file));
    }

    /// <summary>A resource directory pointing back at itself is refused.</summary>
    [Fact]
    public void AResourceDirectoryPointingBackAtItselfIsRefused()
    {
        // Minimal PE32 with one section; the resource root's only entry points at the root itself.
        byte[] file = new byte[1024];
        void W16(int at, int v) => BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(at), (ushort)v);
        void W32(int at, uint v) => BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(at), v);
        W16(0, 23117);
        W32(60, 64);
        W32(64, 17744);
        W16(64 + 6, 1);
        W16(64 + 20, 224);
        int opt = 64 + 24;
        W16(opt, 267);
        // Resource directory RVA.
        W32(opt + 96 + 16, 4096);
        int sec = opt + 224;
        W32(sec + 8, 512);
        W32(sec + 12, 4096);
        W32(sec + 16, 512);
        W32(sec + 20, 512);
        // One id entry.
        W16(512 + 14, 1);
        W32(512 + 16, 1);
        // Type 1, subdirectory at offset 0 = the root.
        W32(512 + 20, 2147483648u);
        Assert.Throws<InvalidDataException>(() => new PeResources(file));
    }

    /// <summary>.x objects nested too deep are refused instead of overflowing the stack.</summary>
    [Fact]
    public void XObjectsNestedTooDeepAreRefused()
    {
        var file = new List<byte>("xof 0302bin 0032"u8.ToArray());
        for (int i = 0; i < 100; i++)
        {
            // Name token, name "A", open brace token.
            file.AddRange([1, 0, 1, 0, 0, 0, (byte)'A', 10, 0]);
        }

        Assert.Throws<InvalidDataException>(() => OpenSWR.Data.Tactical.XFile.Parse(file.ToArray()));
    }

    /// <summary>An SD file claiming a huge count of empty records is refused before allocating.</summary>
    [Fact]
    public void AnSdFileWithAHugeCountOfEmptyRecordsIsRefused() =>
        Assert.Throws<InvalidDataException>(() => SdRecord.Read(Bytes(1, 2147483647, 0, 0)));

    /// <summary>A DIB with a zero, negative or huge side is refused.</summary>
    [Theory]
    [InlineData(0u, 10u)]
    [InlineData(10u, 0u)]
    [InlineData(10u, 4294967286u)]
    [InlineData(20000u, 10u)]
    [InlineData(10u, 20000u)]
    public void ADibWithABadSizeIsRefused(uint width, uint height)
    {
        // BITMAPINFOHEADER: size 40, width, height, 1 plane and 8 bits per pixel, then zeros.
        byte[] dib = Bytes(40, width, height, 524289, 0, 0, 0, 0, 0, 0);
        Assert.Throws<InvalidDataException>(() => IndexedBitmap.FromDib(dib));
    }

    /// <summary>A message placeholder cut off by the end of the template is refused.</summary>
    [Fact]
    public void AMessagePlaceholderCutOffByTheEndIsRefused() =>
        Assert.Throws<InvalidDataException>(() => MessageText.Decode([(byte)'a', (byte)'|', 1, 1]));

    /// <summary>A Smacker tree of only one bits fails instead of overflowing the stack.</summary>
    [Fact]
    public void ASmackerTreeOfOnlyOneBitsFailsInsteadOfOverflowingTheStack()
    {
        // Header ok, 1 frame, tree region of 255 bytes: every bit is a node, so the reader recurses.
        byte[] file = new byte[104 + 5 + 4000];
        "SMK2"u8.CopyTo(file);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(4), 64);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(8), 64);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(12), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(52), 4000);
        file.AsSpan(104 + 5).Fill(255);
        Assert.Throws<InvalidDataException>(() => new SmackerVideo(file));
    }
}
