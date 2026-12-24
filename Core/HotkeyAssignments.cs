namespace TrayFolder.Core;

/// <summary>Registers global hotkeys with Windows, each under an id the caller picks.</summary>
public interface IHotkeyRegistrar
{
    /// <summary>False when Windows refuses, which means another app already owns the combination.</summary>
    bool Register(uint id, HotkeyGesture gesture);

    void Unregister(uint id);
}

/// <summary>
/// Who has which global shortcut: the app-wide one, and one for each folder that wants its own. A
/// shortcut that is already taken is refused, and its owner keeps the one it had. The app holds one
/// for its whole life. UI thread only.
/// </summary>
public sealed class HotkeyAssignments : IHotkeyService
{
    private readonly FolderProfileStore _profiles;
    private readonly IHotkeyRegistrar _registrar;
    private readonly IErrorReporter _errors;
    private readonly Action<HotkeyGesture?> _saveGlobal;
    private readonly Dictionary<uint, HotkeyGesture> _registered = [];
    private HotkeyGesture? _global;
    private int _suspensions;

    public HotkeyAssignments(FolderProfileStore profiles, IHotkeyRegistrar registrar, HotkeyGesture? global,
        Action<HotkeyGesture?> saveGlobal, IErrorReporter errors)
    {
        _profiles = profiles;
        _registrar = registrar;
        _global = global;
        _saveGlobal = saveGlobal;
        _errors = errors;
        foreach (uint owner in Owners)
        {
            Register(owner, GestureOf(owner));
        }

        _profiles.Changed += (_, _) => ReleaseRemovedFolders();
    }

    private List<uint> Owners => [IHotkeyService.Global, .. _profiles.Profiles.Select(p => p.Id)];

    public HotkeyGesture? GestureOf(uint owner) =>
        owner == IHotkeyService.Global ? _global : HotkeyGesture.TryParse(_profiles.Find(owner)?.Hotkey);

    public HotkeyResult StatusOf(uint owner) =>
        GestureOf(owner) is null ? HotkeyResult.Disabled :
        _registered.ContainsKey(owner) ? HotkeyResult.Registered : HotkeyResult.InUse;

    public HotkeyChange Set(uint owner, HotkeyGesture? gesture)
    {
        if (gesture is { } wanted)
        {
            foreach (uint other in Owners)
            {
                if (other != owner && GestureOf(other) == wanted)
                {
                    return new HotkeyChange(HotkeyResult.Taken, other);
                }
            }
        }

        HotkeyGesture? previous = GestureOf(owner);
        Unregister(owner);
        if (gesture is not null && !Register(owner, gesture))
        {
            Register(owner, previous);
            return new HotkeyChange(HotkeyResult.InUse);
        }

        Save(owner, gesture);
        return new HotkeyChange(gesture is null ? HotkeyResult.Disabled : HotkeyResult.Registered);
    }

    public IDisposable Suspend()
    {
        if (_suspensions++ == 0)
        {
            foreach (uint owner in _registered.Keys)
            {
                _registrar.Unregister(owner);
            }
        }

        return new Suspension(this);
    }

    private void Resume()
    {
        if (--_suspensions > 0)
        {
            return;
        }

        foreach ((uint owner, HotkeyGesture gesture) in _registered.ToList())
        {
            if (!_registrar.Register(owner, gesture))
            {
                _registered.Remove(owner);
            }
        }
    }

    private bool Register(uint owner, HotkeyGesture? gesture)
    {
        if (gesture is not { IsValid: true } value || !_registrar.Register(owner, value))
        {
            return false;
        }

        _registered[owner] = value;
        return true;
    }

    private void Unregister(uint owner)
    {
        if (_registered.Remove(owner))
        {
            _registrar.Unregister(owner);
        }
    }

    private void ReleaseRemovedFolders()
    {
        foreach (uint owner in _registered.Keys.Except(Owners).ToList())
        {
            Unregister(owner);
        }
    }

    private void Save(uint owner, HotkeyGesture? gesture)
    {
        if (owner != IHotkeyService.Global)
        {
            _profiles.Find(owner)?.Hotkey = gesture?.ToString();
            return;
        }

        _global = gesture;
        try
        {
            _saveGlobal(gesture);
        }
        catch (Exception ex)
        {
            _errors.Report("Save global shortcut", ex);
        }
    }

    private sealed class Suspension(HotkeyAssignments owner) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (!_disposed)
            {
                _disposed = true;
                owner.Resume();
            }
        }
    }
}
