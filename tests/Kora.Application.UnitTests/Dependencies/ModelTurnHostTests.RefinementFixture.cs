using System.Text.Json;

using AwesomeAssertions;

using Kora.Application.Definitions;
using Kora.Application.Dependencies;
using Kora.Application.Hosting;
using Kora.Core.Artifacts;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;
using Kora.Core.Diagnostics;
using Kora.Core.Hosting;
using Kora.Core.Storage;

using Microsoft.Extensions.Logging.Abstractions;

namespace Kora.Application.UnitTests.Dependencies;

public sealed partial class ModelTurnHostTests
{
    // The item's Customizations switch, as the catalogue masks it: off stops new and captured use; on makes it usable again.
    private static void SwitchUse(ArtifactCatalogue catalogue, OwnedInstructionSnapshot snapshot, bool enabled) =>
        catalogue.Update(items => items.Select(item => item.Kind == snapshot.Document.Definition.Kind
            && string.Equals(item.OwnedInstructionName, snapshot.Name, StringComparison.Ordinal)
                ? item with { IsUseEnabled = enabled } : item).ToArray());

    private sealed class RefinementFixture : IAsyncDisposable
    {
        internal Fixture Model { get; }
        internal RefinementStore Store { get; } = new();
        internal InstructionControlAdmission Admission { get; }
        internal InstructionRevisionCatalogue Revisions { get; } = new(new Kora.Application.UnitTests.Configuration.LocalSharedSkillPreferencesTests.Store());
        internal ArtifactCatalogue Catalogue { get; }
        internal OwnedInstructionEditorActions Actions { get; }
        internal LocalContextTurnWorkflow Runner { get; }
        internal bool Open = true;
        internal bool Eligible() => Open;
        internal RefinementFixture(RequestOrigin origin = RequestOrigin.LocalUi, bool legacy = false)
        {
            Model = new(origin);
            if (legacy) { Store.Current = Store.Current! with { Document = ArtifactFileDocument.Parse(ArtifactFileDocument.Encode(
                Store.Current.Document.Text.Replace("kora-format: 1\r\n", "", StringComparison.Ordinal), true), ArtifactKind.Instruction, "kora-profile", "example") }; }
            Catalogue = new(Revisions.Reconcile([Store.Current!.Document.Definition with { OwnedInstructionRevision = Store.Current.Revision }]));
            Admission = new(Model, Model, new(Model));
            Actions = new(Store, Admission, Revisions, Catalogue, Model, new(new()));
            Runner = new(Model, new RefinementContextTasks(Model),
                new SessionWorkspaceService(Model, new(Model), Model, NullLogger<SessionWorkspaceService>.Instance),
                new(Model), Model, Model.PolicyHost, Model.PolicyHost, new RefinementContextAudit(Model), NullLogger<LocalContextTurnWorkflow>.Instance);
        }
        internal void Answer(string body) =>
            Model.Adapter.Reply = new(ModelTurnOutcome.Succeeded, ModelProviderSelection.OllamaCandidate,
                new(JsonSerializer.Serialize(new { body }), null));
        public async ValueTask DisposeAsync()
        {
            await Admission.DisposeAsync();
            await Runner.DisposeAsync();
            Catalogue.Dispose();
            Model.Dispose();
        }

        private sealed class RefinementContextTasks(Fixture model) : ILocalContextTaskStore
        {
            public ValueTask<HostTaskRecord> AdmitLocalContextDispatchAsync(HostRequest request, HostRevision generation, Func<bool> eligible, CancellationToken token)
            {
                token.ThrowIfCancellationRequested();
                if (!eligible()) { throw new InvalidOperationException("Context source retired"); }
                var dispatch = model.Task!.Task.Next(HostTaskState.DispatchRecorded);
                model.Task = model.Task with { Task = dispatch, Generation = generation, CurrentSource = true };
                return ValueTask.FromResult(dispatch);
            }
        }

        private sealed class RefinementContextAudit(Fixture model) : ISecurityAuditLog
        {
            public void Write(SecurityAuditEvent auditEvent)
            {
                HostActivity.RequireCurrent().Request.Origin.Should().BeOneOf(RequestOrigin.LocalUi, RequestOrigin.ActivatedVoice);
                model.Audits.Add(auditEvent);
            }
        }
    }

    private sealed class RefinementStore : IOwnedInstructionStore
    {
        internal OwnedInstructionSnapshot? Current = new("example", new string('a', 48), new string('b', 48),
            ArtifactFileDocument.Parse(ArtifactFileDocument.Encode("---\r\nkora-format: 1\r\nname: 'example'\r\ndescription: Exact host metadata\r\n---\r\n  OLD_BODY e\u0301\U0001f642\r\n", true),
                ArtifactKind.Instruction, "kora-profile", "example"));
        internal int Writes;
        internal OwnedInstructionSnapshot Changed() => Current! with { FileIdentity = Guid.NewGuid().ToString("N") };
        public Task<IReadOnlyList<string>> List(CancellationToken token) => Task.FromResult<IReadOnlyList<string>>(["example"]);
        public Task<OwnedInstructionSnapshot?> Read(string name, CancellationToken token) => Task.FromResult(Current);
        public Task<InstructionWriteResult> Write(string name, OwnedInstructionSnapshot? expected, ArtifactFileDocument? replacement,
            Func<bool> eligible, Func<Func<InstructionWriteResult>, Task<InstructionWriteResult>> commit, CancellationToken token) =>
            commit(() =>
            {
                token.ThrowIfCancellationRequested();
                if (!eligible()) { throw new InvalidOperationException("Host closed"); }
                if (!string.Equals(Current?.Revision, expected?.Revision, StringComparison.Ordinal)) { return new(false, false, true, Current); }
                Writes++;
                Current = expected is null ? new(name, new string('a', 48), new string('c', 48), replacement!)
                    : expected with { Document = replacement! };
                return new(true, false, false, Current);
            });
    }
}
