using System.Diagnostics;
using System.Runtime.InteropServices;
using GameOver.Windows.Infrastructure.Bootstrap;
using GameOver.Windows.Infrastructure.Security;
using GameOver.Windows.IntegrationTests.Support;

namespace GameOver.Windows.IntegrationTests.Security;

// The policy cannot be turned off for a process. This is the only fixture that enables it, and it does not run
// in parallel with other fixtures.
[NonParallelizable]
public partial class RedirectionGuardTests
{
    private const int ProcessRedirectionTrustPolicy = 16;
    private const uint EnforceFlag = 0x1;
    private const int ErrorUntrustedMountPoint = 448;

    [Test]
    public void Enable_ReturnsEnabledAndSetsEnforceFlag_WhenCalled()
    {
        // Act
        var result = RedirectionGuard.Enable();

        // Assert
        result.Value.ShouldBeOfType<RedirectionGuardEnabled>();
        uint flags = 0;
        using var process = Process.GetCurrentProcess();
        GetProcessMitigationPolicy(process.Handle, ProcessRedirectionTrustPolicy, ref flags, sizeof(uint))
            .ShouldBeTrue();
        (flags & EnforceFlag).ShouldBe(EnforceFlag);
    }

    [Test]
    [Category("Elevated")]
    public void Enable_BlocksBasicUserJunction_WhenEnabled()
    {
        // Arrange
        Elevation.Require();
        using var temp = new TempFolder();
        var target = TargetWithFile(temp);
        var link = temp.Combine("link");
        Junctions.CreateAsBasicUser(link, target);
        RedirectionGuard.Enable();

        // Act
        var exception = Should.Throw<IOException>(() => Directory.GetFiles(link));

        // Assert
        (exception.HResult & 0xFFFF).ShouldBe(ErrorUntrustedMountPoint);
    }

    [TestCase("basic user")]
    [TestCase("administrator")]
    [Category("Elevated")]
    public void Protect_RemovesJunctionWithoutTouchingTarget_WhenTrustedRootContainsJunction(string madeBy)
    {
        // Arrange
        Elevation.Require();
        using var temp = new TempFolder();
        var target = TargetWithFile(temp);
        var targetSddl = Owners.Sddl(target);
        var root = temp.Combine("root");
        Directory.CreateDirectory(root);
        var link = Path.Combine(root, "link");
        CreateJunction(madeBy, link, target);
        RedirectionGuard.Enable();

        // Act
        DataRootProtections.Create().Protect(root);

        // Assert
        Directory.Exists(link).ShouldBeFalse();
        File.Exists(Path.Combine(target, "target.txt")).ShouldBeTrue();
        Owners.Sddl(target).ShouldBe(targetSddl);
    }

    private static void CreateJunction(string madeBy, string link, string target)
    {
        if (madeBy == "basic user")
            Junctions.CreateAsBasicUser(link, target);
        else
            Junctions.CreateAsAdministrator(link, target);
    }

    private static string TargetWithFile(TempFolder temp)
    {
        var target = temp.Combine("target");
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "target.txt"), "x");
        return target;
    }

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetProcessMitigationPolicy(nint process, int policy, ref uint buffer, nuint length);
}
