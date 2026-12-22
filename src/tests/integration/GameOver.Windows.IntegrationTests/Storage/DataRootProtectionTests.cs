using System.Security.AccessControl;
using System.Security.Principal;
using GameOver.Windows.Application.Storage;
using GameOver.Windows.Infrastructure.Bootstrap;
using GameOver.Windows.IntegrationTests.Support;

namespace GameOver.Windows.IntegrationTests.Storage;

[Category("Elevated")]
public class DataRootProtectionTests
{
    private static readonly SecurityIdentifier _system = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier _administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);

    [SetUp]
    public void RequireElevation() => Elevation.Require();

    [Test]
    public void Protect_CreatesRootWithProtectedAcl_WhenRootIsMissing()
    {
        // Arrange
        using var temp = new TempFolder();
        var root = temp.Combine("root");

        // Act
        var result = DataRootProtections.Create().Protect(root);

        // Assert
        result.Outcome.ShouldBeOfType<DataRootCreated>();
        AssertProtected(root);
    }

    [Test]
    public void Protect_RepairsRootAndResetsTrustedEntries_WhenAclIsLoosened()
    {
        // Arrange
        using var temp = new TempFolder();
        var root = temp.Combine("root");
        DataRootProtections.Create().Protect(root);
        var keep = LoosenWithExplicitUsersEntry(root);

        // Act
        var result = DataRootProtections.Create().Protect(root);

        // Assert
        result.Outcome.ShouldBeOfType<DataRootRepaired>();
        AssertProtected(root);
        File.Exists(keep).ShouldBeTrue();
        var rules = new FileInfo(keep).GetAccessControl().GetAccessRules(true, false, typeof(SecurityIdentifier));
        rules.Count.ShouldBe(0);
    }

    [Test]
    public void Protect_ReturnsUnchanged_WhenRootIsAlreadyProtected()
    {
        // Arrange
        using var temp = new TempFolder();
        var root = temp.Combine("root");
        DataRootProtections.Create().Protect(root);

        // Act
        var result = DataRootProtections.Create().Protect(root);

        // Assert
        result.Outcome.ShouldBeOfType<DataRootUnchanged>();
        result.AsideCleanupFailed.ShouldBeFalse();
    }

    [Test]
    public void Protect_RemovesForeignEntries_WhenTrustedRootIsUnprotected()
    {
        // Arrange
        using var temp = new TempFolder();
        var root = temp.Combine("root");
        Directory.CreateDirectory(Path.Combine(root, "logs"));
        File.WriteAllText(Path.Combine(root, "logs", "service.log"), "x");
        File.WriteAllText(Path.Combine(root, "appsettings.machine.json"), "{}");
        File.WriteAllText(Path.Combine(root, "keep.txt"), "x");
        Owners.SetForeign(Path.Combine(root, "appsettings.machine.json"));
        Owners.SetForeign(Path.Combine(root, "logs"));

        // Act
        var result = DataRootProtections.Create().Protect(root);

        // Assert
        result.Outcome.ShouldBeOfType<DataRootForeignEntriesRemoved>();
        Directory.GetFileSystemEntries(root).Select(Path.GetFileName).ShouldBe(["keep.txt"]);
        AssertProtected(root);
    }

    [Test]
    public void Protect_RemovesForeignEntries_WhenTrustedRootHasForeignFileWithPathOverMaxPath()
    {
        // Arrange
        using var temp = new TempFolder();
        var root = temp.Combine("root");
        DataRootProtections.Create().Protect(root);
        var longPath = Path.Combine(root, new string('a', 240) + ".txt");
        File.WriteAllText(longPath, "x");
        Owners.SetForeign(longPath);

        // Act
        var result = DataRootProtections.Create().Protect(root);

        // Assert
        result.Outcome.ShouldBeOfType<DataRootForeignEntriesRemoved>();
        File.Exists(longPath).ShouldBeFalse();
    }

    [Test]
    public async Task Protect_DeletesHardLinkedFile_WhenTrustedRootContainsHardLink()
    {
        // Arrange
        using var temp = new TempFolder();
        var root = temp.Combine("root");
        Directory.CreateDirectory(root);
        var outside = temp.Combine("outside.txt");
        File.WriteAllText(outside, "x");
        var outsideSddl = Owners.Sddl(outside);
        await Links.CreateHardLink(Path.Combine(root, "linked.txt"), outside, Token);

        // Act
        DataRootProtections.Create().Protect(root);

        // Assert
        File.Exists(Path.Combine(root, "linked.txt")).ShouldBeFalse();
        File.Exists(outside).ShouldBeTrue();
        Owners.Sddl(outside).ShouldBe(outsideSddl);
    }

    [Test]
    public void Protect_RecreatesEmptyRoot_WhenOwnerIsForeign()
    {
        // Arrange
        using var temp = new TempFolder();
        var root = ForeignRootWith(temp, "appsettings.machine.json");

        // Act
        var result = DataRootProtections.Create().Protect(root);

        // Assert
        result.Outcome.ShouldBeOfType<DataRootRecreated>().Reason.ShouldBe(RecreateReason.ForeignOwner);
        Directory.GetFileSystemEntries(root).ShouldBeEmpty();
        temp.Asides().ShouldBeEmpty();
        AssertProtected(root);
    }

    [Test]
    public void Protect_ReplacesFileWithProtectedFolder_WhenRootIsFile()
    {
        // Arrange
        using var temp = new TempFolder();
        var root = temp.Combine("root");
        File.WriteAllText(root, "x");

        // Act
        var result = DataRootProtections.Create().Protect(root);

        // Assert
        result.Outcome.ShouldBeOfType<DataRootRecreated>().Reason.ShouldBe(RecreateReason.NotDirectory);
        AssertProtected(root);
    }

    [Test]
    public async Task Protect_ReplacesJunctionAndKeepsTarget_WhenRootIsJunction()
    {
        // Arrange
        using var temp = new TempFolder();
        var target = temp.CreateFolderWithFile("target");
        var root = temp.Combine("root");
        await Links.CreateAsAdministrator(root, target, Token);

        // Act
        var result = DataRootProtections.Create().Protect(root);

        // Assert
        result.Outcome.ShouldBeOfType<DataRootRecreated>().Reason.ShouldBe(RecreateReason.ReparsePoint);
        File.Exists(Path.Combine(target, "target.txt")).ShouldBeTrue();
        File.GetAttributes(root).HasFlag(FileAttributes.ReparsePoint).ShouldBeFalse();
        AssertProtected(root);
    }

    [Test]
    public async Task Protect_DoesNotFollowJunction_WhenForeignRootContainsJunction()
    {
        // Arrange
        using var temp = new TempFolder();
        var target = temp.CreateFolderWithFile("target");
        var root = ForeignRootWith(temp, "other.txt");
        await Links.CreateAsAdministrator(Path.Combine(root, "link"), target, Token);

        // Act
        DataRootProtections.Create().Protect(root);

        // Assert
        File.Exists(Path.Combine(target, "target.txt")).ShouldBeTrue();
    }

    [Test]
    public void Protect_RecreatesRoot_WhenForeignEntriesDenyAccess()
    {
        // Arrange
        using var temp = new TempFolder();
        var root = temp.Combine("root");
        Directory.CreateDirectory(root);
        var locked = Path.Combine(root, "locked.txt");
        File.WriteAllText(locked, "x");
        File.SetAttributes(locked, FileAttributes.ReadOnly);
        Owners.SetForeign(locked);
        Owners.DenyEveryone(locked);
        Owners.SetForeign(root);

        // Act
        DataRootProtections.Create().Protect(root);

        // Assert
        Directory.GetFileSystemEntries(root).ShouldBeEmpty();
        temp.Asides().ShouldBeEmpty();
    }

    [Test]
    public void Protect_ReportsFailedCleanupAndRetriesNextStart_WhenAsideFolderCannotBeDeleted()
    {
        // Arrange
        using var temp = new TempFolder();
        var root = temp.Combine("root");
        var leftover = temp.Combine("GameOver.removed-0123456789abcdef");
        Directory.CreateDirectory(leftover);
        File.WriteAllText(Path.Combine(leftover, "held.txt"), "x");
        var held = new FileStream(Path.Combine(leftover, "held.txt"), FileMode.Open, FileAccess.Read, FileShare.None);

        // Act
        var first = DataRootProtections.Create().Protect(root);
        held.Dispose();
        var second = DataRootProtections.Create().Protect(root);

        // Assert
        first.AsideCleanupFailed.ShouldBeTrue();
        AssertProtected(root);
        second.AsideCleanupFailed.ShouldBeFalse();
        temp.Asides().ShouldBeEmpty();
    }

    [Test]
    public void Protect_DeletesLeftoverAsideFolder_WhenItContainsFileWithPathOverMaxPath()
    {
        // Arrange
        using var temp = new TempFolder();
        var root = temp.Combine("root");
        var leftover = temp.Combine("GameOver.removed-0123456789abcdef");
        Directory.CreateDirectory(leftover);
        var longPath = Path.Combine(leftover, new string('a', 240) + ".txt");
        File.WriteAllText(longPath, "x");

        // Act
        var result = DataRootProtections.Create().Protect(root);

        // Assert
        result.AsideCleanupFailed.ShouldBeFalse();
        temp.Asides().ShouldBeEmpty();
    }

    // NTFS does not rename a folder while a file inside it is open, so the root cannot be moved aside here. The foreign
    // file cannot be removed either, and keeping it would let its holder change the service's settings: the start fails.
    [Test]
    public void Protect_Throws_WhenForeignRootHoldsOpenFile()
    {
        // Arrange
        using var temp = new TempFolder();
        var root = ForeignRootWith(temp, "held.txt");
        using var held = new FileStream(Path.Combine(root, "held.txt"), FileMode.Open, FileAccess.Read, FileShare.None);

        // Act
        var protect = () => DataRootProtections.Create().Protect(root);

        // Assert
        protect.ShouldThrow<System.ComponentModel.Win32Exception>();
    }

    [Test]
    public async Task Remove_DeletesRootWithoutFollowingJunction_WhenRootContainsJunction()
    {
        // Arrange
        using var temp = new TempFolder();
        var target = temp.CreateFolderWithFile("target");
        var root = temp.Combine("root");
        Directory.CreateDirectory(root);
        await Links.CreateAsAdministrator(Path.Combine(root, "link"), target, Token);

        // Act
        DataRootProtections.Create().Remove(root);

        // Assert
        Directory.Exists(root).ShouldBeFalse();
        File.Exists(Path.Combine(target, "target.txt")).ShouldBeTrue();
    }

    private static CancellationToken Token => TestContext.CurrentContext.CancellationToken;

    private static string ForeignRootWith(TempFolder temp, string fileName)
    {
        var root = temp.Combine("root");
        Directory.CreateDirectory(root);
        File.WriteAllText(Path.Combine(root, fileName), "x");
        Owners.SetForeign(root);
        return root;
    }

    private static string LoosenWithExplicitUsersEntry(string root)
    {
        var directory = new DirectoryInfo(root);
        var security = directory.GetAccessControl();
        security.SetAccessRuleProtection(false, true);
        security.AddAccessRule(
            new FileSystemAccessRule(
                Owners.Users,
                FileSystemRights.CreateFiles,
                InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None,
                AccessControlType.Allow
            )
        );
        directory.SetAccessControl(security);
        var keep = Path.Combine(root, "keep.txt");
        File.WriteAllText(keep, "x");
        var file = new FileInfo(keep);
        var fileSecurity = file.GetAccessControl();
        fileSecurity.AddAccessRule(
            new FileSystemAccessRule(Owners.Users, FileSystemRights.Read, AccessControlType.Allow)
        );
        file.SetAccessControl(fileSecurity);
        return keep;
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
