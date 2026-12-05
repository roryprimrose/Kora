using Kora.Application.Interaction.FileAccess;
using Kora.Core.Authorization.FileAccess;

namespace Kora.Application.Interaction;

/// <summary>The native collaborators for exact file-access rule revocation and in-place narrowing.</summary>
public sealed record FileAccessManagement(FileAccessControlAdmission Control, IFileAccessBroker Broker, IFileAccessFolderPicker Picker);
