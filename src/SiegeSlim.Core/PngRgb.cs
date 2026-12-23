using System.IO.Compression;

namespace SiegeSlim.Core;

/// <summary>Reads 8-bit RGB/RGBA PNG pixels without System.Drawing.</summary>
public static class PngRgb
{
    public static (byte[] Rgb, int Width, int Height) Read(byte[] png) => Read(new MemoryStream(png));

    public static (byte[] Rgb, int Width, int Height) Read(Stream stream)
    {
        using var reader = new BinaryReader(stream, System.Text.Encoding.ASCII, leaveOpen: true);
        var sig = reader.ReadBytes(8);
        if (sig.Length < 8 || sig[0] != 137 || sig[1] != 80) throw new InvalidDataException("Not a PNG.");
        var width = 0;
        var height = 0;
        byte color = 0;
        using var idat = new MemoryStream();
        while (stream.Position < stream.Length)
        {
            var length = ReadInt(reader);
            var type = System.Text.Encoding.ASCII.GetString(reader.ReadBytes(4));
            var data = reader.ReadBytes(length);
            reader.ReadBytes(4);
            if (type == "IHDR")
            {
                width = ReadInt(data, 0);
                height = ReadInt(data, 4);
                if (data[8] != 8 || data[12] != 0) throw new InvalidDataException("Unsupported PNG.");
                color = data[9];
            }
            else if (type == "IDAT") idat.Write(data);
            else if (type == "IEND") break;
        }
        var bpp = color == 6 ? 4 : color == 2 ? 3 : throw new InvalidDataException("Unsupported PNG color.");
        idat.Position = 0;
        using var inflated = new MemoryStream();
        using (var zlib = new ZLibStream(idat, CompressionMode.Decompress, leaveOpen: true))
            zlib.CopyTo(inflated);
        var raw = inflated.ToArray();
        var stride = width * bpp;
        var rgb = new byte[width * height * 3];
        var prev = new byte[stride];
        var offset = 0;
        for (var y = 0; y < height; y++)
        {
            var filter = raw[offset++];
            var row = new byte[stride];
            Buffer.BlockCopy(raw, offset, row, 0, stride);
            offset += stride;
            Unfilter(filter, row, prev, bpp);
            for (var x = 0; x < width; x++)
            {
                var src = x * bpp;
                var dst = (y * width + x) * 3;
                rgb[dst] = row[src];
                rgb[dst + 1] = row[src + 1];
                rgb[dst + 2] = row[src + 2];
            }
            prev = row;
        }
        return (rgb, width, height);
    }

    public static byte[] Resize(byte[] rgb, int width, int height, int size)
    {
        var dest = new byte[size * size * 3];
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
        {
            var sx = Math.Clamp(x * width / size, 0, width - 1);
            var sy = Math.Clamp(y * height / size, 0, height - 1);
            var src = (sy * width + sx) * 3;
            var dst = (y * size + x) * 3;
            dest[dst] = rgb[src];
            dest[dst + 1] = rgb[src + 1];
            dest[dst + 2] = rgb[src + 2];
        }
        return dest;
    }

    static void Unfilter(byte filter, byte[] row, byte[] prev, int bpp)
    {
        for (var i = 0; i < row.Length; i++)
        {
            var a = i >= bpp ? row[i - bpp] : (byte)0;
            var b = prev[i];
            var c = i >= bpp ? prev[i - bpp] : (byte)0;
            row[i] = filter switch
            {
                1 => (byte)(row[i] + a),
                2 => (byte)(row[i] + b),
                3 => (byte)(row[i] + ((a + b) / 2)),
                4 => (byte)(row[i] + Paeth(a, b, c)),
                _ => row[i],
            };
        }
    }

    static byte Paeth(byte a, byte b, byte c)
    {
        var p = a + b - c;
        var pa = Math.Abs(p - a);
        var pb = Math.Abs(p - b);
        var pc = Math.Abs(p - c);
        if (pa <= pb && pa <= pc) return a;
        return pb <= pc ? b : c;
    }

    static int ReadInt(BinaryReader reader) =>
        (reader.ReadByte() << 24) | (reader.ReadByte() << 16) | (reader.ReadByte() << 8) | reader.ReadByte();

    static int ReadInt(byte[] data, int offset) =>
        (data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3];
}
