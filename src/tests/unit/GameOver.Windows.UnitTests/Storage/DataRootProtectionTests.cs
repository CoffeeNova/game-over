using GameOver.Windows.Application.Storage;

namespace GameOver.Windows.UnitTests.Storage;

public class DataRootProtectionTests
{
    private static readonly string _parent = Path.Combine(Path.GetTempPath(), "GameOver");
    private static readonly string _root = Path.Combine(_parent, "data");

    private IFileSystem _files = null!;

    private const FileAttributes Junction = FileAttributes.Directory | FileAttributes.ReparsePoint;

    [SetUp]
    public void SetUp()
    {
        _files = Substitute.For<IFileSystem>();
        _files.GetAttributes(_root).Returns(FileAttributes.Directory);
        _files.GetFolderSecurity(_root).Returns(new FolderSecurity(OwnerIsTrusted: true, IsProtected: true));
    }

    [Test]
    public void Ensure_CreatesPlainParentThenProtectedRoot_WhenRootIsMissing()
    {
        // Arrange
        _files.GetAttributes(_root).Returns((FileAttributes?)null);

        // Act
        var result = Ensure();

        // Assert
        result.Value.ShouldBeOfType<DataRootCreated>();
        Received.InOrder(() =>
        {
            _files.CreateFolder(_parent);
            _files.CreateProtectedFolder(_root);
        });
    }

    [Test]
    public void Ensure_ReturnsVerifiedWithoutChanges_WhenRootIsProtected()
    {
        // Act
        var result = Ensure();

        // Assert
        result.Value.ShouldBeOfType<DataRootVerified>();
        AssertNothingCreated();
    }

    [TestCase(Junction, DataRootDefect.ReparsePoint)]
    [TestCase(FileAttributes.ReparsePoint, DataRootDefect.ReparsePoint)]
    [TestCase(FileAttributes.Normal, DataRootDefect.NotDirectory)]
    public void Ensure_RejectsRootWithoutReadingSecurity_WhenItIsNotPlainFolder(
        FileAttributes attributes,
        DataRootDefect defect
    )
    {
        // Arrange
        _files.GetAttributes(_root).Returns(attributes);

        // Act
        var result = Ensure();

        // Assert
        AssertRejected(result, defect);
        _files.DidNotReceiveWithAnyArgs().GetFolderSecurity(default!);
    }

    [TestCase(false, true, DataRootDefect.ForeignOwner)]
    [TestCase(false, false, DataRootDefect.ForeignOwner)]
    [TestCase(true, false, DataRootDefect.PermissionsChanged)]
    public void Ensure_RejectsRoot_WhenSecurityIsNotTrusted(
        bool ownerIsTrusted,
        bool isProtected,
        DataRootDefect defect
    )
    {
        // Arrange
        _files.GetFolderSecurity(_root).Returns(new FolderSecurity(ownerIsTrusted, isProtected));

        // Act
        var result = Ensure();

        // Assert
        AssertRejected(result, defect);
    }

    [Test]
    public void Ensure_RejectsAccessDenied_WhenSecurityCannotBeRead()
    {
        // Arrange
        _files.GetFolderSecurity(_root).Returns(_ => throw new UnauthorizedAccessException());

        // Act
        var result = Ensure();

        // Assert
        AssertRejected(result, DataRootDefect.AccessDenied);
    }

    private EnsureDataRootResult Ensure() => new DataRootProtection(_files).Ensure(_root);

    private void AssertRejected(EnsureDataRootResult result, DataRootDefect defect)
    {
        result.Value.ShouldBeOfType<DataRootRejectedError>().Defect.ShouldBe(defect);
        AssertNothingCreated();
    }

    private void AssertNothingCreated()
    {
        _files.DidNotReceiveWithAnyArgs().CreateFolder(default!);
        _files.DidNotReceiveWithAnyArgs().CreateProtectedFolder(default!);
    }
}
