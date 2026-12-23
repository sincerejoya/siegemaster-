#if WINDOWS
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage.Streams;

namespace SiegeSlim;

sealed class WinOcr : IScoreboardOcr
{
    public bool Available => true;

    public async Task<string> ReadAsync(byte[] png, CancellationToken ct)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages()
            ?? OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("en-US"));
        if (engine is null) return "";
        using var stream = new InMemoryRandomAccessStream();
        var writer = new DataWriter(stream.GetOutputStreamAt(0));
        writer.WriteBytes(png);
        await writer.StoreAsync();
        await writer.FlushAsync();
        writer.DetachStream();
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        var result = await engine.RecognizeAsync(bitmap);
        ct.ThrowIfCancellationRequested();
        var lines = result.Lines
            .Select(line => (
                Y: line.Words.Count == 0 ? 0 : line.Words.Min(word => word.BoundingRect.Y),
                Text: string.Join(" ", line.Words.OrderBy(word => word.BoundingRect.X).Select(word => word.Text))))
            .OrderBy(line => line.Y)
            .Select(line => line.Text);
        var text = string.Join('\n', lines);
        return string.IsNullOrWhiteSpace(text) ? result.Text ?? "" : text;
    }

    public async Task<IReadOnlyList<SiegeSlim.Core.OcrLine>> ReadLinesAsync(byte[] png, CancellationToken ct)
    {
        var engine = OcrEngine.TryCreateFromUserProfileLanguages()
            ?? OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("en-US"));
        if (engine is null) return [];
        using var stream = new InMemoryRandomAccessStream();
        var writer = new DataWriter(stream.GetOutputStreamAt(0));
        writer.WriteBytes(png);
        await writer.StoreAsync();
        await writer.FlushAsync();
        writer.DetachStream();
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        var width = Math.Max(1, decoder.PixelWidth);
        var height = Math.Max(1, decoder.PixelHeight);
        var bitmap = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);
        var result = await engine.RecognizeAsync(bitmap);
        ct.ThrowIfCancellationRequested();
        return result.Lines.Select(line =>
        {
            var words = line.Words.ToList();
            var left = words.Count == 0 ? 0 : words.Min(word => word.BoundingRect.X);
            var top = words.Count == 0 ? 0 : words.Min(word => word.BoundingRect.Y);
            var right = words.Count == 0 ? 0 : words.Max(word => word.BoundingRect.X + word.BoundingRect.Width);
            var bottom = words.Count == 0 ? 0 : words.Max(word => word.BoundingRect.Y + word.BoundingRect.Height);
            var text = string.Join(" ", words.OrderBy(word => word.BoundingRect.X).Select(word => word.Text));
            return new SiegeSlim.Core.OcrLine(
                text,
                left / width,
                top / height,
                Math.Max(0, right - left) / width,
                Math.Max(0, bottom - top) / height);
        }).ToList();
    }
}
#endif
