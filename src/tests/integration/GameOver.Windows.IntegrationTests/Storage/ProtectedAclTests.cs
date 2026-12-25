using System.Security.AccessControl;
using System.Security.Principal;
using GameOver.Windows.Infrastructure.Storage;

namespace GameOver.Windows.IntegrationTests.Storage;

public class ProtectedAclTests
{
    private const InheritanceFlags Inheritance = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;

    private static readonly SecurityIdentifier _system = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier _administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier _users = new(WellKnownSidType.BuiltinUsersSid, null);

    [Test]
    public void IsProtected_ReturnsTrue_WhenAclHasSystemAndAdministratorsFullControl()
    {
        // Arrange
        var security = SecurityWith(FullControl(_system), FullControl(_administrators));

        // Act
        var result = ProtectedAcl.IsProtected(security);

        // Assert
        result.ShouldBeTrue();
    }

    [Test]
    public void IsProtected_ReturnsFalse_WhenUsersReplacesSystem()
    {
        // Arrange
        var security = SecurityWith(FullControl(_users), FullControl(_administrators));

        // Act
        var result = ProtectedAcl.IsProtected(security);

        // Assert
        result.ShouldBeFalse();
    }

    [Test]
    public void IsProtected_ReturnsFalse_WhenUsersReplacesAdministrators()
    {
        // Arrange
        var security = SecurityWith(FullControl(_system), FullControl(_users));

        // Act
        var result = ProtectedAcl.IsProtected(security);

        // Assert
        result.ShouldBeFalse();
    }

    [Test]
    public void IsProtected_ReturnsFalse_WhenRightsAreModifyInsteadOfFullControl()
    {
        // Arrange
        var modify = new FileSystemAccessRule(
            _system,
            FileSystemRights.Modify,
            Inheritance,
            PropagationFlags.None,
            AccessControlType.Allow
        );
        var security = SecurityWith(modify, FullControl(_administrators));

        // Act
        var result = ProtectedAcl.IsProtected(security);

        // Assert
        result.ShouldBeFalse();
    }

    [Test]
    public void IsProtected_ReturnsFalse_WhenEntryIsNotInheritable()
    {
        // Arrange
        var notInheritable = new FileSystemAccessRule(
            _system,
            FileSystemRights.FullControl,
            InheritanceFlags.None,
            PropagationFlags.None,
            AccessControlType.Allow
        );
        var security = SecurityWith(notInheritable, FullControl(_administrators));

        // Act
        var result = ProtectedAcl.IsProtected(security);

        // Assert
        result.ShouldBeFalse();
    }

    [Test]
    public void IsProtected_ReturnsFalse_WhenEntryIsDeny()
    {
        // Arrange
        var deny = new FileSystemAccessRule(
            _system,
            FileSystemRights.FullControl,
            Inheritance,
            PropagationFlags.None,
            AccessControlType.Deny
        );
        var security = SecurityWith(deny, FullControl(_administrators));

        // Act
        var result = ProtectedAcl.IsProtected(security);

        // Assert
        result.ShouldBeFalse();
    }

    private static DirectorySecurity SecurityWith(params FileSystemAccessRule[] rules)
    {
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(true, false);
        foreach (var rule in rules)
            security.AddAccessRule(rule);
        return security;
    }

    private static FileSystemAccessRule FullControl(SecurityIdentifier sid) =>
        new(sid, FileSystemRights.FullControl, Inheritance, PropagationFlags.None, AccessControlType.Allow);
}
