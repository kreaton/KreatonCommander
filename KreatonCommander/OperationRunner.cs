using System.Windows;
using KreatonCommander.Dialogs;
using KreatonCommander.Services;

namespace KreatonCommander;

internal enum WorkResult { Done, Cancelled, Failed }

/// <summary>
/// Runs everything that takes time (copy, delete, compare, pack...) in the background with a progress window, and shows
/// the problems at the end. The main window is locked meanwhile, and must not close or restart: see <see cref="WarnIfWorking"/>.
/// </summary>
internal sealed class OperationRunner(Window owner)
{
    /// <summary>True while a file operation runs.</summary>
    public bool Busy => _work.Count > 0;

    private static bool AskPermanentCloudDelete(Window owner, IReadOnlyList<string> paths)
    {
        const int shown = 10;
        var lines = paths.Take(shown).Select(p => "    " + Path.GetFileName(p)).ToList();
        if (paths.Count > shown) lines.Add($"    ... and {paths.Count - shown} more");
        string what = paths.Count == 1 ? "This cloud file or folder" : $"These {paths.Count} cloud files and folders";
        var msg = $"{what} can't go to the Recycle Bin: the cloud service doesn't allow it, " +
                  "or the file is only online (not downloaded).\n\n" +
                  $"{string.Join("\n", lines)}\n\n" +
                  "Delete permanently? This also removes them from the cloud. " +
                  "The cloud service may keep them for a while under Recently deleted on its web site.";
        return MessageBox.Show(owner, msg, "Delete cloud files", MessageBoxButton.YesNo, MessageBoxImage.Warning)
               == MessageBoxResult.Yes;
    }

    /// <summary>The progress windows of the file operations running now (Find Files can start one beside another).</summary>
    private readonly List<ProgressDialog> _work = [];

    private void BeginWork(ProgressDialog progress)
    {
        _work.Add(progress);
        owner.IsEnabled = false;
        progress.Show();
    }

    private void EndWork(ProgressDialog progress)
    {
        _work.Remove(progress);
        progress.Finish();
        owner.IsEnabled = _work.Count == 0;
        owner.Activate();
    }

    /// <summary>
    /// Runs a file operation in the background with a progress window. The main window is locked meanwhile and can't be
    /// closed. An error that stops the operation is shown here; <paramref name="failed"/> goes before it.
    /// </summary>
    public async Task<WorkResult> RunAsync(string title, Action<ProgressDialog, IProgress<OpProgress>> work, string failed = "")
    {
        var dlg = new ProgressDialog(title) { Owner = owner };
        IProgress<OpProgress> progress = new Progress<OpProgress>(dlg.Report);   // made here, so reports come back to this thread
        BeginWork(dlg);
        string error;
        try
        {
            await Task.Run(() => work(dlg, progress));
            return WorkResult.Done;
        }
        catch (OperationCanceledException) { return WorkResult.Cancelled; }
        catch (Exception ex)
        {
            Log.Error($"{title} failed", ex);
            error = ex.Message;
        }
        finally { EndWork(dlg); }
        Warn(failed + error);
        return WorkResult.Failed;
    }

    /// <summary>True, with a message, while a file operation runs: closing or restarting now would cut it off halfway.</summary>
    public bool WarnIfWorking(string action)
    {
        if (_work.Count == 0) return false;
        Warn($"Kreaton Commander can't {action} now: \"{_work[^1].Title}\" is still running.\n\n" +
             "Wait until it is done, or press Cancel in its window first.");
        if (_work.Count > 0) _work[^1].Activate();
        return true;
    }

    /// <summary>Copy, move, delete, extract or synchronize: with the questions they may ask, and their problems listed at the end.</summary>
    public async Task RunFilesAsync(string title, Action<FileOperations, CancellationToken> work)
    {
        List<string> errors = [];
        var result = await RunAsync(title, (dlg, progress) =>
        {
            var op = new FileOperations(progress, (src, dst) => owner.Dispatcher.Invoke(() => OverwriteDialog.Ask(dlg, src, dst)))
            {
                ConfirmPermanentCloudDelete = paths => owner.Dispatcher.Invoke(() => AskPermanentCloudDelete(dlg, paths)),
                AskLocked = (path, message) => owner.Dispatcher.Invoke(() => LockedDialog.Ask(dlg, path, message)),
            };
            errors = op.Errors;
            work(op, dlg.Token);
        });

        if (errors.Count > 0)
        {
            Log.Error($"{title}: {errors.Count} problem(s)\n    " + string.Join("\n    ", errors.Take(200)));
            var shown = string.Join("\n", errors.Take(15));
            if (errors.Count > 15) shown += $"\n... and {errors.Count - 15} more";
            Warn($"{title} {(result == WorkResult.Done ? "finished" : "stopped")} with {errors.Count} problem(s):\n\n{shown}");
        }
        else if (result == WorkResult.Cancelled)
        {
            Warn($"{title} was cancelled. What was done before that is kept.");
        }
    }

    private void Warn(string message) =>
        MessageBox.Show(owner, message, "Kreaton Commander", MessageBoxButton.OK, MessageBoxImage.Warning);
}
