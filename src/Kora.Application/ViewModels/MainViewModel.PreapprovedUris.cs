using Kora.Application.Configuration;
using Kora.Application.Diagnostics;
using Kora.Application.Infrastructure;
using Kora.Core;
using Kora.Core.Auditing;
using Kora.Core.Network;
using Kora.Tools.Network;

namespace Kora.Application.ViewModels;

public sealed partial class MainViewModel
{
    private readonly PreapprovedUriList? preapprovedUriList;
    private readonly PreapprovedUriAdd? preapprovedUriAdd;
    private readonly PreapprovedUriRemove? preapprovedUriRemove;
    private readonly PreapprovedUriClear? preapprovedUriClear;
    private IReadOnlyList<string> preapprovedUriPatterns = [];
    private string preapprovedUriInput = string.Empty;
    private string? selectedPreapprovedUri;
    private bool preapprovedUriControlActive;

    public AsyncCommand RefreshPreapprovedUrisCommand { get; }
    public AsyncCommand AddPreapprovedUriCommand { get; }
    public AsyncCommand RemovePreapprovedUriCommand { get; }
    public AsyncCommand ClearPreapprovedUrisCommand { get; }

    public IReadOnlyList<string> PreapprovedUriPatterns
    {
        get => preapprovedUriPatterns;
        private set => SetProperty(ref preapprovedUriPatterns, value);
    }

    public string PreapprovedUriInput
    {
        get => preapprovedUriInput;
        set
        {
            if (SetProperty(ref preapprovedUriInput, value))
            {
                AddPreapprovedUriCommand.NotifyCanExecuteChanged();
            }
        }
    }

    public string? SelectedPreapprovedUri
    {
        get => selectedPreapprovedUri;
        set
        {
            if (SetProperty(ref selectedPreapprovedUri, value))
            {
                RemovePreapprovedUriCommand.NotifyCanExecuteChanged();
            }
        }
    }

    private enum UriControlState { Ready, MissingActions, Private, Working, DetailsQuestion }

    private UriControlState UriControl => preapprovedUriList is null || preapprovedUriAdd is null
        || preapprovedUriRemove is null || preapprovedUriClear is null ? UriControlState.MissingActions
        : !IsCallMutationHostEligible ? UriControlState.Private
        : preapprovedUriControlActive ? UriControlState.Working
        : IsResponseInteractionPending ? UriControlState.DetailsQuestion : UriControlState.Ready;

    public bool CanChangePreapprovedUris => UriControl == UriControlState.Ready;

    public string? PreapprovedUriBlocker => UriControl switch
    {
        UriControlState.MissingActions => "This instance of Kora doesn't support editing website rules.",
        UriControlState.DetailsQuestion => "Answer the Details question in Chat before changing website rules.",
        _ => null,
    };

    public string PreapprovedUriStatus =>
        preapprovedUriList is null
            ? "Preapproved address settings aren't available in this app instance. There is no available setup action here."
            : PreapprovedUriPatterns.Count == 0
                ? "No addresses are preapproved. A model's request to retrieve a page still needs your permission."
                : $"{PreapprovedUriPatterns.Count} address pattern(s) are preapproved.";

    private Task RunNativePreapprovedUriCommandAsync(
        PreapprovedUriCommandOperation operation,
        string? pattern = null) =>
        ExecutePreapprovedUriCommandAsync(
            new(operation, pattern),
            SecurityAuditInitiator.LocalUser);

    internal Task ExecutePreapprovedUriCommandAsync(
        PreapprovedUriCommand command,
        SecurityAuditInitiator initiator)
    {
        if (!CanChangePreapprovedUris)
        {
            if (!disposed)
            {
                Transcript = "Preapproved address control requires the current owning unlocked host and no pending question or approval.";
            }
            return Task.CompletedTask;
        }
        if (command.Operation == PreapprovedUriCommandOperation.Clarify)
        {
            ShowFailure("Clarify the preapproved address setting.", command.Error!);
            return Task.CompletedTask;
        }

        preapprovedUriControlActive = true;
        NotifyPreapprovedUriControlChanged();
        try
        {
            var settings = command.Operation switch
            {
                PreapprovedUriCommandOperation.List => preapprovedUriList!.Execute(),
                PreapprovedUriCommandOperation.Add => preapprovedUriAdd!.Execute(command.Pattern!, initiator),
                PreapprovedUriCommandOperation.Remove => preapprovedUriRemove!.Execute(command.Pattern!, initiator),
                PreapprovedUriCommandOperation.Clear => preapprovedUriClear!.Execute(initiator),
                _ => throw new ArgumentOutOfRangeException(nameof(command)),
            };
            PreapprovedUriPatterns = settings.Patterns;
            if (command.Operation == PreapprovedUriCommandOperation.Add)
            {
                PreapprovedUriInput = string.Empty;
            }
            if (SelectedPreapprovedUri is not null
                && !settings.Patterns.Contains(SelectedPreapprovedUri, StringComparer.Ordinal))
            {
                SelectedPreapprovedUri = null;
            }
            OnPropertyChanged(nameof(PreapprovedUriStatus));
            var body = settings.Patterns.Count == 0
                ? "No addresses are preapproved."
                : string.Join(Environment.NewLine, settings.Patterns);
            PresentResponse(
                AssistantState.Information,
                command.Operation == PreapprovedUriCommandOperation.List
                    ? "Preapproved addresses."
                    : "Preapproved addresses changed.",
                body,
                refreshOutput: false);
        }
        catch (Exception exception) when (exception is IOException
            or UnauthorizedAccessException
            or InvalidDataException
            or InvalidOperationException
            or ArgumentException)
        {
            ApplicationLog.Error(logger, exception, "Inspecting or changing preapproved URI patterns");
            ShowFailure("Preapproved addresses were not changed.", "The cause is unknown. No safe recovery is currently available from this message.");
        }
        finally
        {
            preapprovedUriControlActive = false;
            NotifyPreapprovedUriControlChanged();
        }
        return Task.CompletedTask;
    }

    private void NotifyPreapprovedUriControlChanged()
    {
        OnPropertyChanged(nameof(CanChangePreapprovedUris));
        OnPropertyChanged(nameof(PreapprovedUriStatus));
        RefreshPreapprovedUrisCommand.NotifyCanExecuteChanged();
        AddPreapprovedUriCommand.NotifyCanExecuteChanged();
        RemovePreapprovedUriCommand.NotifyCanExecuteChanged();
        ClearPreapprovedUrisCommand.NotifyCanExecuteChanged();
    }
}
