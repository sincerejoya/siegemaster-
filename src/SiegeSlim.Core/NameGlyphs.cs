using System.Text;

namespace SiegeSlim.Core;

/// <summary>
/// Windows OCR cannot tell 1, I and l apart in Siege's narrow font, splits names with stray spaces and drops
/// a trailing dot or underscore. This checks the letter shapes in the row and corrects only those things.
/// </summary>
public static class NameGlyphs
{
    /// <summary>Kind is 'x' for a letter, '_' for an underscore run and '.' for a dot.</summary>
    readonly record struct Glyph(int Left, int Right, char Kind);

    public static string? Read(string? ocr, byte[] rgb, int width, int height, ScoreboardPreset preset, int slot) =>
        Read(ocr, rgb, width, height, preset, slot, out _);

    static string? Read(string? ocr, byte[] rgb, int width, int height, ScoreboardPreset preset, int slot, out bool fits)
    {
        fits = false;
        var plain = ScoreboardText.PlayerName(ocr);
        if (string.IsNullOrWhiteSpace(ocr)) return plain;
        var row = new Row(rgb, width, height, preset, slot);
        List<Glyph>? glyphs = null;
        string? body = null;
        // The first match wins: the whole row, then the row without an icon drawn in front of the name.
        foreach (var candidate in row.Names())
        {
            body = Joined(ocr, candidate.Count(glyph => glyph.Kind == 'x'));
            if (body is null) continue;
            glyphs = candidate;
            break;
        }
        if (glyphs is null || body is null) return plain;
        body = Letters(body);
        var name = new StringBuilder();
        var next = 0;
        foreach (var glyph in glyphs)
        {
            if (glyph.Kind == '_') name.Append('_', row.Underscores(glyph));
            else if (glyph.Kind == '.') name.Append('.');
            else
            {
                var c = body[next++];
                name.Append(c is '1' or 'I' or 'l' or 'i' or '|' ? row.Stroke(c, glyph, body) : c);
            }
        }
        var read = name.ToString();
        fits = ScoreboardText.IsName(read);
        return fits ? read : plain;
    }

    /// <summary>
    /// Pictures of one row for the text reader. Short names on their own are often skipped by it, so each picture
    /// repeats the name at a few sizes, without the icon, dots and underscores that throw it off.
    /// </summary>
    public static IReadOnlyList<byte[]> Sheets(byte[] rgb, int width, int height, ScoreboardPreset preset, int slot)
    {
        var row = new Row(rgb, width, height, preset, slot);
        var sheets = new List<byte[]>();
        foreach (var glyphs in row.Names().Take(3))
        {
            if (glyphs.All(glyph => glyph.Kind != 'x')) continue;
            sheets.Add(row.Sheet(glyphs, [2, 3, 4], dark: true));
            sheets.Add(row.Sheet(glyphs, [3, 2, 3], dark: false));
        }
        return sheets;
    }

    /// <summary>The reading most lines agree on. Readings that fit the drawn letters count for more.</summary>
    public static string? Vote(IEnumerable<string?> texts, byte[] rgb, int width, int height, ScoreboardPreset preset, int slot)
    {
        var votes = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var text in texts)
        foreach (var line in (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var name = Read(line, rgb, width, height, preset, slot, out var fits);
            if (name is not null) votes[name] = votes.GetValueOrDefault(name) + (fits ? 3 : 1);
        }
        return votes.Count == 0 ? null : votes.OrderByDescending(vote => vote.Value).First().Key;
    }

    static string Letters(string text) => new(text.Where(c => c is not ('_' or '.' or ' ')).ToArray());

    /// <summary>Usernames have no spaces, so pieces are joined when together they match the number of letters drawn.</summary>
    static string? Joined(string ocr, int letters)
    {
        foreach (var line in ocr.Split('\n'))
        {
            var pieces = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
            for (var skip = 0; skip < pieces.Length; skip++)
            {
                var joined = string.Concat(pieces.Skip(skip));
                if (Letters(joined).Length == letters && ScoreboardText.IsName(joined)) return joined;
            }
        }
        return null;
    }

