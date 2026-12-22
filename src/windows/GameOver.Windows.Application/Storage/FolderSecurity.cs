namespace GameOver.Windows.Application.Storage;

/// <param name="OwnerIsTrusted">The owner is SYSTEM or Administrators.</param>
/// <param name="IsProtected">
/// The permissions are exactly those of <see cref="IFileSystem.CreateProtectedFolder"/>.
/// </param>
public sealed record FolderSecurity(bool OwnerIsTrusted, bool IsProtected);
