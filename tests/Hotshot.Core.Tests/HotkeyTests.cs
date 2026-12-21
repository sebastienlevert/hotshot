using Hotshot.Core.Hotkeys;

namespace Hotshot.Core.Tests;

public sealed class HotkeyTests
{
    [Theory]
    [InlineData("PrintScreen", HotkeyModifiers.None, 0x2C)]
    [InlineData("Ctrl+PrintScreen", HotkeyModifiers.Ctrl, 0x2C)]
    [InlineData("ctrl + shift + prtscn", HotkeyModifiers.Ctrl | HotkeyModifiers.Shift, 0x2C)]
    [InlineData("Win+Alt+F12", HotkeyModifiers.Win | HotkeyModifiers.Alt, 0x7B)]
    [InlineData("Ctrl+Shift+2", HotkeyModifiers.Ctrl | HotkeyModifiers.Shift, 0x32)]
    [InlineData("Control+0x2C", HotkeyModifiers.Ctrl, 0x2C)]
    public void ParseValid(string text, HotkeyModifiers modifiers, int key)
    {
        Assert.True(Hotkey.TryParse(text, out var hotkey));
        Assert.Equal(new Hotkey(modifiers, key), hotkey);
    }

    [Theory]
    [InlineData("Ctrl")]
    [InlineData("Ctrl+A+B")]
    [InlineData("Ctrl+Banana")]
    [InlineData("Ctrl+0x40")]
    [InlineData("Ctrl+0x040")]
    [InlineData("Ctrl+0xA0")]
    [InlineData("Ctrl+0xE7")]
    [InlineData("Ctrl+0xFF")]
    public void ParseInvalid(string text)
    {
        Assert.False(Hotkey.TryParse(text, out _));
    }

    [Fact]
    public void EmptyIsValidAndEmpty()
    {
        Assert.True(Hotkey.TryParse("", out var hotkey));
        Assert.True(hotkey.IsEmpty);
        Assert.Equal("Not set", hotkey.ToDisplayString());
    }

    [Fact]
    public void ToStringRoundTripsInCanonicalOrder()
    {
        var hotkey = Hotkey.Parse("shift+win+ctrl+alt+s");
        Assert.Equal("Ctrl+Alt+Shift+Win+S", hotkey.ToString());
        Assert.Equal(hotkey, Hotkey.Parse(hotkey.ToString()));
        Assert.Equal("Ctrl + Alt + Shift + Win + S", hotkey.ToDisplayString());
    }

    [Fact]
    public void DisplayStringUsesFriendlyLabels()
    {
        Assert.Equal("Ctrl + Shift + PrtScn", Hotkey.Parse("Ctrl+Shift+PrintScreen").ToDisplayString());
    }

    [Fact]
    public void UndefinedVirtualKeyIsNotARecognizedKeyboardKey()
    {
        Assert.False(KeyNames.IsKnown(0x40));
        Assert.False(KeyNames.TryGetKey("0x40", out _));
        Assert.True(KeyNames.IsKnown(KeyNames.PrintScreen));
        Assert.True(KeyNames.TryGetKey("0x2C", out var printScreen));
        Assert.Equal(KeyNames.PrintScreen, printScreen);
        Assert.True(KeyNames.TryGetKey("0xAD", out var mute));
        Assert.Equal(0xAD, mute);
    }

    [Fact]
    public void PrintScreenCanArriveOnlyOnKeyUpAndDoesNotRepeatAfterKeyDown()
    {
        var capture = new HotkeyCapture();
        Assert.Equal(HotkeyCaptureResult.Captured, capture.Capture(KeyNames.PrintScreen, true, HotkeyModifiers.Ctrl, out var key));
        Assert.Equal(Hotkey.Parse("Ctrl+PrintScreen"), key);
        Assert.Equal(HotkeyCaptureResult.Captured, capture.Capture(KeyNames.PrintScreen, false, HotkeyModifiers.Ctrl, out key));
        Assert.Equal(Hotkey.Parse("Ctrl+PrintScreen"), key);
        Assert.Equal(HotkeyCaptureResult.Ignored, capture.Capture(KeyNames.PrintScreen, true, HotkeyModifiers.None, out _));
        Assert.Equal(HotkeyCaptureResult.Captured, capture.Capture(KeyNames.PrintScreen, true, HotkeyModifiers.None, out key));
        Assert.Equal(Hotkey.Parse("PrintScreen"), key);
    }

    [Fact]
    public void UnsupportedInputAndModifiersDoNotProduceAHotkey()
    {
        var capture = new HotkeyCapture();
        Assert.Equal(HotkeyCaptureResult.Unsupported, capture.Capture(0x40, false, HotkeyModifiers.Ctrl, out var key));
        Assert.True(key.IsEmpty);
        Assert.Equal(HotkeyCaptureResult.Ignored, capture.Capture(0xA0, false, HotkeyModifiers.None, out _));
        Assert.Equal(HotkeyCaptureResult.Ignored, capture.Capture(0x78, true, HotkeyModifiers.None, out _));
        Assert.Equal(HotkeyCaptureResult.Captured, capture.Capture(0x78, false, HotkeyModifiers.Ctrl | HotkeyModifiers.Shift, out key));
        Assert.Equal(Hotkey.Parse("Ctrl+Shift+F9"), key);
    }
}
