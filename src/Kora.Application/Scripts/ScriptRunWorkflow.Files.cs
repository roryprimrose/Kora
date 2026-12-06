using System.Text;

using Kora.Application.Interaction.FileAccess;
using Kora.Core.Authorization.FileAccess;
using Kora.Core.Scripts;
using Kora.Core.Auditing;

namespace Kora.Application.Scripts;

public sealed partial class ScriptRunWorkflow
{
    private sealed partial class Handler
    {
        private ScriptFileAccessRun? files;
        private Action<bool>? fileWait;

        public async Task BeginFileAccessAsync(CancellationToken cancellationToken, Action<bool>? waitingForAnswer = null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (files is not null || !run.Admitted() || owner.fileAccessService is null)
            { throw new InvalidOperationException("The contained script file broker is unavailable or retired."); }
            files = owner.fileAccessService.RegisterRun(run.Request,
                new FileAccessScriptIdentity("model.scripts", run.Identity.Id, run.Identity.ContentDigest),
                ScriptExecutionContainment.Contained);
            fileWait = waitingForAnswer;
            await EnsureCurrentAsync(files, cancellationToken).ConfigureAwait(false);
        }

        internal async Task ReleaseFilesAsync()
        {
            if (files is not { } registered) { return; }
            try { await owner.fileAccessService!.ReleaseRunAsync(registered, CancellationToken.None).ConfigureAwait(false); }
            finally { registered.Dispose(); }
        }

        public async Task<ScriptFileResult> RequestFileAsync(ScriptFileRequest request, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(request);
            request.Validate();
            var registered = files;
            if (registered is null) { return ScriptFileResult.Unavailable; }
            if (Volatile.Read(ref reviewed) != 1 || !run.Admitted() || !registered.IsCurrent())
            { return ScriptFileResult.Denied; }
            var access = request.Operation switch
            {
                ScriptFileOperation.Read or ScriptFileOperation.List or ScriptFileOperation.Exists or ScriptFileOperation.Copy => FileAccessKind.Read,
                ScriptFileOperation.Delete => FileAccessKind.Delete,
                _ => FileAccessKind.Write,
            };
            var source = await OpenAsync(registered, request.Path, request.TargetKind, access, cancellationToken, request.DetectKind).ConfigureAwait(false);
            if (source is null) { return ScriptFileResult.Denied; }
            request = request with { TargetKind = source.TargetKind };
            try
            {
                await EnsureCurrentAsync(registered, cancellationToken).ConfigureAwait(false);
                ScriptFileResult result;
                switch (request.Operation)
                {
                    case ScriptFileOperation.Read:
                        var bytes = await source.ReadAsync(ScriptFileRequest.MaximumContentBytes, cancellationToken).ConfigureAwait(false);
                        result = new(true, "", new UTF8Encoding(false, true).GetString(bytes));
                        break;
                    case ScriptFileOperation.Write:
                    case ScriptFileOperation.Append:
                    case ScriptFileOperation.Create:
                        if (request.Operation == ScriptFileOperation.Create && !source.WasCreated && !request.Force)
                        {
                            result = new(false, "The target already exists. Use -Force only if replacing it is intended.");
                            break;
                        }
                        if (request.TargetKind == FileAccessTargetKind.File)
                        { await source.WriteAsync(Encoding.UTF8.GetBytes(request.Content), request.Operation == ScriptFileOperation.Append, cancellationToken).ConfigureAwait(false); }
                        result = new(true, "");
                        break;
                    case ScriptFileOperation.List:
                        var entries = new List<ScriptFileResult.Entry>();
                        await ListAsync(registered, source, request, entries, new HashSet<FileAccessLocation>(), cancellationToken).ConfigureAwait(false);
                        result = new(true, "", Entries: entries);
                        break;
                    case ScriptFileOperation.Delete:
                        await DeleteAsync(registered, source, request.TargetKind, request.Recurse, new HashSet<FileAccessLocation>(), cancellationToken).ConfigureAwait(false);
                        result = new(true, "");
                        break;
                    case ScriptFileOperation.Copy:
                    case ScriptFileOperation.Move:
                        // Read before opening a write destination: an oversized or unreadable source creates nothing.
                        var content = request.Operation == ScriptFileOperation.Copy && request.TargetKind == FileAccessTargetKind.File
                            ? await source.ReadAsync(ScriptFileRequest.MaximumContentBytes, cancellationToken).ConfigureAwait(false) : null;
                        var destination = await OpenAsync(registered, request.Destination!, request.TargetKind, FileAccessKind.Write, cancellationToken).ConfigureAwait(false);
                        if (destination is null) { return ScriptFileResult.Denied; }
                        try
                        {
                            await EnsureCurrentAsync(registered, cancellationToken).ConfigureAwait(false);
                            if (request.Operation == ScriptFileOperation.Copy && request.TargetKind == FileAccessTargetKind.Folder
                                && !destination.WasCreated)
                            {
                                result = new(false, "The destination folder already exists. Choose a new exact destination.");
                                break;
                            }
                            if (content is not null) { await destination.WriteAsync(content, false, cancellationToken).ConfigureAwait(false); }
                            else if (request.Operation == ScriptFileOperation.Move)
                            { await source.MoveAsync(destination, request.Force, cancellationToken).ConfigureAwait(false); }
                        }
                        finally { destination.Dispose(); }
                        result = new(true, "");
                        break;
                    default:
                        // Validation's closed operation set leaves only Exists after the authorized open.
                        result = new(true, "", Exists: true);
                        break;
                }
                await EnsureCurrentAsync(registered, cancellationToken).ConfigureAwait(false);
                await owner.fileAccessService!.RecordOperationAsync(registered,
                    result.Completed ? SecurityAuditOutcome.Succeeded : SecurityAuditOutcome.Denied,
                    result.Completed ? "file-operation-completed" : "file-operation-not-applied", cancellationToken).ConfigureAwait(false);
                return result;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DecoderFallbackException)
            {
                await owner.fileAccessService!.RecordOperationAsync(registered, SecurityAuditOutcome.Failed,
                    "file-operation-failed", CancellationToken.None).ConfigureAwait(false);
                return new(false, "The file operation could not finish. Changes may already have occurred; inspect the target before running it again.");
            }
            catch (OperationCanceledException)
            {
                await owner.fileAccessService!.RecordOperationAsync(registered, SecurityAuditOutcome.Cancelled,
                    "file-operation-cancelled", CancellationToken.None).ConfigureAwait(false);
                throw;
            }
            finally { source.Dispose(); }
        }

