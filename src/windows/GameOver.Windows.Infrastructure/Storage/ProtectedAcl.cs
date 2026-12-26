using System.Security.AccessControl;
using System.Security.Principal;

namespace GameOver.Windows.Infrastructure.Storage;

internal static class ProtectedAcl
{
    private const InheritanceFlags Inheritance = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;

    private static readonly SecurityIdentifier _system = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier _administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);

    public static DirectorySecurity CreateRootSecurity()
    {
        var security = new DirectorySecurity();
        security.SetOwner(_administrators);
        security.SetAccessRuleProtection(true, false);
        security.AddAccessRule(FullControl(_system));
        security.AddAccessRule(FullControl(_administrators));
        return security;
    }

    public static bool HasTrustedOwner(DirectorySecurity security)
    {
        var owner = security.GetOwner(typeof(SecurityIdentifier));
        return _system.Equals(owner) || _administrators.Equals(owner);
    }

    public static bool IsProtected(DirectorySecurity security)
    {
        if (!security.AreAccessRulesProtected)
            return false;

        var rules = security
            .GetAccessRules(true, true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>()
            .ToList();
        return rules.Count == 2
            && rules.TrueForAll(IsInheritableFullControl)
            && rules.Exists(rule => _system.Equals(rule.IdentityReference))
            && rules.Exists(rule => _administrators.Equals(rule.IdentityReference));
    }

    private static FileSystemAccessRule FullControl(SecurityIdentifier sid) =>
        new(sid, FileSystemRights.FullControl, Inheritance, PropagationFlags.None, AccessControlType.Allow);

    private static bool IsInheritableFullControl(FileSystemAccessRule rule) =>
        rule
            is {
                AccessControlType: AccessControlType.Allow,
                FileSystemRights: FileSystemRights.FullControl,
                InheritanceFlags: Inheritance,
                PropagationFlags: PropagationFlags.None
            };
}
