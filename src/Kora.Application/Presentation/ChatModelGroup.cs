using Kora.Core.Providers;

namespace Kora.Application.Presentation;

/// <summary>One service group with its availability and recovery text when its models cannot be listed.</summary>
internal sealed record ChatModelGroup(ProviderService Service, string Title, string? Status, IReadOnlyList<ChatModelRow> Rows);
