using Kora.Application.Configuration;
using Kora.Application.Infrastructure;
using Kora.Core.Auditing;
using Kora.Core.Dependencies;

namespace Kora.Application.ViewModels;

/// <summary>The Settings > Models choices for the longest reply Claude and the on-device model can write.</summary>
public sealed partial class MainViewModel
{
    private const string ModelReplySizeAction = "configuration.model-reply-size";
    private LocalModelReplySizePreferences? replySizes;
    private int claudeReplySize = (int)ModelReplySizes.Default;
    private int onDeviceReplySize = (int)ModelReplySizes.Default;

    public IReadOnlyList<string> ModelReplySizeChoices { get; } = [.. ModelReplySizes.All.Select(ModelReplySizes.Label)];

    /// <summary>The saved Claude size, or no selection when the saved value is unreadable.</summary>
    public int ClaudeReplySize
    {
        get => claudeReplySize;
        set => QueueReplySize(ModelProviderIdentity.Claude, value, nameof(ClaudeReplySize));
    }

    /// <summary>The saved on-device size, or no selection when the saved value is unreadable.</summary>
    public int OnDeviceReplySize
    {
        get => onDeviceReplySize;
        set => QueueReplySize(ModelProviderIdentity.Ollama, value, nameof(OnDeviceReplySize));
    }

    public AsyncCommand ResetClaudeReplySizeCommand { get; private set; } = null!;
    public AsyncCommand ResetOnDeviceReplySizeCommand { get; private set; } = null!;

    public void BindModelReplySizes(LocalModelReplySizePreferences preferences)
    {
        ArgumentNullException.ThrowIfNull(preferences);
        if (replySizes is not null) { throw new InvalidOperationException("Reply size preferences are already bound."); }
        replySizes = preferences;
        claudeReplySize = Read(ModelProviderIdentity.Claude);
        onDeviceReplySize = Read(ModelProviderIdentity.Ollama);
        OnPropertyChanged(nameof(ClaudeReplySize));
        OnPropertyChanged(nameof(OnDeviceReplySize));

        // An unreadable saved size shows no choice; turns of that service fail closed until a size is chosen again.
        int Read(ModelProviderIdentity provider)
        {
            try { return (int)preferences.Load(provider); }
            catch (InvalidDataException) { return -1; }
        }
    }

    private void InitializeModelReplySizeResets()
    {
        ResetClaudeReplySizeCommand = CreateSettingCommand(() =>
        {
            ClaudeReplySize = (int)ModelReplySizes.Default;
            return Task.CompletedTask;
        });
        ResetOnDeviceReplySizeCommand = CreateSettingCommand(() =>
        {
            OnDeviceReplySize = (int)ModelReplySizes.Default;
            return Task.CompletedTask;
        });
    }

    private void QueueReplySize(ModelProviderIdentity provider, int value, string propertyName)
    {
        // The list reports no selection while it rebinds; that is not a choice.
        if (value < 0) { return; }
        if (!Enum.IsDefined((ModelReplySize)value)) { throw new ArgumentOutOfRangeException(nameof(value)); }
        var size = (ModelReplySize)value;
        if (value == (provider == ModelProviderIdentity.Claude ? claudeReplySize : onDeviceReplySize)) { return; }
        QueuePreference(propertyName, async () =>
        {
            var preferences = replySizes ?? throw new InvalidOperationException("Reply size preferences are unavailable.");
            if (await SavePreferenceAsync(() => preferences.Save(provider, size), ModelReplySizeAction,
                SecurityAuditInitiator.LocalUser, "longest reply setting"))
            {
                if (provider == ModelProviderIdentity.Claude) { claudeReplySize = value; }
                else { onDeviceReplySize = value; }
            }
        });
    }
}
