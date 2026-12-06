namespace Kora.Application.Scripts;

/// <summary>Publishes the review's proposal for its own request, then asks authorization and waits for any answer.</summary>
public delegate Task<ScriptPermissionPresentation> ScriptPermissionPresenter(
    ScriptPermissionReview review, Func<bool> admitted, CancellationToken cancellationToken);
