using SiegeSlim.Core;

namespace SiegeSlim;

/// <summary>Reads the side and the Match ID off a scoreboard that was already captured.</summary>
public static class PlanScan
{
    public static async Task<(SideScan Side, string? MatchId)> ReadAsync(IScoreboardOcr ocr, byte[] rgb, int width, int height, ScoreboardPreset preset, IReadOnlyList<OcrLine> lines, CancellationToken ct)
    {
        var band = SideReader.LabelBand(preset);
        var labels = (await ocr.ReadLinesAsync(Crop(band.Left, band.Top, band.Right, band.Bottom), ct))
            .Select(line => new OcrLine(line.Text, band.Left + line.X * (band.Right - band.Left), band.Top, line.Width * (band.Right - band.Left), 0)).ToList();
        var round = SideReader.RoundNumber(lines) ?? SideReader.HighlightedRound(rgb, width, height, preset, labels);
        var side = SideReader.Combine(SideReader.FromHeader(labels, round), SideReader.FromIcon(rgb, width, height));
        // A larger scoreboard also reaches further right, and the Match ID ends at its right edge.
        var right = 0.76 + Math.Max(0, preset.BoxScale - 1) * 0.64;
        var footer = await ocr.ReadAsync(Crop(0.52, preset.FooterTop, right, preset.FooterBottom), ct);
        return (side, MatchKey.Fold(footer.Replace('\n', ' ')));

        byte[] Crop(double left, double top, double right, double bottom)
        {
            var crop = PngRgb.CropUpscaleContrast(rgb, width, height, left, top, right, bottom);
            // The labels are a few pixels tall on a small screen, so enlarge once more.
            return height < 1000 ? PngRgb.CropUpscaleContrast(crop, 0, 0, 1, 1) : crop;
        }
    }
}
