using System;
using System.Collections.Generic;

namespace DungeonMasterXIV.Windows;

/// <summary>Ignores presses for a moment after what a button acts on has changed, so a double click cannot act twice.</summary>
internal sealed class PressGuard<T>
{
    public static readonly TimeSpan Quiet = TimeSpan.FromMilliseconds(500);

    private T? _seen;

    private TimeSpan? _changedAt;

    /// <summary>Notes what the button acts on now. Call it before drawing the button.</summary>
    public void Watch(T state, TimeSpan now)
    {
        if (!EqualityComparer<T?>.Default.Equals(state, _seen))
        {
            _seen = state;
            _changedAt = now;
        }
    }

    /// <summary>Whether a press counts. One that does not is forgotten, and does not lengthen the wait.</summary>
    public bool Allows(TimeSpan now) => _changedAt is not { } changedAt || now - changedAt >= Quiet;
}
