using System.Diagnostics;

using AwesomeAssertions;

using Kora.Core.Diagnostics;
using Kora.Core.Hosting;

namespace Kora.Application.UnitTests.Hosting;

public sealed partial class SessionWorkspaceServiceTests
{
    [Theory]
    [InlineData(RequestOrigin.ActivatedVoice, true)]
    [InlineData(RequestOrigin.LocalUi, false)]
    public async Task CreateKeepsExplicitCausalLinksWithoutAdoptingAmbientVoiceAuthority(RequestOrigin origin, bool linked)
    {
        using var f = new Fixture();
        using var voice = HostActivity.BeginRoot(HostRequest.Create(RequestOrigin.ActivatedVoice),
            HostActivityLayer.Application, HostOperation.Request);
        var cause = voice.Activity!.Context;
        Activity? create = null;
        f.BeforeIntent = request =>
        {
            var current = HostActivity.RequireCurrent();
            current.Request.Should().Be(request);
            current.Request.Origin.Should().Be(origin);
            create = current.Activity;
        };
        var result = linked
            ? await f.Service.CreateAsync(new("New"), origin, f.Token, [new(cause)])
            : await f.Service.CreateAsync(new("New"), origin, f.Token);
        create.Should().NotBeNull();
        create!.ParentId.Should().BeNull();
        create.TraceId.Should().NotBe(cause.TraceId);
        if (linked) { create.Links.Should().ContainSingle().Which.Context.Should().Be(cause); }
        else { create.Links.Should().BeEmpty(); }
        f.TaskWrites.Should().HaveCount(2).And.OnlyContain(write => write.Request.Origin == origin
            && write.Request.SessionId == result.Authority.SessionId);
        f.TaskWrites.Last().State.Should().Be(HostTaskState.Succeeded);
        HostActivity.Current.Should().BeSameAs(voice);
        voice.Complete(HostOperationOutcome.Completed);
    }
}
