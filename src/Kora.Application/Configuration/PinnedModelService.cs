using Kora.Core.Providers;
using Microsoft.Extensions.Logging;

namespace Kora.Application.Configuration;

/// <summary>
/// Owns the device-local pinned-model list shared by the composer picker, Settings and pin phrases. Pins are a display
/// preference only: they are not a settings proposal, write no security audit and never select or substitute a model.
/// </summary>
public sealed partial class PinnedModelService(IPinnedModelPreferences preferences, ILogger<PinnedModelService> logger)
{
    public const string UnreadableText = "Pinned models couldn't be read. Reset pinned models to start again; no model choice was changed.";
    private readonly Lock gate = new();
    private PinnedModels? current;
    private bool loaded;
    private long revision;

    public event EventHandler? Changed;

    /// <summary>The current pins, or null when the saved list is unreadable and needs an explicit reset.</summary>
    public PinnedModels? Current
    {
        get
        {
            lock (gate)
            {
                if (!loaded)
                {
                    current = TryLoad();
                    loaded = true;
                }
                return current;
            }
        }
    }

    public long Revision { get { lock (gate) { return revision; } } }

    public PinnedModelChange Pin(ProviderService service, ProviderChoiceId model) => Mutate(service, model, true);

    public PinnedModelChange Unpin(ProviderService service, ProviderChoiceId model) => Mutate(service, model, false);

    /// <summary>Pins an unpinned model or unpins a pinned one, deciding from the saved list.</summary>
    public PinnedModelChange Toggle(ProviderService service, ProviderChoiceId model) => Mutate(service, model, null);

    /// <summary>Removes every saved pin, including unreadable data. Returns false when the saved list couldn't be removed.</summary>
    public bool Reset()
    {
        lock (gate)
        {
            try { preferences.Reset(); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                NotSaved(logger, exception.GetType().Name);
                return false;
            }
            Publish(PinnedModels.Empty);
        }
        Changed?.Invoke(this, EventArgs.Empty);
        return true;
    }

    private PinnedModelChange Mutate(ProviderService service, ProviderChoiceId model, bool? pin)
    {
        ArgumentNullException.ThrowIfNull(model);
        var outcome = MutateLocked(service, model, pin);
        if (outcome is not (PinnedModelChange.AlreadyPinned or PinnedModelChange.NotPinned or PinnedModelChange.Full
            or PinnedModelChange.NotSaved))
        { Changed?.Invoke(this, EventArgs.Empty); }
        return outcome;
    }

    private PinnedModelChange MutateLocked(ProviderService service, ProviderChoiceId model, bool? pin)
    {
        lock (gate)
        {
            // The saved list is authoritative; an external edit or corruption since the last read is observed here.
            var saved = TryLoad();
            if (saved is null)
            {
                Publish(null);
                return PinnedModelChange.Unreadable;
            }
            var pinned = saved.Contains(service, model);
            var adding = pin ?? !pinned;
            if (adding && pinned) { return PinnedModelChange.AlreadyPinned; }
            if (!adding && !pinned) { return PinnedModelChange.NotPinned; }
            if (adding && saved.For(service).Count >= PinnedModels.MaximumPerService) { return PinnedModelChange.Full; }
            var next = adding ? saved.Pin(service, model) : saved.Unpin(service, model);
            try { preferences.Save(next); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                NotSaved(logger, exception.GetType().Name);
                return PinnedModelChange.NotSaved;
            }
            Publish(next);
            return adding ? PinnedModelChange.Pinned : PinnedModelChange.Unpinned;
        }
    }

    private PinnedModels? TryLoad()
    {
        try { return preferences.Load() ?? PinnedModels.Empty; }
        catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Unreadable(logger, exception.GetType().Name);
            return null;
        }
    }

    private void Publish(PinnedModels? value)
    {
        current = value;
        loaded = true;
        revision++;
    }
}