        private async Task<IFileAccessHandle?> OpenAsync(ScriptFileAccessRun registered, string path, FileAccessTargetKind kind, FileAccessKind access, CancellationToken token,
            bool detectKind = false)
        {
            RequireCurrent(registered, token);
            var outcome = await owner.fileAccessService!.RequestAsync(registered, path, kind, access, token, fileWait).ConfigureAwait(false);
            if (detectKind && kind == FileAccessTargetKind.File && string.Equals(outcome.ReasonCode, "target-kind-mismatch", StringComparison.Ordinal))
            { outcome = await owner.fileAccessService.RequestAsync(registered, path, FileAccessTargetKind.Folder, access, token, fileWait).ConfigureAwait(false); }
            RequireCurrent(registered, token);
            return outcome.Handle;
        }

        private void RequireCurrent(ScriptFileAccessRun registered, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!run.Admitted() || !registered.IsCurrent())
            { throw new UnauthorizedAccessException("The script file run is no longer current."); }
        }

        private async Task EnsureCurrentAsync(ScriptFileAccessRun registered, CancellationToken token)
        {
            RequireCurrent(registered, token);
            if (!await owner.fileAccessService!.ValidateRunAsync(registered, token).ConfigureAwait(false))
            { throw new UnauthorizedAccessException("The script file session ended or resumed."); }
            RequireCurrent(registered, token);
        }

        private async Task ListAsync(ScriptFileAccessRun registered, IFileAccessHandle folder, ScriptFileRequest request, List<ScriptFileResult.Entry> output,
            HashSet<FileAccessLocation> visited, CancellationToken token)
        {
            if (!visited.Add(folder.FinalLocation) || visited.Count > 128)
            { throw new IOException("The recursive listing contains a cycle or exceeds the folder limit."); }
            foreach (var (name, directory) in await folder.ListAsync(token).ConfigureAwait(false))
            {
                RequireCurrent(registered, token);
                if (output.Count == 1024) { throw new IOException("The folder listing exceeds the script limit."); }
                var path = request.Path.TrimEnd('\\') + "\\" + name;
                var child = await OpenAsync(registered, path, directory ? FileAccessTargetKind.Folder : FileAccessTargetKind.File, FileAccessKind.Read, token).ConfigureAwait(false);
                if (child is null) { throw new UnauthorizedAccessException("A folder entry is not admitted."); }
                try
                {
                    if ((!request.OnlyFiles || !directory) && (!request.OnlyFolders || directory)
                        && (request.Filter is null || System.IO.Enumeration.FileSystemName.MatchesSimpleExpression(request.Filter, name)))
                    { output.Add(new(path, directory)); }
                    if (directory && request.Recurse)
                    { await ListAsync(registered, child, request with { Path = path }, output, visited, token).ConfigureAwait(false); }
                }
                finally { child.Dispose(); }
            }
        }

        private async Task DeleteAsync(ScriptFileAccessRun registered, IFileAccessHandle handle, FileAccessTargetKind kind, bool recurse,
            HashSet<FileAccessLocation> visited, CancellationToken token)
        {
            if (!visited.Add(handle.FinalLocation) || visited.Count > 128)
            { throw new IOException("The recursive deletion contains a cycle or exceeds the target limit."); }
            if (kind == FileAccessTargetKind.Folder && recurse)
            {
                var read = await OpenAsync(registered, handle.FinalLocation.Path.Value, kind, FileAccessKind.Read, token).ConfigureAwait(false);
                if (read is null) { throw new UnauthorizedAccessException("Listing the folder was not admitted."); }
                try
                {
                    foreach (var (name, directory) in await read.ListAsync(token).ConfigureAwait(false))
                    {
                        var childKind = directory ? FileAccessTargetKind.Folder : FileAccessTargetKind.File;
                        var child = await OpenAsync(registered, read.FinalLocation.Path.Value.TrimEnd('\\') + "\\" + name, childKind, FileAccessKind.Delete, token).ConfigureAwait(false);
                        if (child is null) { throw new UnauthorizedAccessException("Deleting a folder entry was not admitted."); }
                        try { await DeleteAsync(registered, child, childKind, true, visited, token).ConfigureAwait(false); }
                        finally { child.Dispose(); }
                    }
                }
                finally { read.Dispose(); }
            }
            await EnsureCurrentAsync(registered, token).ConfigureAwait(false);
            await handle.DeleteAsync(token).ConfigureAwait(false);
        }
    }
}
