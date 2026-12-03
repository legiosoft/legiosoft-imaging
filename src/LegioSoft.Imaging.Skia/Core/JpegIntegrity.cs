namespace LegioSoft.Imaging.Skia.Core;

/// <summary>
/// Catches JPEGs whose header promises far more image data than the file contains.
/// </summary>
/// <remarks>
/// When the compressed data ends early but the file still ends with an EOI marker, libjpeg fills the missing
/// blocks with gray and Skia reports success. This check walks the marker structure and compares the size of
/// the entropy-coded data with a lower bound that every valid file meets: in a Huffman-coded JPEG each 8x8
/// block needs at least one code for its DC coefficient and, in baseline files, one more for its AC
/// coefficients, and Huffman codes are at least one bit long. A file with less than half that amount is
/// rejected (the half is slack, so files close to the bound are never rejected by mistake).
/// Arithmetic-coded and lossless JPEGs are not checked.
/// </remarks>
internal static class JpegIntegrity
{
    /// <summary>
    /// Throws when a JPEG's compressed data is too small for the size in its header.
    /// </summary>
    /// <param name="data">Encoded file.</param>
    /// <exception cref="InvalidOperationException">Thrown when the data cannot hold the declared image.</exception>
    public static void Validate(ReadOnlySpan<byte> data)
    {
        if (data.Length < 4 || data[0] != 0xFF || data[1] != 0xD8)
            return;

        long blocks = 0;
        var bitsPerBlock = 0;
        long scanBytes = 0;
        var position = 2;

        while (position + 4 <= data.Length)
        {
            if (data[position] != 0xFF)
                return; // not a marker where one is expected; leave it to the decoder

            var marker = data[position + 1];
            if (marker == 0xFF)
            {
                position++; // fill byte
                continue;
            }

            if (marker == 0xD9)
                break; // EOI

            if (marker is 0x01 or (>= 0xD0 and <= 0xD7))
            {
                position += 2;
                continue;
            }

            var length = (data[position + 2] << 8) | data[position + 3];
            if (length < 2 || position + 2 + length > data.Length)
                return; // truncated header; the decoder reports it

            var segment = position + 4;
            if (marker is 0xC0 or 0xC1 or 0xC2)
            {
                if (!TryCountBlocks(data, segment, length - 2, out blocks))
                    return;

                bitsPerBlock = marker == 0xC2 ? 1 : 2;
            }
            else if (marker is >= 0xC3 and <= 0xCF and not 0xC4 and not 0xC8 and not 0xCC)
            {
                return; // lossless or arithmetic coding: no simple bound
            }

            position += 2 + length;

            if (marker == 0xDA)
            {
                // Entropy-coded data runs to the next marker other than a stuffed 0xFF00 or a restart marker.
                var start = position;
                while (position + 1 < data.Length)
                {
                    if (data[position] == 0xFF && data[position + 1] != 0x00 &&
                        data[position + 1] is not (>= 0xD0 and <= 0xD7) && data[position + 1] != 0xFF)
                    {
                        break;
                    }

                    position++;
                }

                scanBytes += position - start;
            }
        }

        if (blocks <= 0 || bitsPerBlock == 0)
            return;

        // Only half the theoretical minimum is required: valid files can sit right at the bound (e.g. a flat
        // progressive image with optimized tables), while lying headers are off by orders of magnitude.
        var minimumBytes = blocks * bitsPerBlock / 16;
        if (scanBytes < minimumBytes)
        {
            throw new InvalidOperationException(
                $"The image is incomplete or corrupted: the JPEG header declares {blocks} blocks, which need at " +
                $"least {minimumBytes * 2} bytes of image data, but the file has {scanBytes}.");
        }
    }

    /// <summary>
    /// Counts the 8x8 blocks of all components from an SOF segment.
    /// </summary>
    private static bool TryCountBlocks(ReadOnlySpan<byte> data, int offset, int length, out long blocks)
    {
        blocks = 0;
        if (length < 6)
            return false;

        var height = (data[offset + 1] << 8) | data[offset + 2];
        var width = (data[offset + 3] << 8) | data[offset + 4];
        var components = data[offset + 5];
        if (width == 0 || height == 0 || components == 0 || length < 6 + components * 3)
            return false;

        int maxH = 1, maxV = 1;
        for (var i = 0; i < components; i++)
        {
            var sampling = data[offset + 6 + i * 3 + 1];
            maxH = Math.Max(maxH, sampling >> 4);
            maxV = Math.Max(maxV, sampling & 0x0F);
        }

        for (var i = 0; i < components; i++)
        {
            var sampling = data[offset + 6 + i * 3 + 1];
            var h = Math.Max(1, sampling >> 4);
            var v = Math.Max(1, sampling & 0x0F);
            var componentWidth = (width * (long)h + maxH - 1) / maxH;
            var componentHeight = (height * (long)v + maxV - 1) / maxV;
            blocks += ((componentWidth + 7) / 8) * ((componentHeight + 7) / 8);
        }

        return true;
    }
}
