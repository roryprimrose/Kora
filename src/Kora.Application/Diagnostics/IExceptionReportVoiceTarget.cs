namespace Kora.Application.Diagnostics;

public interface IExceptionReportVoiceTarget
{
    bool IsCurrent { get; }
    string Status { get; }
    string PrepareVoiceReview(ExceptionReportVoiceCommand command, Func<bool> admitted);
    void CompleteVoiceReadback();
    Task ConfirmVoiceReviewAsync();
    void CancelVoiceReview();
}
