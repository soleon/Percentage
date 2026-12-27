using System.Text.Json;

namespace Percentage.App.Services;

/// <summary>
///     Sets the Windows power mode that a battery level asks for, and puts the user's own one back afterwards.
/// </summary>
/// <param name="get">Returns the power mode on battery (true) or plugged in (false), or null without power modes.</param>
/// <param name="set">Sets it.</param>
internal sealed class LevelPowerMode(Func<bool, Guid?> get, Action<bool, Guid> set)
{
    private (Guid?, bool)? _last;

    /// <summary>Call this with every battery change, but not while Windows ignores power modes.</summary>
    /// <param name="wanted">The mode that the level asks for, or null when no level does.</param>
    /// <param name="isOnBattery">Which of the two power modes applies now.</param>
    /// <param name="saved">
    ///     What the last call returned. Saved in the settings, because the PC can shut down while a level applies.
    /// </param>
    public string Update(Guid? wanted, bool isOnBattery, string saved)
    {
        // Only once for each level, so that the user can still choose another mode while it applies.
        // shortcut: a battery that moves around the percentage of a level starts it again, and with it the mode. Add a
        // margin as in NotificationGate if users notice.
        if (_last == (wanted, isOnBattery))
        {
            return saved;
        }

        // Also when the change fails, or every battery change would report the same error.
        _last = (wanted, isOnBattery);
        if (Parse(saved) is { } change)
        {
            if (get(change.IsOnBattery) is not { } current)
            {
                // Another power plan hides the power modes. Try again until they are back.
                _last = null;
                return saved;
            }

            // Not if the user has chosen another mode in the meantime.
            if (current == change.LevelMode)
            {
                set(change.IsOnBattery, change.UserMode);
            }
        }

        if (wanted is not { } mode)
        {
            return string.Empty;
        }

        if (get(isOnBattery) is not { } userMode)
        {
            _last = null;
            return string.Empty;
        }

        if (userMode == mode)
        {
            return string.Empty;
        }

        set(isOnBattery, mode);
        return JsonSerializer.Serialize(new Change(isOnBattery, userMode, mode));
    }

    private static Change? Parse(string saved)
    {
        try
        {
            return saved.Length == 0 ? null : JsonSerializer.Deserialize<Change>(saved);
        }
        catch (JsonException)
        {
            // From a damaged settings file.
            return null;
        }
    }

    // The names are stored in the settings, so do not rename them.
    private sealed record Change(bool IsOnBattery, Guid UserMode, Guid LevelMode);
}
