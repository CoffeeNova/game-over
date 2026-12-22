using System.Security.AccessControl;
using System.Security.Principal;
using GameOver.Windows.Application.Storage;
using GameOver.Windows.Infrastructure.Bootstrap;
using GameOver.Windows.IntegrationTests.Support;

namespace GameOver.Windows.IntegrationTests.Storage;

public class DataRootProtectionTests
{
    private static readonly SecurityIdentifier _system = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier _administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier _users = new(WellKnownSidType.BuiltinUsersSid, null);

    [Test]
    [Category("Elevated")]
    public void Ensure_CreatesRootWithProtectedAcl_WhenRootIsMissing()
    {
        // Arrange
        Elevation.Require();
        using var temp = new TempFolder();
        var root = temp.Combine("root");

        // Act
        var result = DataRootProtections.Create().Ensure(root);

        // Assert
        result.Value.ShouldBeOfType<DataRootCreated>();
        AssertProtected(root);
    }

    // A protected parent would hide the agent, which is installed next to the data root, from the child's session.
    [Test]
    [Category("Elevated")]
    public void Ensure_KeepsParentInheritance_WhenParentIsMissing()
    {
        // Arrange
        Elevation.Require();
        using var temp = new TempFolder();
        var parent = temp.Combine("parent");
        var root = Path.Combine(parent, "data");

        // Act
        DataRootProtections.Create().Ensure(root);

        // Assert
        new DirectoryInfo(parent).GetAccessControl().AreAccessRulesProtected.ShouldBeFalse();
        AssertProtected(root);
    }

    [Test]
    [Category("Elevated")]
    public void Ensure_KeepsContents_WhenRootIsProtected()
    {
        // Arrange
        Elevation.Require();
        using var temp = new TempFolder();
        var root = ProtectedRootWithFile(temp);
        var sddl = Owners.Sddl(root);

        // Act
        var result = DataRootProtections.Create().Ensure(root);

        // Assert
        result.Value.ShouldBeOfType<DataRootVerified>();
        AssertUnchanged(root, sddl);
    }

    [Test]
    [Category("Elevated")]
    public void Ensure_RejectsChangedPermissions_WhenRootHasUsersEntry()
    {
        // Arrange
        Elevation.Require();
        using var temp = new TempFolder();
        var root = ProtectedRootWithFile(temp);
        ChangeAcl(root, security =>
            security.AddAccessRule(
                new FileSystemAccessRule(_users, FileSystemRights.CreateFiles, AccessControlType.Allow)
            )
        );
        var sddl = Owners.Sddl(root);

        // Act
        var result = DataRootProtections.Create().Ensure(root);

        // Assert
        AssertRejected(result, DataRootDefect.PermissionsChanged);
        AssertUnchanged(root, sddl);
    }

    [Test]
    [Category("Elevated")]
    public void Ensure_RejectsChangedPermissions_WhenInheritanceIsEnabled()
    {
        // Arrange
        Elevation.Require();
        using var temp = new TempFolder();
        var root = ProtectedRootWithFile(temp);
        ChangeAcl(root, security => security.SetAccessRuleProtection(false, true));
        var sddl = Owners.Sddl(root);

        // Act
        var result = DataRootProtections.Create().Ensure(root);

        // Assert
        AssertRejected(result, DataRootDefect.PermissionsChanged);
        AssertUnchanged(root, sddl);
    }

    [Test]
    public void Ensure_RejectsForeignOwner_WhenOwnerIsNotTrusted()
    {
        // Arrange
        using var temp = new TempFolder();
        var root = temp.CreateFolderWithFile("root");
        Owners.SetForeign(root);
        var sddl = Owners.Sddl(root);

        // Act
        var result = DataRootProtections.Create().Ensure(root);

        // Assert
        AssertRejected(result, DataRootDefect.ForeignOwner);
        AssertUnchanged(root, sddl);
    }

    [Test]
    public void Ensure_RejectsAccessDenied_WhenSecurityDescriptorIsUnreadable()
    {
        // Arrange
        using var temp = new TempFolder();
        var root = temp.CreateFolderWithFile("root");
        Owners.DenyReadPermissions(root);

        // Act
        var result = DataRootProtections.Create().Ensure(root);

        // Assert
        AssertRejected(result, DataRootDefect.AccessDenied);
    }

    [Test]
    public void Ensure_RejectsNotDirectory_WhenRootIsFile()
    {
        // Arrange
        using var temp = new TempFolder();
        var root = temp.Combine("root");
        File.WriteAllText(root, "x");

        // Act
        var result = DataRootProtections.Create().Ensure(root);

        // Assert
        AssertRejected(result, DataRootDefect.NotDirectory);
        File.ReadAllText(root).ShouldBe("x");
    }

    [Test]
    public async Task Ensure_RejectsReparsePoint_WhenRootIsJunction()
    {
        // Arrange
        using var temp = new TempFolder();
        var target = temp.CreateFolderWithFile("target");
        var root = temp.Combine("root");
        await Links.CreateAsAdministrator(root, target, Token);

        // Act
        var result = DataRootProtections.Create().Ensure(root);

        // Assert
        AssertRejected(result, DataRootDefect.ReparsePoint);
        File.Exists(Path.Combine(target, "target.txt")).ShouldBeTrue();
    }

    [Test]
    public async Task Ensure_RejectsReparsePoint_WhenJunctionTargetIsMissing()
    {
        // Arrange
        using var temp = new TempFolder();
        var target = temp.CreateFolderWithFile("target");
        var root = temp.Combine("root");
        await Links.CreateAsAdministrator(root, target, Token);
        Directory.Delete(target, true);

        // Act
        var result = DataRootProtections.Create().Ensure(root);

        // Assert
        AssertRejected(result, DataRootDefect.ReparsePoint);
        Directory.Exists(target).ShouldBeFalse();
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private static string ProtectedRootWithFile(TempFolder temp)
    {
        var root = temp.Combine("root");
        DataRootProtections.Create().Ensure(root);
        File.WriteAllText(Path.Combine(root, "root.txt"), "x");
        return root;
    }

    private static void ChangeAcl(string root, Action<DirectorySecurity> change)
    {
        var directory = new DirectoryInfo(root);
        var security = directory.GetAccessControl();
        change(security);
        directory.SetAccessControl(security);
    }

    private static void AssertRejected(EnsureDataRootResult result, DataRootDefect defect) =>
        result.Value.ShouldBeOfType<DataRootRejectedError>().Defect.ShouldBe(defect);

    private static void AssertUnchanged(string root, string sddl)
    {
        Owners.Sddl(root).ShouldBe(sddl);
        File.ReadAllText(Path.Combine(root, "root.txt")).ShouldBe("x");
    }

    private static void AssertProtected(string root)
    {
        var security = new DirectoryInfo(root).GetAccessControl();
        security.GetOwner(typeof(SecurityIdentifier)).ShouldBe(_administrators);
        security.AreAccessRulesProtected.ShouldBeTrue();
        var rules = security
            .GetAccessRules(true, true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .ToList();
        rules.Select(rule => rule.IdentityReference).ShouldBe([_system, _administrators], ignoreOrder: true);
        rules.ShouldAllBe(rule => rule.AccessControlType == AccessControlType.Allow);
        rules.ShouldAllBe(rule => rule.FileSystemRights == FileSystemRights.FullControl);
        rules.ShouldAllBe(rule =>
            rule.InheritanceFlags == (InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit)
        );
        rules.ShouldAllBe(rule => rule.PropagationFlags == PropagationFlags.None && !rule.IsInherited);
    }
}
