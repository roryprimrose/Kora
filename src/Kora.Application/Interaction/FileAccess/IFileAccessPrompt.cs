namespace Kora.Application.Interaction.FileAccess;

/// <summary>Shows one file-access card natively until it completes; closing the card without an answer cancels it.</summary>
public interface IFileAccessPrompt
{
    Task PresentAsync(FileAccessCardViewModel card, CancellationToken cancellationToken);
}
