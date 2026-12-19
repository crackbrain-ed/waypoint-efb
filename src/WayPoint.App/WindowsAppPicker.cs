using System.Diagnostics;
using WayPoint.Core.Apps;
using WayPoint.Core.Sim;

namespace WayPoint.App;

/// <summary>The Windows file window on the PC, for one program.</summary>
public sealed class WindowsAppPicker : IAppPicker
{
    private readonly Action<Action>? _post;

    public WindowsAppPicker(SimSourceKind kind, Action<Action>? post)
    {
        if (kind != SimSourceKind.Real) throw new InvalidOperationException("Only a real run may open the file window.");
        _post = post;
    }

    /// <summary>wayPoint's own window while it is on the screen, else the dialog could open behind it.</summary>
    public Func<IWin32Window?> Owner { get; set; } = () => null;

    public Task<string?> PickAsync()
    {
        if (_post is not { } post) throw new InvalidOperationException("There is no window to ask on.");
        var picked = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        post(() =>
        {
            try
            {
                using var dialog = new OpenFileDialog
                {
                    Title = "Add an app · wayPoint", Filter = "Programs (*.exe)|*.exe", Multiselect = false, CheckFileExists = true,
                    DereferenceLinks = true,
                };
                picked.TrySetResult((Owner() is { } owner ? dialog.ShowDialog(owner) : dialog.ShowDialog()) == DialogResult.OK
                    ? dialog.FileName : null);
            }
            catch (Exception e) { picked.TrySetException(e); }
        });
        return picked.Task;
    }

    public string? Description(string path)
    {
        try { return FileVersionInfo.GetVersionInfo(path).FileDescription; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
