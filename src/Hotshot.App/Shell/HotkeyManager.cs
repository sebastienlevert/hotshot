using System.Runtime.InteropServices;
using Hotshot.Core.Hotkeys;
using Hotshot.Core.Settings;
using Hotshot.Interop;

namespace Hotshot.Shell;

internal enum HotkeyState
{
    Unset,
    Registered,
    Conflict,
    Duplicate,
    Invalid,
    Paused,
    Reserved,
}

internal sealed record HotkeyStatus(HotkeyAction Action, Hotkey Hotkey, HotkeyState State, string Message);

/// <summary>Registers global hotkeys with RegisterHotKey on the hidden message window.</summary>
internal sealed class HotkeyManager : IDisposable
{
    private const int AliasOffset = 0x100;
    private const long DuplicateWindowMilliseconds = 250;
    private const string DefaultShortcutFeedback = "Print Screen is supported through Remote Desktop, including the screenshot key.";
    internal const string RemoteDesktopReservedMessage = "Reserved by Remote Desktop for full screen. Use Ctrl+PrtScn or Ctrl+Shift+PrtScn.";
    private readonly MessageWindow _window;
    private readonly Dictionary<int, HotkeyAction> _registered = [];
    private HotkeySettings _settings = new();
    private string? _bindingSignature;
    private int _suspendCount;
    private (HotkeyAction Action, int Id, long Timestamp)? _lastPress;

    public HotkeyManager(MessageWindow window, bool? isRemoteDesktop = null)
    {
        _window = window;
        IsRemoteDesktop = isRemoteDesktop ?? Win32.GetSystemMetrics(Win32.SM_REMOTESESSION) != 0;
        _window.HotkeyPressed += id =>
        {
            if (_registered.TryGetValue(id, out var action))
            {
                var now = Environment.TickCount64;
                if (_lastPress is { } previous && previous.Action == action && previous.Id != id &&
                    now - previous.Timestamp < DuplicateWindowMilliseconds)
                {
                    _lastPress = (action, id, now);
                    return;
                }
                _lastPress = (action, id, now);
                Pressed?.Invoke(action);
            }
        };
    }

    public event Action<HotkeyAction>? Pressed;
    public event Action? StatusChanged;

    public IReadOnlyDictionary<HotkeyAction, HotkeyStatus> Status { get; private set; } =
        new Dictionary<HotkeyAction, HotkeyStatus>();

    /// <summary>User-controlled "pause hotkeys" toggle from the tray menu.</summary>
    public bool IsPaused { get; private set; }

    public bool IsRemoteDesktop { get; }

    internal static int RegistrationId(HotkeyAction action, bool alias = false) =>
        (int)action + 1 + (alias ? AliasOffset : 0);

    internal static HotkeyStatus RegistrationStatus(HotkeyAction action, Hotkey hotkey, bool primary, bool alias, bool isRemoteDesktop)
    {
        if (primary || alias)
        {
            if (hotkey.IsRemoteDesktopReserved(isRemoteDesktop))
                return new(action, hotkey, HotkeyState.Reserved, RemoteDesktopReservedMessage);
            return new(action, hotkey, HotkeyState.Registered, primary ? "Active" : "Active (Remote Desktop shortcut)");
        }
        return new(action, hotkey, HotkeyState.Conflict, "In use by another app or by Windows");
    }

    internal static string ShortcutFeedback(Hotkey hotkey, bool isRemoteDesktop) =>
        hotkey.IsRemoteDesktopReserved(isRemoteDesktop) ? RemoteDesktopReservedMessage : DefaultShortcutFeedback;

    public void Apply(HotkeySettings settings)
    {
        var signature = string.Join('\0', Enum.GetValues<HotkeyAction>().Select(settings.Get));
        _settings = settings;
        if (_bindingSignature == signature) return;
        _bindingSignature = signature;
        Reregister();
    }

    public void SetPaused(bool paused)
    {
        IsPaused = paused;
        Reregister();
    }

    /// <summary>Temporarily releases all hotkeys (e.g. while the settings page records a new shortcut).</summary>
    public IDisposable Suspend()
    {
        _suspendCount++;
        Reregister();
        return new Releaser(this);
    }

    public void Dispose() => UnregisterAll();

    private void Reregister()
    {
        UnregisterAll();
        var status = new Dictionary<HotkeyAction, HotkeyStatus>();
        var seen = new Dictionary<Hotkey, HotkeyAction>();
        var active = !IsPaused && _suspendCount == 0;

        foreach (var action in Enum.GetValues<HotkeyAction>())
        {
            var text = _settings.Get(action);
            if (!Hotkey.TryParse(text, out var hotkey))
            {
                status[action] = new(action, default, HotkeyState.Invalid, $"\"{text}\" is not a valid shortcut");
                continue;
            }

            if (hotkey.IsEmpty)
            {
                status[action] = new(action, hotkey, HotkeyState.Unset, "Not set");
                continue;
            }

            if (seen.TryGetValue(hotkey, out var other))
            {
                status[action] = new(action, hotkey, HotkeyState.Duplicate, $"Already used by \"{other.DisplayName()}\"");
                continue;
            }

            seen[hotkey] = action;
            if (!active)
            {
                status[action] = new(action, hotkey, HotkeyState.Paused, IsPaused ? "Hotkeys are paused" : "Suspended");
                continue;
            }

            var id = RegistrationId(action);
            var primary = Register(id, action, hotkey, hotkey.Key);
            var alias = hotkey.Key == KeyNames.PrintScreen && Register(RegistrationId(action, alias: true), action, hotkey, KeyNames.RemotePrintScreen);
            status[action] = RegistrationStatus(action, hotkey, primary, alias, IsRemoteDesktop);
        }

        Status = status;
        StatusChanged?.Invoke();
    }

    private bool Register(int id, HotkeyAction action, Hotkey hotkey, int key)
    {
        if (Win32.RegisterHotKey(_window.Handle, id, (uint)hotkey.Modifiers | Win32.MOD_NOREPEAT, (uint)key))
        {
            _registered[id] = action;
            return true;
        }
        var error = Marshal.GetLastPInvokeError();
        Log.Warn($"RegisterHotKey({hotkey}, key 0x{key:X2}) failed with {error}");
        return false;
    }

    private void UnregisterAll()
    {
        foreach (var id in _registered.Keys)
        {
            Win32.UnregisterHotKey(_window.Handle, id);
        }

        _registered.Clear();
        _lastPress = null;
    }

    private sealed class Releaser(HotkeyManager owner) : IDisposable
    {
        private bool _done;

        public void Dispose()
        {
            if (_done)
            {
                return;
            }

            _done = true;
            owner._suspendCount = Math.Max(0, owner._suspendCount - 1);
            owner.Reregister();
        }
    }
}
