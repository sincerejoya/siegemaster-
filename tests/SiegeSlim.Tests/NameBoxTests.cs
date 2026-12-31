using SiegeSlim.Core;
using Xunit;

namespace SiegeSlim.Tests;

public class NameBoxTests
{
    const int Width = 1920, Height = 1080;

    /// <summary>Name boxes as Siege draws them: thin lines around each row. The selected row sticks out on both sides.</summary>
    static byte[] Board(double left, double right, int selected, ScoreboardPreset preset, bool badges = false)
    {
        var rgb = new byte[Width * Height * 3];
        Array.Fill(rgb, (byte)40);
        void Fill(double x0, double x1, double y0, double y1, byte value)
        {
            for (var y = (int)(y0 * Height); y < (int)(y1 * Height); y++)
            for (var x = (int)Math.Round(x0 * Width); x < (int)Math.Round(x1 * Width); x++)
            {
                var i = (y * Width + x) * 3;
                rgb[i] = rgb[i + 1] = rgb[i + 2] = value;
            }
        }
        const double pixel = 1.0 / Width;
        for (var slot = 0; slot < 10; slot++)
        {
            var grow = slot == selected ? 0.0047 : 0;
            var middle = preset.Centers[slot] - (slot == selected ? 0.11 * preset.Step : 0);
            double top = middle - 0.45 * preset.Step, bottom = middle + 0.45 * preset.Step;
            Fill(left - grow, left - grow + pixel, top, bottom, 110);
            Fill(right + grow, right + grow + pixel, top, bottom, 110);
            // The chat button beside the box has a line of its own.
            Fill(right + 0.0095, right + 0.0095 + pixel, top, bottom, 110);
            var name = left - grow + 0.0614;
            Fill(name, name + 0.05, middle - 0.2 * preset.Step, middle + 0.2 * preset.Step, 130);
            if (badges) Fill(right + grow - 0.018, right + grow - 0.005, middle - 0.3 * preset.Step, middle + 0.3 * preset.Step, 250);
        }
        return rgb;
    }

    [Theory]
    [InlineData(0.2707, 0.4843, -1)] // the usual place
    [InlineData(0.2562, 0.4833, 0)]  // a larger scoreboard with the top row selected
    [InlineData(0.2562, 0.4833, 6)]
    public void Name_boxes_are_found_where_the_screen_draws_them(double left, double right, int selected)
    {
        var preset = ScoreboardLayouts.FourThree;
        var found = ScoreboardLayouts.FindBoxes(preset, Board(left, right, selected, preset), Width, Height);
        Assert.NotNull(found.Boxes);
        for (var slot = 0; slot < 10; slot++)
        {
            var grow = slot == selected ? 0.0047 : 0;
            Assert.InRange(found.Boxes[slot].Left - (left - grow), -0.0015, 0.0015);
            Assert.InRange(found.Boxes[slot].Right - (right + grow), -0.0015, 0.0015);
            // Past the platform icon, before the first letter.
            Assert.InRange(found.NameLeft(slot) - (left - grow), 0.0540, 0.0610);
            Assert.InRange(found.Centers[slot] - preset.Centers[slot] + (slot == selected ? 0.11 * preset.Step : 0), -0.0005, 0.0005);
        }
        // The shared layout must not change for the next scan.
        Assert.Null(ScoreboardLayouts.FourThree.Boxes);
        Assert.Equal(0.3654, ScoreboardLayouts.FourThree.YourCenters[0]);
    }

    [Fact]
    public void Unclear_pictures_keep_the_usual_crop()
    {
        var preset = ScoreboardLayouts.ThreeTwo;
        Assert.Same(preset, ScoreboardLayouts.FindBoxes(preset, new byte[Width * Height * 3], Width, Height));
        Assert.Equal(ScoreboardLayouts.NameLeft, preset.NameLeft(0));
    }

    [Fact]
    public void A_bright_badge_is_cleared_and_the_gray_name_stays()
    {
        var preset = ScoreboardLayouts.FourThree;
        var rgb = Board(0.2562, 0.4833, 0, preset, badges: true);
        var found = ScoreboardLayouts.FindBoxes(preset, rgb, Width, Height);
        var clean = ScannedRanks.KeepNames(rgb, Width, Height, found);
        for (var slot = 0; slot < 10; slot++)
        {
            byte At(byte[] picture, double x) => picture[((int)(found.Centers[slot] * Height) * Width + (int)(x * Width)) * 3];
            Assert.Equal(250, At(rgb, found.EmblemCenter(slot)));
            Assert.Equal(40, At(clean, found.EmblemCenter(slot)));
            Assert.Equal(130, At(clean, found.Boxes![slot].Left + 0.08));
        }
    }

    [Fact]
    public void Kafe_is_known_when_only_its_second_word_was_read() =>
        Assert.Equal("Kafe Dostoyevsky", ScoreboardLayout.ParseHeader(["RANKED SOLO/DUO", "DOSTOYEVSKY"]).Map);
}