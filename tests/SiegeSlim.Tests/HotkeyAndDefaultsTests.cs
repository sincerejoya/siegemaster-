using SiegeSlim.Core;
using Xunit;

namespace SiegeSlim.Tests;

public class HotkeyAndDefaultsTests
{
    const int Ctrl = 0x11, Alt = 0x12, Shift = 0x10, Win = 0x5B, LeftClick = 1, Mouse4 = 5;

    [Fact]
    public void Every_key_can_be_saved_and_read_back()
    {
        for (var key = 1; key < 0xFF; key++)
        {
            if (HotkeyChord.FromKeys([key]) is not { } chord) { Assert.Contains(key, new[] { 0xE5, 0xE7 }); continue; }
            Assert.True(HotkeyChord.TryParse(chord.Canonical, out var read), chord.Canonical);
            Assert.Equal(chord.Canonical, read.Canonical);
            Assert.Equal(chord.Mods, read.Mods);
            Assert.Equal(chord.Keys, read.Keys);
        }
    }

    [Theory]
    [InlineData("1")]
    [InlineData("Mouse 4")]
    [InlineData("Ctrl+Shift+Mouse 5")]
    [InlineData("Num plus")]
    [InlineData("F13")]
    [InlineData("Left")]
    [InlineData("Shift")]
    [InlineData("Ctrl+Alt")]
    [InlineData("A+S")]
    [InlineData("Win+;")]
    public void Combos_keep_their_name(string text)
    {
        Assert.True(HotkeyChord.TryParse(text, out var chord));
        Assert.Equal(text, chord.Canonical);
    }

    [Fact]
    public void Nonsense_is_not_a_hotkey()
    {
        Assert.False(HotkeyChord.TryParse("", out _));
        Assert.False(HotkeyChord.TryParse("Alt+banana", out _));
        Assert.False(HotkeyChord.TryParse("Key 999", out _));
    }

    static string? Press(params int[][] steps)
    {
        var capture = new HotkeyCapture();
        foreach (var step in steps) if (capture.Feed(step) is { } chord) return chord.Canonical;
        return null;
    }

    [Fact]
    public void A_new_hotkey_is_what_was_held_together()
    {
        // The click on the Change button is ignored, then the keys count once one is let go.
        Assert.Equal("Alt+X", Press([LeftClick], [], [Alt, 0xA4], [Alt, 0xA4, 'X'], [Alt, 0xA4]));
        Assert.Equal("7", Press([LeftClick], [], ['7'], []));
        Assert.Equal("Mouse 4", Press([], [Mouse4], []));
        Assert.Equal("Ctrl", Press([], [Ctrl, 0xA2], []));
        Assert.Equal("A+S", Press([], ['A'], ['A', 'S'], ['S']));
        Assert.Equal("Ctrl+Left click", Press([], [Ctrl], [Ctrl, LeftClick], [Ctrl]));
    }

    [Fact]
    public void A_plain_left_click_is_not_taken() => Assert.Null(Press([], [LeftClick], [], [LeftClick], []));

    sealed class Keys
    {
        readonly HotkeyMatcher _matcher = new();
        public readonly List<string> Log = [];

        public Keys(string main, string overlay, bool hold)
        {
            _matcher.MainPressed += () => Log.Add("main");
            _matcher.OverlayPressed += () => Log.Add("overlay");
            _matcher.OverlayHeld += down => Log.Add(down ? "show" : "hide");
            HotkeyChord.TryParse(main, out var first);
            HotkeyChord.TryParse(overlay, out var second);
            _matcher.Set(first, second, hold);
            Hold();
        }

        public Keys Hold(params int[] down) { _matcher.Tick(down.Contains); return this; }
        public Keys Choosing(params int[] down) { _matcher.Tick(down.Contains, paused: true); return this; }
    }

    [Fact]
    public void A_press_fires_once_and_only_with_its_own_modifiers()
    {
        var keys = new Keys("Alt+X", "F6", hold: false);
        keys.Hold(Alt).Hold(Alt, 'X').Hold(Alt, 'X').Hold().Hold('X').Hold().Hold(Alt, Ctrl, 'X').Hold();
        keys.Hold(0x75).Hold(0x75).Hold();
        Assert.Equal(["main", "overlay"], keys.Log);
    }