    sealed class Row
    {
        readonly int[] _gray;
        readonly int _w, _h;
        readonly double _step, _cut, _middle;
        readonly int _line;
        readonly bool _blank;

        public Row(byte[] rgb, int width, int height, ScoreboardPreset preset, int slot)
        {
            _step = preset.Step * height;
            var center = preset.Centers[slot] * height;
            var x0 = Math.Clamp((int)(ScoreboardLayouts.NameLeft * width), 0, width - 1);
            var x1 = Math.Clamp((int)(ScoreboardLayouts.NameRight * width) - 3, x0 + 1, width);
            var y0 = Math.Clamp((int)(center - 0.38 * _step), 0, height - 1);
            var y1 = Math.Clamp((int)(center + 0.38 * _step), y0 + 1, height);
            _w = x1 - x0;
            _h = y1 - y0;
            _middle = center - y0;
            _gray = new int[_w * _h];
            for (var y = 0; y < _h; y++)
            for (var x = 0; x < _w; x++)
            {
                var i = ((y0 + y) * width + x0 + x) * 3;
                _gray[y * _w + x] = (rgb[i] * 3 + rgb[i + 1] * 6 + rgb[i + 2]) / 10;
            }
            int max = _gray.Max(), min = _gray.Min();
            _blank = max - min < 60;
            _cut = min + (max - min) * 0.5;
            // Most letters end on the same line. Finding it in the picture survives a scan that is a pixel or two off.
            var ends = new Dictionary<int, int>();
            for (var x = 0; x < _w && !_blank; x++)
            {
                var top = Top(x);
                var bottom = Bottom(x);
                if (top < 0 || bottom - top < 0.1 * _step || bottom < _middle || bottom > _middle + 0.25 * _step) continue;
                ends[bottom] = ends.GetValueOrDefault(bottom) + 1;
            }
            _line = ends.Count == 0 ? (int)(_middle + 0.16 * _step) : ends.OrderByDescending(end => end.Value).First().Key;
        }

        int Bottom(int x)
        {
            for (var y = _h - 1; y >= 0; y--) if (Ink(x, y)) return y;
            return -1;
        }

        public byte[] Sheet(IReadOnlyList<Glyph> glyphs, int[] zooms, bool dark)
        {
            const int pad = 14;
            int left = Math.Max(0, glyphs[0].Left - 1), right = Math.Min(_w - 1, glyphs[^1].Right + 1);
            var w = right - left + 1;
            var clean = new double[w * _h];
            int low = _gray.Min(), high = _gray.Max();
            for (var y = 0; y < _h; y++)
            for (var x = 0; x < w; x++)
                clean[y * w + x] = Math.Clamp((_gray[y * _w + left + x] - low) * 255.0 / Math.Max(1, high - low), 0, 255);
            foreach (var glyph in glyphs.Where(glyph => glyph.Kind != 'x'))
                for (var x = glyph.Left - left; x <= glyph.Right - left; x++)
                for (var y = 0; y < _h; y++)
                    clean[y * w + x] = 0;
            var wide = w * zooms.Max() + 2 * pad;
            var tall = zooms.Sum(zoom => _h * zoom + pad) + pad;
            var paper = (byte)(dark ? 255 : 0);
            var page = new byte[wide * tall * 3];
            Array.Fill(page, paper);
            var at = pad;
            foreach (var zoom in zooms)
            {
                for (var y = 0; y < _h * zoom; y++)
                for (var x = 0; x < w * zoom; x++)
                {
                    var fx = Math.Clamp((x + 0.5) / zoom - 0.5, 0, w - 1);
                    var fy = Math.Clamp((y + 0.5) / zoom - 0.5, 0, _h - 1);
                    int ix = (int)fx, iy = (int)fy, nx = Math.Min(w - 1, ix + 1), ny = Math.Min(_h - 1, iy + 1);
                    double ax = fx - ix, ay = fy - iy;
                    var v = (clean[iy * w + ix] * (1 - ax) + clean[iy * w + nx] * ax) * (1 - ay)
                        + (clean[ny * w + ix] * (1 - ax) + clean[ny * w + nx] * ax) * ay;
                    var o = ((at + y) * wide + pad + x) * 3;
                    page[o] = page[o + 1] = page[o + 2] = (byte)(dark ? 255 - v : v);
                }
                at += _h * zoom + pad;
            }
            return PngRgb.Write(page, wide, tall);
        }

