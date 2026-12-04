namespace SnapDeck;

public sealed record SavedWindow(
    string ProcessName, string ClassName, string Title, long Handle, WindowPosition Position);

/// <summary>A named window arrangement. The frontmost window comes first.</summary>
public sealed record Workspace(string Name, List<SavedWindow> Windows);

/// <param name="Front">The restored window that ended up in front, or 0 if none is showing.</param>
public sealed record RestoreResult(int Restored, List<SavedWindow> NotOpen, List<SavedWindow> Failed, nint Front)
{
    public bool IsComplete => NotOpen.Count == 0 && Failed.Count == 0;
}

/// <summary>Captures window arrangements and puts them back.</summary>
public static class WorkspaceService
{
    // Every Store app's window belongs to this one process, so it doesn't say which app it is.
    private const string StoreAppHost = "ApplicationFrameHost";

    public static Workspace Capture(string name) => new(name, WindowService.GetOpenWindowsTopFirst()
        .Select(w => new SavedWindow(w.ProcessName, w.ClassName, w.Title, w.Handle, WindowService.GetPosition(w.Handle)))
        .ToList());

    /// <summary>Moves windows that are open now. It doesn't start apps, and leaves other windows alone.</summary>
    public static RestoreResult Restore(Workspace workspace)
    {
        var matches = Match(workspace.Windows, WindowService.GetOpenWindowsTopFirst());
        var restored = 0;
        var notOpen = new List<SavedWindow>();
        var failed = new List<SavedWindow>();
        nint front = 0;

        // Each window is placed in front of the last, so work from back to front.
        foreach (var saved in Enumerable.Reverse(workspace.Windows))
        {
            if (!matches.TryGetValue(saved, out var window))
                notOpen.Add(saved);
            else if (WindowService.SetPosition(window.Handle, saved.Position))
            {
                restored++;
                if (saved.Position.State != PlacementState.Minimized)
                    front = window.Handle;
            }
            else
                failed.Add(saved);
        }
        return new RestoreResult(restored, notOpen, failed, front);
    }

    /// <summary>
    /// Pairs saved windows with open ones, using each open window once. Certain matches are made
    /// first, so a loose match can't take a window that belongs to another entry.
    /// </summary>
    public static Dictionary<SavedWindow, WindowInfo> Match(
        IEnumerable<SavedWindow> saved, IEnumerable<WindowInfo> open)
    {
        Func<SavedWindow, WindowInfo, bool>[] rules =
        [
            (s, w) => s.Handle == w.Handle, // Still the same window, even if its title changed.
            (s, w) => s.Title == w.Title,
            // Otherwise any window of the same app, preferably the same kind. The class name can't be
            // required, because WPF and Windows Forms apps get a new one each time they start.
            (s, w) => s.ProcessName != StoreAppHost && s.ClassName == w.ClassName,
            (s, _) => s.ProcessName != StoreAppHost,
        ];

        var matches = new Dictionary<SavedWindow, WindowInfo>(ReferenceEqualityComparer.Instance);
        var waiting = saved.ToList();
        var available = open.ToList();

        foreach (var rule in rules)
        {
            foreach (var entry in waiting.ToList())
            {
                var window = available.FirstOrDefault(w => w.ProcessName == entry.ProcessName && rule(entry, w));
                if (window is null)
                    continue;

                matches.Add(entry, window);
                available.Remove(window);
                waiting.RemoveAll(s => ReferenceEquals(s, entry));
            }
        }
        return matches;
    }
}
