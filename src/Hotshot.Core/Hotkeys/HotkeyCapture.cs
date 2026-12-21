namespace Hotshot.Core.Hotkeys;

public enum HotkeyCaptureResult { Ignored, Unsupported, Captured }

public sealed class HotkeyCapture
{
    private bool _snapshotDown;

    public HotkeyCaptureResult Capture(int key, bool keyUp, HotkeyModifiers modifiers, out Hotkey hotkey)
    {
        hotkey = default;
        key = KeyNames.Normalize(key);
        if (keyUp)
        {
            if (key != KeyNames.PrintScreen) return HotkeyCaptureResult.Ignored;
            if (_snapshotDown)
            {
                _snapshotDown = false;
                return HotkeyCaptureResult.Ignored;
            }
        }
        else if (key == KeyNames.PrintScreen)
        {
            _snapshotDown = true;
        }

        if (KeyNames.IsModifierKey(key)) return HotkeyCaptureResult.Ignored;
        if (!KeyNames.IsKnown(key)) return HotkeyCaptureResult.Unsupported;
        hotkey = new Hotkey(modifiers, key);
        return HotkeyCaptureResult.Captured;
    }
}