        bool Ink(int x, int y) => _gray[y * _w + x] > _cut;

        /// <summary>The shapes in the row, then the same without what stands before each wide gap.</summary>
        public IEnumerable<List<Glyph>> Names()
        {
            if (_blank) yield break;
            var glyphs = Shapes();
            yield return glyphs;
            for (var i = 1; i < glyphs.Count; i++)
                if (glyphs[i].Left - glyphs[i - 1].Right > 0.1 * _step && glyphs[i].Kind == 'x')
                    yield return glyphs[i..];
        }

        List<Glyph> Shapes()
        {
            var glyphs = new List<Glyph>();
            for (var x = 0; x < _w; x++)
            {
                var under = Under(x);
                if (under is null) continue;
                var from = x;
                while (x + 1 < _w && Under(x + 1) == under) x++;
                // The tail of a j or a comma also dips below the line, but only an underscore is wide.
                var wide = x - from + 1 >= 0.12 * _step;
                if (under.Value && !wide)
                {
                    while (x + 1 < _w && Under(x + 1) == false) x++;
                    if (glyphs.Count > 0 && glyphs[^1].Right == from - 1)
                    {
                        glyphs[^1] = glyphs[^1] with { Right = x };
                        continue;
                    }
                    glyphs.Add(new Glyph(from, x, 'x'));
                    continue;
                }
                var small = Enumerable.Range(from, x - from + 1).All(column => Top(column) > _line - 0.13 * _step);
                glyphs.Add(new Glyph(from, x, under.Value ? '_' : small ? '.' : 'x'));
            }
            // Noise can split an underscore, leaving a speck between two halves.
            for (var i = glyphs.Count - 1; i > 0; i--)
            {
                if (glyphs[i].Left - glyphs[i - 1].Right > 2) continue;
                if ((glyphs[i].Kind, glyphs[i - 1].Kind) is not (('_', '_') or ('_', '.') or ('.', '_'))) continue;
                glyphs[i - 1] = new Glyph(glyphs[i - 1].Left, glyphs[i].Right, '_');
                glyphs.RemoveAt(i);
            }
            return glyphs;
        }

        int Top(int x)
        {
            for (var y = 0; y < _h; y++) if (Ink(x, y)) return y;
            return -1;
        }

        /// <summary>Null for an empty column, true when it only holds ink below the line the letters stand on.</summary>
        bool? Under(int x)
        {
            var top = Top(x);
            return top < 0 ? null : top > _line;
        }

        public int Underscores(Glyph glyph) => Math.Clamp((int)Math.Round((glyph.Right - glyph.Left + 1) / (0.2 * _step)), 1, 6);

        public char Stroke(char read, Glyph glyph, string name)
        {
            var columns = Enumerable.Range(glyph.Left, glyph.Right - glyph.Left + 1).ToArray();
            var rows = Enumerable.Range(0, _h).Where(y => columns.Any(x => Ink(x, y))).ToList();
            var tall = rows[^1] - rows[0] + 1;
            if (tall < 0.25 * _step || columns.Length > 0.3 * _step) return read;
            if (rows.Count < tall) return 'i';
            // Only the 1 has a flag sticking out to the left near the top.
            int LeftEdge(int y) => columns.First(x => Ink(x, y));
            var stem = rows.Skip(tall / 2).Take(Math.Max(1, tall / 3)).Select(LeftEdge).Order().ToList();
            if (stem[stem.Count / 2] - rows.Take(tall / 2).Min(LeftEdge) >= 0.035 * _step) return '1';
            return read is 'I' or 'l' ? read : name.Any(char.IsLower) ? 'l' : 'I';
        }
    }
}
