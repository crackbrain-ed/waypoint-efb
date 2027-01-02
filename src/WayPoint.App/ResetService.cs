using WayPoint.Core.Reset;

namespace WayPoint.App;

/// <summary>Where the pilot puts the copy made before a reset; null when the pilot closed the window.</summary>
public interface IResetCopyPlace
{
    Task<string?> PickAsync();
}

/// <summary>Settings › General › Reset wayPoint: the confirm sheet's lists, the copy, and the restart into the first run.</summary>
/// <param name="waits">Why it waits for a flight; null: it need not.</param>
public sealed class ResetService(IDataReset reset, IResetCopyPlace place, Func<string?> waits, Action restart, Action<string> log)
{
    public const string EraseWord = "erase";
    public const string FlightOpenReason = "Reset is off during a flight. Finish it, or end it on Fly, under More.";

    public sealed record View(bool Allowed, string? Reason, ResetOutline Settings, ResetOutline Everything, string EraseWord);

    public enum Result { Restarting, FlightOpen, WordMissing, CopyClosed, CopyFailed }

    private int _busy;

    public string Reason => waits() ?? FlightOpenReason;

    public View Now()
    {
        var why = waits();
        return new(why is null, why, reset.Outline(ResetKind.Settings), reset.Outline(ResetKind.Everything), EraseWord);
    }

    public async Task<(Result Result, string? Copy)> ResetAsync(ResetKind kind, string? word, bool copy)
    {
        if (waits() is not null) return (Result.FlightOpen, null);
        if (kind == ResetKind.Everything && !string.Equals(word?.Trim(), EraseWord, StringComparison.OrdinalIgnoreCase))
            return (Result.WordMissing, null);
        // One reset at a time: a second press while the copy is being picked does nothing.
        if (Interlocked.Exchange(ref _busy, 1) == 1) return (Result.Restarting, null);
        try
        {
            string? saved = null;
            if (copy)
            {
                if (await place.PickAsync() is not { } path) return (Result.CopyClosed, null);
                try { await Task.Run(() => reset.SaveCopy(path)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
                {
                    log($"Reset: the copy could not be saved ({e.GetType().Name}); nothing was reset.");
                    return (Result.CopyFailed, null);
                }
                saved = path;
                log("Reset: a copy of the data folder was saved.");
            }
            // Checked again: a flight may have started while the copy was being made.
            if (waits() is not null) return (Result.FlightOpen, null);
            reset.Ask(kind);
            log($"Reset: {kind} asked; wayPoint restarts into the first run.");
            restart();
            return (Result.Restarting, saved);
        }
        finally
        {
            Volatile.Write(ref _busy, 0);
        }
    }
}

/// <summary>The Windows save window, on wayPoint's UI thread.</summary>
public sealed class WindowsResetCopyPlace(Action<Action> post) : IResetCopyPlace
{
    public Func<IWin32Window?> Owner { get; set; } = () => null;

    public Task<string?> PickAsync()
    {
        var picked = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        post(() =>
        {
            try
            {
                using var dialog = new SaveFileDialog
                {
                    Title = "Save a copy first · wayPoint", Filter = "Zip (*.zip)|*.zip", DefaultExt = "zip", AddExtension = true,
                    FileName = $"wayPoint copy {DateTime.Now:yyyy-MM-dd HHmm}.zip", OverwritePrompt = true,
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                };
                picked.TrySetResult((Owner() is { } owner ? dialog.ShowDialog(owner) : dialog.ShowDialog()) == DialogResult.OK ? dialog.FileName : null);
            }
            catch (Exception e) { picked.TrySetException(e); }
        });
        return picked.Task;
    }
}

/// <summary>The example run and the tests: no window to ask in, so the copy goes beside the data folder.</summary>
public sealed class BesideResetCopyPlace(string dataFolder) : IResetCopyPlace
{
    public Task<string?> PickAsync() => Task.FromResult<string?>(
        Path.Combine(Path.GetDirectoryName(Path.GetFullPath(dataFolder).TrimEnd(Path.DirectorySeparatorChar))!, $"wayPoint copy {DateTime.UtcNow:yyyyMMddHHmmss}.zip"));
}
