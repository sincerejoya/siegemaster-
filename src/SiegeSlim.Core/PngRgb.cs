using System.IO.Compression;

namespace SiegeSlim.Core;

/// <summary>Reads 8-bit RGB/RGBA PNG pixels without System.Drawing.</summary>
public static class PngRgb
{
    public static (byte[] Rgb, int Width, int Height) Read(byte[] png) => Read(new MemoryStream(png));

    public static (byte[] Rgb, int Width, int Height) Read(Stream stream)
    {
        var (pixels, width, height, bpp) = Decode(stream);
        if (bpp == 3) return (pixels, width, height);
        var rgb = new byte[width * height * 3];
        for (int src = 0, dst = 0; dst < rgb.Length; src += 4, dst += 3)
        {
            rgb[dst] = pixels[src];
            rgb[dst + 1] = pixels[src + 1];
            rgb[dst + 2] = pixels[src + 2];
        }
        return (rgb, width, height);
    }

    /// <summary>Same as <see cref="Read(Stream)"/> but keeps transparency. Opaque images get alpha 255.</summary>
    public static (byte[] Rgba, int Width, int Height) ReadRgba(Stream stream)
    {
        var (pixels, width, height, bpp) = Decode(stream);
        if (bpp == 4) return (pixels, width, height);
        var rgba = new byte[width * height * 4];
        for (int src = 0, dst = 0; dst < rgba.Length; src += 3, dst += 4)
        {
            rgba[dst] = pixels[src];
            rgba[dst + 1] = pixels[src + 1];
            rgba[dst + 2] = pixels[src + 2];
            rgba[dst + 3] = 255;
        }
        return (rgba, width, height);
    }

    static (byte[] Pixels, int Width, int Height, int Bpp) Decode(Stream stream)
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
        var pixels = new byte[stride * height];
        var prev = new byte[stride];
        var offset = 0;
        for (var y = 0; y < height; y++)
        {
            var filter = raw[offset++];
            var row = new byte[stride];
            Buffer.BlockCopy(raw, offset, row, 0, stride);
            offset += stride;
            Unfilter(filter, row, prev, bpp);
            Buffer.BlockCopy(row, 0, pixels, y * stride, stride);
            prev = row;
        }
        return (pixels, width, height, bpp);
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

    public static byte[] CropUpscaleContrast(byte[] png, double left, double top, double right, double bottom)
    {
        var (rgb, width, height) = Read(png);
        return CropUpscaleContrast(rgb, width, height, left, top, right, bottom);
    }

    /// <summary>Crops already decoded pixels, so reading ten rows does not decode the capture ten times.</summary>
    public static byte[] CropUpscaleContrast(byte[] rgb, int width, int height, double left, double top, double right, double bottom)
    {
        var x0 = Math.Clamp((int)Math.Floor(left * width), 0, Math.Max(0, width - 1));
        var y0 = Math.Clamp((int)Math.Floor(top * height), 0, Math.Max(0, height - 1));
        var x1 = Math.Clamp((int)Math.Ceiling(right * width), x0 + 1, width);
        var y1 = Math.Clamp((int)Math.Ceiling(bottom * height), y0 + 1, height);
        var cw = x1 - x0;
        var ch = y1 - y0;
        var crop = new byte[cw * ch * 3];
        for (var y = 0; y < ch; y++)
        for (var x = 0; x < cw; x++)
        {
            var src = ((y0 + y) * width + (x0 + x)) * 3;
            var dst = (y * cw + x) * 3;
            crop[dst] = rgb[src];
            crop[dst + 1] = rgb[src + 1];
            crop[dst + 2] = rgb[src + 2];
        }
        var upW = cw * 2;
        var upH = ch * 2;
        var up = new byte[upW * upH * 3];
        var min = 255;
        var max = 0;
        for (var y = 0; y < upH; y++)
        for (var x = 0; x < upW; x++)
        {
            var src = ((y / 2) * cw + (x / 2)) * 3;
            var gray = (crop[src] * 3 + crop[src + 1] * 6 + crop[src + 2]) / 10;
            min = Math.Min(min, gray);
            max = Math.Max(max, gray);
            var dst = (y * upW + x) * 3;
            up[dst] = up[dst + 1] = up[dst + 2] = (byte)gray;
        }
        var span = Math.Max(1, max - min);
        for (var i = 0; i < up.Length; i += 3)
        {
            var stretched = (up[i] - min) * 255 / span;
            up[i] = up[i + 1] = up[i + 2] = (byte)stretched;
        }
        return Write(up, upW, upH);
    }

