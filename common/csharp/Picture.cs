// Pictures of a job ( Job.cs ): the photos a person gives of a board or a car, and what the AI draws on them.
// Read: PNG ( the web page turns every photo into one, so this program needs no JPEG reader ). Written: baseline JPEG,
// small enough to go to a chat. Drawing: lines, circles, boxes, arrows and a small font. No packages.

using System.IO.Compression;

namespace AdHocScope;

/// <summary>An RGB image, three bytes a pixel, top row first.</summary>
internal sealed class Picture(int width, int height)
{
    public readonly int Width = width, Height = height;
    public readonly byte[] Pixels = new byte[width * height * 3];
    public const int MostPixels = 40_000_000;

    // ------------------------------------------------------------------------------------------- PNG in

    /// <summary>An 8 or 16 bit PNG without interlace; alpha is dropped ( a photo has none ).</summary>
    public static Picture FromPng(byte[] file)
    {
        if (file.Length < 33 || file[0] != 0x89 || file[1] != 'P' || file[2] != 'N' || file[3] != 'G')
            throw new ScopeException("not a PNG picture", "give a .png, or add the photo on the board page ( /j ), which takes any photo");
        int width = 0, height = 0, depth = 0, color = 0, interlace = 0;
        byte[] palette = [];
        var data = new MemoryStream();
        for (var at = 8; at + 8 <= file.Length;)
        {
            var length = Big(file, at);
            if (length < 0 || at + 12 + (long)length > file.Length)
                break;
            var type = System.Text.Encoding.ASCII.GetString(file, at + 4, 4);
            var body = at + 8;
            if (type == "IHDR")
                (width, height, depth, color, interlace) = (Big(file, body), Big(file, body + 4), file[body + 8], file[body + 9], file[body + 12]);
            else if (type == "PLTE")
                palette = file[body..(body + length)];
            else if (type == "IDAT")
                data.Write(file, body, length);
            else if (type == "IEND")
                break;
            at = body + length + 4;
        }

        var channels = color switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => 0 };
        if (channels == 0 || depth is not (8 or 16) || interlace != 0 || width <= 0 || height <= 0 || (long)width * height > MostPixels ||
            color == 3 && (depth != 8 || palette.Length == 0))
            throw new ScopeException("this PNG is not read here ( 8 or 16 bit, no interlace, at most 40 megapixels )",
                "add the photo on the board page ( /j ) instead");

        var pixel = channels * depth / 8;
        var row = new byte[width * pixel];
        var above = new byte[width * pixel];
        var picture = new Picture(width, height);
        data.Position = 0;
        using var zlib = new ZLibStream(data, CompressionMode.Decompress);
        Span<byte> filter = stackalloc byte[1];
        for (var y = 0; y < height; y++)
        {
            zlib.ReadExactly(filter);
            zlib.ReadExactly(row);
            Unfilter(filter[0], row, above, pixel);
            var to = y * width * 3;
            for (var x = 0; x < width; x++, to += 3)
            {
                var from = x * pixel;
                if (color == 3)
                {
                    var entry = row[from] * 3;
                    if (entry + 3 <= palette.Length)
                        palette.AsSpan(entry, 3).CopyTo(picture.Pixels.AsSpan(to));
                }
                else if (color is 0 or 4)
                    picture.Pixels[to] = picture.Pixels[to + 1] = picture.Pixels[to + 2] = row[from];
                else // of 16 bits the high byte comes first: it is the value
                    (picture.Pixels[to], picture.Pixels[to + 1], picture.Pixels[to + 2]) = (row[from], row[from + depth / 8], row[from + 2 * depth / 8]);
            }

            (row, above) = (above, row);
        }