    [Fact]
    public void A_held_overlay_key_works_while_sprinting_or_crouching()
    {
        var keys = new Keys("Alt+X", "`", hold: true);
        keys.Hold(Shift).Hold(Shift, 0xC0).Hold(0xC0).Hold(Ctrl, 0xC0).Hold(Ctrl).Hold();
        Assert.Equal(["show", "hide"], keys.Log);
    }

    [Fact]
    public void The_longer_hotkey_wins_when_one_contains_the_other()
    {
        var press = new Keys("Alt+X", "X", hold: false);
        press.Hold(Alt).Hold(Alt, 'X').Hold('X').Hold().Hold('X').Hold();
        Assert.Equal(["main", "overlay"], press.Log);
        var hold = new Keys("Alt+X", "X", hold: true);
        hold.Hold(Alt).Hold(Alt, 'X').Hold(Alt).Hold().Hold('X').Hold();
        Assert.Equal(["main", "show", "hide"], hold.Log);
    }

    [Fact]
    public void Choosing_a_hotkey_does_not_also_press_it()
    {
        var keys = new Keys("F6", "F7", hold: false);
        keys.Choosing(0x75).Choosing().Choosing(0x76).Hold(0x76).Hold();
        Assert.Empty(keys.Log);
        keys.Hold(0x75);
        Assert.Equal(["main"], keys.Log);
    }

    [Fact]
    public void Extra_hotkeys_fire_once_and_give_way_to_longer_ones()
    {
        var matcher = new HotkeyMatcher();
        var log = new List<string>();
        matcher.MainPressed += () => log.Add("main");
        matcher.ExtraPressed += which => log.Add("extra " + which);
        HotkeyChord.TryParse("Alt+X", out var main);
        HotkeyChord.TryParse("F7", out var map);
        matcher.Set(main, null, false);
        matcher.SetExtras(map, null);
        void Hold(params int[] down) => matcher.Tick(down.Contains);
        Hold(); Hold(0x76); Hold(0x76); Hold(); Hold(Alt, 0x76); Hold(); Hold(Alt); Hold(Alt, 'X'); Hold(); Hold(0x76);
        Assert.Equal(["extra 0", "main", "extra 0"], log);
    }
    static LocalStore Store(out string folder)
    {
        folder = Directory.CreateTempSubdirectory("siege-look-").FullName;
        return new LocalStore(Path.Combine(folder, "siege.db"));
    }

    [Fact]
    public void A_first_install_starts_with_the_amber_look()
    {
        using (var store = Store(out var folder))
        {
            var fresh = AppPreferences.Load(store);
            Assert.Equal(("TacticalGlass", "amber", 38d, 50d, 100d), (fresh.UiDesign, fresh.Skin, fresh.SkinHue, fresh.SkinGlow, fresh.SkinOpacity));
            Assert.True(LiveLookup.AutoLoadAll(fresh.LiveLookupMode));
        }
    }

    [Fact]
    public void Saved_choices_are_kept_and_never_replaced_by_the_new_look()
    {
        using var store = Store(out _);
        new AppPreferences { Skin = "ice", SkinHue = 210, SkinGlow = 12, SkinOpacity = 100, MainHotkey = "Mouse 5", ScoreboardHold = false }.Save(store);
        var mine = AppPreferences.Load(store);
        Assert.Equal(("ice", 210d, 12d, 100d, "Mouse 5", false), (mine.Skin, mine.SkinHue, mine.SkinGlow, mine.SkinOpacity, mine.MainHotkey, mine.ScoreboardHold));
        // Saved by an old version that did not know every setting.
        store.Set("preferences", """{"MainHotkey":"Alt+X","LivePlatform":"xbl"}""");
        var old = AppPreferences.Load(store);
        Assert.Equal(("tactical", -1d, LiveLookup.Click), (old.Skin, old.SkinHue, old.LiveLookupMode));
    }
}