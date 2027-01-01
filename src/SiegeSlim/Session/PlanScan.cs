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
        var side = SideReader.Combine(SideReader.FromHeader(labels, round, preset.BoxScale), SideReader.FromIcon(rgb, width, height));
        // The Match ID ends at the right edge of the scoreboard. Ranked boards are wider than quick match ones,
        // and a larger scoreboard reaches further still.
        var right = 0.785 + Math.Max(0, preset.BoxScale - 1) * 0.64;
        // Teammates only meet when they read the same ID, so it is read at a few sizes and the readings vote.
        var reads = new List<string>();
        foreach (var size in new[] { 36, 28, 44 })
            reads.Add(await ocr.ReadAsync(PngRgb.CropSmooth(rgb, width, height, 0.58, preset.FooterTop, right, preset.FooterBottom, size / (0.0112 * height)), ct));
        reads.AddRange(lines.Where(line => Math.Abs(line.CenterY - preset.FooterCenter) < 0.03).Select(line => line.Text));
        return (side, MatchKey.Vote(reads));

        byte[] Crop(double left, double top, double right, double bottom)
        {
            var crop = PngRgb.CropUpscaleContrast(rgb, width, height, left, top, right, bottom);
            // The labels are a few pixels tall on a small screen, so enlarge once more.
            return height < 1000 ? PngRgb.CropUpscaleContrast(crop, 0, 0, 1, 1) : crop;
        }
    }
}