    /// <summary>Crops, enlarges with smooth edges and stretches the contrast. Small text reads far better than with hard pixels.</summary>
    public static byte[] CropSmooth(byte[] rgb, int width, int height, double left, double top, double right, double bottom, double scale)
    {
        var x0 = Math.Clamp((int)(left * width), 0, width - 1);
        var y0 = Math.Clamp((int)(top * height), 0, height - 1);
        var cw = Math.Clamp((int)(right * width), x0 + 1, width) - x0;
        var ch = Math.Clamp((int)(bottom * height), y0 + 1, height) - y0;
        scale = Math.Clamp(scale, 1, 6);
        var gray = new double[cw * ch];
        for (var y = 0; y < ch; y++)
        for (var x = 0; x < cw; x++)
        {
            var i = ((y0 + y) * width + x0 + x) * 3;
            gray[y * cw + x] = (rgb[i] * 3 + rgb[i + 1] * 6 + rgb[i + 2]) / 10.0;
        }
        var min = gray.Min();
        var span = Math.Max(1, gray.Max() - min);
        int w = (int)(cw * scale), h = (int)(ch * scale);
        var up = new byte[w * h * 3];
        for (var y = 0; y < h; y++)
        for (var x = 0; x < w; x++)
        {
            double fx = (x + 0.5) / scale - 0.5, fy = (y + 0.5) / scale - 0.5, sum = 0;
            int ix = (int)Math.Floor(fx), iy = (int)Math.Floor(fy);
            for (var dy = -1; dy <= 2; dy++)
            for (var dx = -1; dx <= 2; dx++)
                sum += gray[Math.Clamp(iy + dy, 0, ch - 1) * cw + Math.Clamp(ix + dx, 0, cw - 1)] * Cubic(fx - ix - dx) * Cubic(fy - iy - dy);
            var at = (y * w + x) * 3;
            up[at] = up[at + 1] = up[at + 2] = (byte)Math.Clamp((sum - min) * 255 / span, 0, 255);
        }
        return Write(up, w, h);

        static double Cubic(double d)
        {
            d = Math.Abs(d);
            return d < 1 ? 1.5 * d * d * d - 2.5 * d * d + 1 : d < 2 ? -0.5 * d * d * d + 2.5 * d * d - 4 * d + 2 : 0;
        }
    }

    public static byte[] Write(byte[] rgb, int width, int height)
    {
        var raw = new byte[(width * 3 + 1) * height];
        for (var y = 0; y < height; y++)
        {
            raw[y * (width * 3 + 1)] = 0;
            Buffer.BlockCopy(rgb, y * width * 3, raw, y * (width * 3 + 1) + 1, width * 3);
        }
        using var compressed = new MemoryStream();
        using (var zlib = new ZLibStream(compressed, CompressionLevel.Fastest, leaveOpen: true))
            zlib.Write(raw);
        var idat = compressed.ToArray();
        using var png = new MemoryStream();
        png.Write([137, 80, 78, 71, 13, 10, 26, 10]);
        WriteChunk(png, "IHDR", Header(width, height));
        WriteChunk(png, "IDAT", idat);
        WriteChunk(png, "IEND", []);
        return png.ToArray();
    }

    static byte[] Header(int width, int height)
    {
        var data = new byte[13];
        WriteInt(data, 0, width);
        WriteInt(data, 4, height);
        data[8] = 8;
        data[9] = 2;
        return data;
    }

    static void WriteChunk(Stream stream, string type, byte[] data)
    {
        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        WriteInt(stream, data.Length);
        stream.Write(typeBytes);
        stream.Write(data);
        var crc = Crc(typeBytes, data);
        WriteInt(stream, (int)crc);
    }

    static void WriteInt(Stream stream, int value)
    {
        stream.WriteByte((byte)(value >> 24));
        stream.WriteByte((byte)(value >> 16));
        stream.WriteByte((byte)(value >> 8));
        stream.WriteByte((byte)value);
    }

    static void WriteInt(byte[] data, int offset, int value)
    {
        data[offset] = (byte)(value >> 24);
        data[offset + 1] = (byte)(value >> 16);
        data[offset + 2] = (byte)(value >> 8);
        data[offset + 3] = (byte)value;
    }

    static uint Crc(byte[] type, byte[] data)
    {
        var crc = 0xFFFFFFFF;
        foreach (var b in type.Concat(data))
        {
            crc ^= b;
            for (var i = 0; i < 8; i++)
                crc = (crc & 1) != 0 ? 0xEDB88320 ^ (crc >> 1) : crc >> 1;
        }
        return crc ^ 0xFFFFFFFF;
    }

    static int ReadInt(BinaryReader reader) =>
        (reader.ReadByte() << 24) | (reader.ReadByte() << 16) | (reader.ReadByte() << 8) | reader.ReadByte();

    static int ReadInt(byte[] data, int offset) =>
        (data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3];
}
