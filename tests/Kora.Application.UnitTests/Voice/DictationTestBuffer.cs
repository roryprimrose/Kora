using System.ComponentModel;

using Kora.Application.Voice;
using Kora.Core.Hosting;

namespace Kora.Application.UnitTests;

internal sealed class DictationTestBuffer : INotifyPropertyChanged, IDisposable
{
    private long revision;
    private bool disposed;
    private string body = string.Empty;

    public event PropertyChangedEventHandler? PropertyChanged;

    internal string Body
    {
        get => body;
        set
        {
            body = value;
            RetireTarget();
        }
    }

    internal void RetireTarget()
    {
        revision++;
        PropertyChanged?.Invoke(this, new(nameof(Body)));
    }

    internal ComposerDictationTarget Capture(ComposerDictationDestination destination = ComposerDictationDestination.SessionComposer,
        Func<bool>? eligible = null)
    {
        var expected = revision;
        bool Current() => !disposed && revision == expected && eligible?.Invoke() != false;
        return new(this, Body, HostRequest.Create(RequestOrigin.LocalUi), Current, (text, admitted) =>
        {
            if (!Current() || !admitted()) { return false; }
            Body = text;
            return true;
        }, destination);
    }

    public void Dispose()
    {
        disposed = true;
        Body = string.Empty;
    }
}
