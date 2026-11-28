namespace HackthonSpurs.Worker.Ocr.Rendering;

/// <summary>Verify ZIP entry CRC-32 without an added runtime dependency.</summary>
internal static class ZipChecksum
{
    private static readonly uint[] Table = BuildTable();

    /// <summary>Compare the CRC-32 of bytes with the checksum declared by the ZIP entry.</summary>
    internal static bool Matches(ReadOnlySpan<byte> bytes, uint expected)
    {
        uint crc = uint.MaxValue;
        foreach (byte value in bytes) crc = Table[(crc ^ value) & 0xff] ^ (crc >> 8);
        return ~crc == expected;
    }

    /// <summary>Build the reflected ZIP CRC-32 lookup table once.</summary>
    private static uint[] BuildTable()
    {
        var result = new uint[256];
        for (uint i = 0; i < result.Length; i++)
        {
            uint value = i;
            for (int bit = 0; bit < 8; bit++)
                value = (value >> 1) ^ ((value & 1) == 0 ? 0u : 0xedb88320u);
            result[i] = value;
        }
        return result;
    }
}