        return picture;
    }

    static int Big(byte[] b, int at) => b[at] << 24 | b[at + 1] << 16 | b[at + 2] << 8 | b[at + 3];

    static void Unfilter(byte filter, byte[] row, byte[] above, int pixel)
    {
        for (var i = 0; i < row.Length; i++)
        {
            int left = i >= pixel ? row[i - pixel] : 0, up = above[i], corner = i >= pixel ? above[i - pixel] : 0;
            row[i] += filter switch
            {
                0 => 0,
                1 => (byte)left,
                2 => (byte)up,
                3 => (byte)((left + up) / 2),
                4 => (byte)Paeth(left, up, corner),
                _ => throw new ScopeException("a broken PNG", "add the photo again"),
            };
        }

        static int Paeth(int a, int b, int c)
        {
            var p = a + b - c;
            int pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
        }
    }

    // ------------------------------------------------------------------------------------------- size

    /// <summary>The part x, y, w, h ( clipped to the picture ) as a picture of outWidth x outHeight: averaged where it
    /// shrinks, between the nearest pixels where it grows.</summary>
    public Picture Part(int x, int y, int w, int h, int outWidth, int outHeight)
    {
        var made = new Picture(outWidth, outHeight);
        double sx = (double)w / outWidth, sy = (double)h / outHeight;
        var shrinks = sx > 1 || sy > 1;
        Parallel.For(0, outHeight, j =>
        {
            for (var i = 0; i < outWidth; i++)
            {
                var to = (j * outWidth + i) * 3;
                if (shrinks) // the average of what the pixel covers
                {
                    int fromX = x + (int)(i * sx), toX = x + Math.Max((int)((i + 1) * sx), (int)(i * sx) + 1);
                    int fromY = y + (int)(j * sy), toY = y + Math.Max((int)((j + 1) * sy), (int)(j * sy) + 1);
                    int r = 0, g = 0, b = 0, n = 0;
                    for (var yy = fromY; yy < toY; yy++)
                    for (var xx = fromX; xx < toX; xx++)
                    {
                        var at = (Math.Clamp(yy, 0, Height - 1) * Width + Math.Clamp(xx, 0, Width - 1)) * 3;
                        r += Pixels[at];
                        g += Pixels[at + 1];
                        b += Pixels[at + 2];
                        n++;
                    }

                    (made.Pixels[to], made.Pixels[to + 1], made.Pixels[to + 2]) = ((byte)(r / n), (byte)(g / n), (byte)(b / n));
                }
                else
                {
                    double fx = Math.Clamp(x + (i + 0.5) * sx - 0.5, 0, Width - 1), fy = Math.Clamp(y + (j + 0.5) * sy - 0.5, 0, Height - 1);
                    int x0 = (int)fx, y0 = (int)fy, x1 = Math.Min(x0 + 1, Width - 1), y1 = Math.Min(y0 + 1, Height - 1);
                    double tx = fx - x0, ty = fy - y0;
                    for (var c = 0; c < 3; c++)
                        made.Pixels[to + c] = (byte)(Pixels[(y0 * Width + x0) * 3 + c] * (1 - tx) * (1 - ty) + Pixels[(y0 * Width + x1) * 3 + c] * tx * (1 - ty) +
                                                     Pixels[(y1 * Width + x0) * 3 + c] * (1 - tx) * ty + Pixels[(y1 * Width + x1) * 3 + c] * tx * ty);
                }
            }
        });
        return made;
    }

    // ------------------------------------------------------------------------------------------- drawing

    public void Dot(int x, int y, uint color, double alpha = 1)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height)
            return;
        var at = (y * Width + x) * 3;
        for (var c = 0; c < 3; c++)
            Pixels[at + c] = (byte)(Pixels[at + c] * (1 - alpha) + (color >> (16 - 8 * c) & 255) * alpha);
    }

    public void Disc(int cx, int cy, int radius, uint color)
    {
        for (var y = -radius; y <= radius; y++)
        for (var x = -radius; x <= radius; x++)
            if (x * x + y * y <= radius * radius)
                Dot(cx + x, cy + y, color);
    }

    public void Ring(int cx, int cy, int radius, int thick, uint color)
    {
        for (var y = -radius; y <= radius; y++)
        for (var x = -radius; x <= radius; x++)
            if (x * x + y * y <= radius * radius && x * x + y * y >= (radius - thick) * (radius - thick))
                Dot(cx + x, cy + y, color);
    }

    public void Line(double x0, double y0, double x1, double y1, int thick, uint color, double alpha = 1)
    {
        var steps = (int)Math.Max(Math.Abs(x1 - x0), Math.Abs(y1 - y0)) + 1;
        var half = thick / 2;
        for (var i = 0; i <= steps; i++)
        {
            var (x, y) = ((int)Math.Round(x0 + (x1 - x0) * i / steps), (int)Math.Round(y0 + (y1 - y0) * i / steps));
            if (alpha < 1)
                Dot(x, y, color, alpha);
            else
                for (var dy = -half; dy < thick - half; dy++)
                for (var dx = -half; dx < thick - half; dx++)
                    Dot(x + dx, y + dy, color);
        }
    }

    /// <summary>A line with its head at x1, y1, dark around, so that it is seen on any photo.</summary>
    public void Arrow(double x0, double y0, double x1, double y1, uint color)
    {
        var length = Math.Max(1, Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0)));
        var (ux, uy) = ((x1 - x0) / length, (y1 - y0) / length);
        foreach (var (thick, tone) in new[] { (7, 0x000000u), (3, color) })
        {
            Line(x0, y0, x1, y1, thick, tone);
            Line(x1, y1, x1 - 16 * ux + 9 * uy, y1 - 16 * uy - 9 * ux, thick, tone);
            Line(x1, y1, x1 - 16 * ux - 9 * uy, y1 - 16 * uy + 9 * ux, thick, tone);
        }
    }

    public void Box(double x0, double y0, double x1, double y1, uint color)
    {
        foreach (var (thick, tone) in new[] { (7, 0x000000u), (3, color) })
        {
            Line(x0, y0, x1, y0, thick, tone);
            Line(x1, y0, x1, y1, thick, tone);
            Line(x1, y1, x0, y1, thick, tone);
            Line(x0, y1, x0, y0, thick, tone);
        }
    }

    // ------------------------------------------------------------------------------------------- text, 5 x 7

    static readonly Dictionary<char, string> Glyphs = new()
    {
        ['0'] = "0E11131519110E", ['1'] = "040C040404040E", ['2'] = "0E11010204081F", ['3'] = "1F02040201110E",
        ['4'] = "02060A121F0202", ['5'] = "1F101E0101110E", ['6'] = "0608101E11110E", ['7'] = "1F010204080808",
        ['8'] = "0E11110E11110E", ['9'] = "0E11110F01020C", ['A'] = "0E11111F111111", ['B'] = "1E11111E11111E",
        ['C'] = "0E11101010110E", ['D'] = "1C12111111121C", ['E'] = "1F10101E10101F", ['F'] = "1F10101E101010",
        ['G'] = "0E11101713110F", ['H'] = "1111111F111111", ['I'] = "0E04040404040E", ['J'] = "0702020202120C",
        ['K'] = "11121418141211", ['L'] = "1010101010101F", ['M'] = "111B1515111111", ['N'] = "11111915131111",
        ['O'] = "0E11111111110E", ['P'] = "1E11111E101010", ['Q'] = "0E11111115120D", ['R'] = "1E11111E141211",
        ['S'] = "0F10100E01011E", ['T'] = "1F040404040404", ['U'] = "1111111111110E", ['V'] = "11111111110A04",
        ['W'] = "1111111515150A", ['X'] = "11110A040A1111", ['Y'] = "1111110A040404", ['Z'] = "1F01020408101F",
        ['.'] = "00000000000C0C", ['-'] = "0000001F000000", ['+'] = "0004041F040400", ['/'] = "00010204081000",
        ['_'] = "0000000000001F", [':'] = "000C0C000C0C00", ['?'] = "0E110102040004", ['!'] = "04040404040004",
        ['>'] = "08040201020408", ['^'] = "040A1100000000", ['='] = "00001F001F0000",
        // units: m is not M
        ['m'] = "00001A15151111", ['u'] = "0000111111130D", ['s'] = "00000E100E011E", ['n'] = "00001619111111", ['k'] = "10101214181412",
        ['('] = "02040808080402", [')'] = "08040202020408", ['~'] = "00000815020000",
    };

    public static int TextWidth(string text, int scale) => text.Length * 6 * scale - scale;

    /// <summary>Latin capitals ( small letters are written so, but those of units ), digits and a few marks; other characters are left blank.</summary>
    public void Text(int x, int y, string text, int scale, uint color)
    {
        foreach (var c in text)
        {
            if (Glyphs.TryGetValue(c, out var rows) || Glyphs.TryGetValue(char.ToUpperInvariant(c), out rows))
                for (var j = 0; j < 7; j++)
                {
                    var bits = Convert.ToInt32(rows.Substring(2 * j, 2), 16);
                    for (var i = 0; i < 5; i++)
                        if ((bits & 16 >> i) != 0)
                            for (var dy = 0; dy < scale; dy++)
                            for (var dx = 0; dx < scale; dx++)
                                Dot(x + i * scale + dx, y + j * scale + dy, color);
                }

            x += 6 * scale;
        }
    }

    /// <summary>Text on a filled label, its left middle at x, y; kept inside the picture.</summary>
    public void Label(int x, int y, string text, uint back, uint ink, int scale = 2)
    {
        int w = TextWidth(text, scale) + 8, h = 7 * scale + 8;
        x = Math.Clamp(x, 0, Math.Max(0, Width - w));
        y = Math.Clamp(y - h / 2, 0, Math.Max(0, Height - h));
        for (var j = 0; j < h; j++)
        for (var i = 0; i < w; i++)
            Dot(x + i, y + j, i == 0 || j == 0 || i == w - 1 || j == h - 1 ? 0 : back);
        Text(x + 4, y + 4, text, scale, ink);
    }

    // ------------------------------------------------------------------------------------------- JPEG out

    // baseline, no chroma subsampling: thin coloured marks and markings on chips stay sharp
    static readonly byte[] ZigZag =
    [
        0, 1, 8, 16, 9, 2, 3, 10, 17, 24, 32, 25, 18, 11, 4, 5, 12, 19, 26, 33, 40, 48, 41, 34, 27, 20, 13, 6, 7, 14, 21, 28,
        35, 42, 49, 56, 57, 50, 43, 36, 29, 22, 15, 23, 30, 37, 44, 51, 58, 59, 52, 45, 38, 31, 39, 46, 53, 60, 61, 54, 47, 55, 62, 63,
    ];

    static readonly byte[] LumaBase =
    [
        16, 11, 10, 16, 24, 40, 51, 61, 12, 12, 14, 19, 26, 58, 60, 55, 14, 13, 16, 24, 40, 57, 69, 56, 14, 17, 22, 29, 51, 87, 80, 62,
        18, 22, 37, 56, 68, 109, 103, 77, 24, 35, 55, 64, 81, 104, 113, 92, 49, 64, 78, 87, 103, 121, 120, 101, 72, 92, 95, 98, 112, 100, 103, 99,
    ];

    static readonly byte[] ChromaBase =
    [
        17, 18, 24, 47, 99, 99, 99, 99, 18, 21, 26, 66, 99, 99, 99, 99, 24, 26, 56, 99, 99, 99, 99, 99, 47, 66, 99, 99, 99, 99, 99, 99,
        99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99, 99,
    ];

    // the standard Huffman tables of the JPEG standard ( annex K ): how many codes of each length, then the symbols
    static readonly byte[] DcLumaCounts = [0, 1, 5, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 0];
    static readonly byte[] DcChromaCounts = [0, 3, 1, 1, 1, 1, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0];
    static readonly byte[] DcSymbols = [0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11];
    static readonly byte[] AcLumaCounts = [0, 2, 1, 3, 3, 2, 4, 3, 5, 5, 4, 4, 0, 0, 1, 0x7D];
    static readonly byte[] AcChromaCounts = [0, 2, 1, 2, 4, 4, 3, 4, 7, 5, 4, 4, 0, 1, 2, 0x77];

    static readonly byte[] AcLumaSymbols = Convert.FromHexString(
        "01020300041105122131410613516107227114328191A1082342B1C11552D1F02433627282090A161718191A25262728292A3435363738393A434445" +
        "464748494A535455565758595A636465666768696A737475767778797A838485868788898A92939495969798999AA2A3A4A5A6A7A8A9AAB2B3B4B5B6" +
        "B7B8B9BAC2C3C4C5C6C7C8C9CAD2D3D4D5D6D7D8D9DAE1E2E3E4E5E6E7E8E9EAF1F2F3F4F5F6F7F8F9FA");

    static readonly byte[] AcChromaSymbols = Convert.FromHexString(
        "000102031104052131061241510761711322328108144291A1B1C109233352F0156272D10A162434E125F11718191A262728292A35363738393A4344" +
        "45464748494A535455565758595A636465666768696A737475767778797A82838485868788898A92939495969798999AA2A3A4A5A6A7A8A9AAB2B3B4" +
        "B5B6B7B8B9BAC2C3C4C5C6C7C8C9CAD2D3D4D5D6D7D8D9DAE2E3E4E5E6E7E8E9EAF2F3F4F5F6F7F8F9FA");

    static (int Code, int Length)[] Codes(byte[] counts, byte[] symbols)
    {
        var table = new (int, int)[256];
        int code = 0, at = 0;
        for (var length = 1; length <= 16; length++, code <<= 1)
            for (var i = 0; i < counts[length - 1]; i++)
                table[symbols[at++]] = (code++, length);
        return table;
    }

    static byte[] Quantizer(byte[] table, int quality)
    {
        var scale = quality < 50 ? 5000 / quality : 200 - 2 * quality;
        return [.. table.Select(v => (byte)Math.Clamp((v * scale + 50) / 100, 1, 255))];
    }

    public byte[] ToJpeg(int quality = 85)
    {
        var o = new MemoryStream();
        void Bytes(params byte[] b) => o.Write(b);
        void Marker(byte kind, int length) => Bytes(0xFF, kind, (byte)(length >> 8), (byte)length);
        var luma = Quantizer(LumaBase, quality);
        var chroma = Quantizer(ChromaBase, quality);
        Bytes(0xFF, 0xD8);
        Marker(0xE0, 16);
        Bytes([.. "JFIF\0"u8, 1, 1, 0, 0, 1, 0, 1, 0, 0]);
        foreach (var (id, table) in new[] { (0, luma), (1, chroma) })
        {
            Marker(0xDB, 67);
            Bytes((byte)id);
            foreach (var z in ZigZag)
                Bytes(table[z]);
        }

        Marker(0xC0, 17);
        Bytes(8, (byte)(Height >> 8), (byte)Height, (byte)(Width >> 8), (byte)Width, 3, 1, 0x11, 0, 2, 0x11, 1, 3, 0x11, 1);
        foreach (var (kind, counts, symbols) in new[]
                 { (0x00, DcLumaCounts, DcSymbols), (0x10, AcLumaCounts, AcLumaSymbols), (0x01, DcChromaCounts, DcSymbols), (0x11, AcChromaCounts, AcChromaSymbols) })
        {
            Marker(0xC4, 3 + 16 + symbols.Length);
            Bytes((byte)kind);
            o.Write(counts);
            o.Write(symbols);
        }

        Marker(0xDA, 12);
        Bytes(3, 1, 0x00, 2, 0x11, 3, 0x11, 0, 63, 0);

        var dc = new[] { Codes(DcLumaCounts, DcSymbols), Codes(DcChromaCounts, DcSymbols) };
        var ac = new[] { Codes(AcLumaCounts, AcLumaSymbols), Codes(AcChromaCounts, AcChromaSymbols) };
        int bits = 0, count = 0;
        void Put(int code, int length)
        {
            bits = bits << length | code & (1 << length) - 1;
            count += length;
            while (count >= 8)
            {
                var b = (byte)(bits >> (count - 8));
                o.WriteByte(b);
                if (b == 0xFF)
                    o.WriteByte(0);
                count -= 8;
            }

            bits &= (1 << count) - 1;
        }

        var cos = new float[64];
        for (var u = 0; u < 8; u++)
        for (var x = 0; x < 8; x++)
            cos[u * 8 + x] = (float)(Math.Cos((2 * x + 1) * u * Math.PI / 16) * (u == 0 ? Math.Sqrt(0.125) : 0.5));

        Span<float> block = stackalloc float[64], half = stackalloc float[64];
        Span<int> quantized = stackalloc int[64];
        var last = new int[3];
        for (var y0 = 0; y0 < Height; y0 += 8)
        for (var x0 = 0; x0 < Width; x0 += 8)
        for (var part = 0; part < 3; part++)
        {
            for (var y = 0; y < 8; y++)
            {
                var row = Math.Min(y0 + y, Height - 1) * Width;
                for (var x = 0; x < 8; x++)
                {
                    var at = (row + Math.Min(x0 + x, Width - 1)) * 3;
                    float r = Pixels[at], g = Pixels[at + 1], b = Pixels[at + 2];
                    block[y * 8 + x] = part switch
                    {
                        0 => 0.299f * r + 0.587f * g + 0.114f * b - 128,
                        1 => -0.1687f * r - 0.3313f * g + 0.5f * b,
                        _ => 0.5f * r - 0.4187f * g - 0.0813f * b,
                    };
                }
            }

            // the transform: rows, then columns
            for (var y = 0; y < 8; y++)
            for (var u = 0; u < 8; u++)
            {
                float sum = 0;
                for (var x = 0; x < 8; x++)
                    sum += block[y * 8 + x] * cos[u * 8 + x];
                half[y * 8 + u] = sum;
            }

            var table = part == 0 ? luma : chroma;
            for (var u = 0; u < 8; u++)
            for (var v = 0; v < 8; v++)
            {
                float sum = 0;
                for (var y = 0; y < 8; y++)
                    sum += half[y * 8 + u] * cos[v * 8 + y];
                quantized[v * 8 + u] = (int)MathF.Round(sum / table[v * 8 + u]);
            }

            var kind = part == 0 ? 0 : 1;
            var difference = quantized[0] - last[part];
            last[part] = quantized[0];
            var size = Size(difference);
            Put(dc[kind][size].Code, dc[kind][size].Length);
            if (size > 0)
                Put(difference < 0 ? difference - 1 : difference, size);
            var zeros = 0;
            for (var i = 1; i < 64; i++)
            {
                var value = quantized[ZigZag[i]];
                if (value == 0)
                {
                    zeros++;
                    continue;
                }

                for (; zeros > 15; zeros -= 16)
                    Put(ac[kind][0xF0].Code, ac[kind][0xF0].Length);
                size = Size(value);
                Put(ac[kind][zeros << 4 | size].Code, ac[kind][zeros << 4 | size].Length);
                Put(value < 0 ? value - 1 : value, size);
                zeros = 0;
            }

            if (zeros > 0)
                Put(ac[kind][0].Code, ac[kind][0].Length);
        }

        if (count > 0)
            Put((1 << 8 - count) - 1, 8 - count);
        Bytes(0xFF, 0xD9);
        return o.ToArray();

        static int Size(int v)
        {
            var n = 0;
            for (v = Math.Abs(v); v > 0; v >>= 1)
                n++;
            return n;
        }
    }
}
