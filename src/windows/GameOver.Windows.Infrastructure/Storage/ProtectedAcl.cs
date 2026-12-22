using System.Security.AccessControl;
using System.Security.Principal;

namespace GameOver.Windows.Infrastructure.Storage;

internal static class ProtectedAcl
{
    private const int FullControl = 0x1F01FF;
    private const AceFlags RootFlags = AceFlags.ContainerInherit | AceFlags.ObjectInherit;

    private static readonly SecurityIdentifier _system = new(WellKnownSidType.LocalSystemSid, null);
    private static readonly SecurityIdentifier _administrators = new(WellKnownSidType.BuiltinAdministratorsSid, null);

    public static bool IsTrusted(SecurityIdentifier? owner) => owner == _system || owner == _administrators;

    // Owner Administrators and two inheritable allow entries, inheritance from the parent disabled.
    public static DirectorySecurity CreateRootSecurity()
    {
        var security = new DirectorySecurity();
        security.SetOwner(_administrators);
        security.SetAccessRuleProtection(true, false);
        foreach (var sid in (SecurityIdentifier[])[_system, _administrators])
        {
            security.AddAccessRule(
                new FileSystemAccessRule(
                    sid,
                    FileSystemRights.FullControl,
                    InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                    PropagationFlags.None,
                    AccessControlType.Allow
                )
            );
        }

        return security;
    }

    public static byte[] RootDescriptor() => CreateRootSecurity().GetSecurityDescriptorBinaryForm();

    // What the system would inherit from the protected root: no explicit entries.
    public static byte[] InheritedDescriptor(bool isDirectory) =>
        Serialize(
            ControlFlags.DiscretionaryAclAutoInherited,
            null,
            BuildAcl(InheritedFlags(isDirectory), _system, _administrators)
        );

    public static byte[] OwnerDescriptor() => Serialize(ControlFlags.None, _administrators, null);

    public static byte[] AdministratorsOnlyDescriptor() =>
        Serialize(ControlFlags.None, null, BuildAcl(AceFlags.None, _administrators));

    public static bool IsProtected(RawSecurityDescriptor descriptor) =>
        descriptor.Owner == _administrators
        && descriptor.ControlFlags.HasFlag(ControlFlags.DiscretionaryAclProtected)
        && Matches(descriptor.DiscretionaryAcl, RootFlags);

    public static bool IsInheritedOnly(RawSecurityDescriptor descriptor, bool isDirectory) =>
        !descriptor.ControlFlags.HasFlag(ControlFlags.DiscretionaryAclProtected)
        && Matches(descriptor.DiscretionaryAcl, InheritedFlags(isDirectory));

    private static AceFlags InheritedFlags(bool isDirectory) =>
        AceFlags.Inherited | (isDirectory ? RootFlags : AceFlags.None);

    private static bool Matches(RawAcl? acl, AceFlags flags)
    {
        if (acl is null || acl.Count != 2)
            return false;

        var matching = acl.OfType<CommonAce>()
            .Where(ace =>
                ace.AceFlags == flags && ace.AceQualifier == AceQualifier.AccessAllowed && ace.AccessMask == FullControl
            )
            .Select(ace => ace.SecurityIdentifier)
            .ToList();
        return matching.Contains(_system) && matching.Contains(_administrators);
    }

    private static RawAcl BuildAcl(AceFlags flags, params ReadOnlySpan<SecurityIdentifier> sids)
    {
        var acl = new RawAcl(GenericAcl.AclRevision, sids.Length);
        foreach (var sid in sids)
            acl.InsertAce(acl.Count, new CommonAce(flags, AceQualifier.AccessAllowed, FullControl, sid, false, null));

        return acl;
    }

    private static byte[] Serialize(ControlFlags flags, SecurityIdentifier? owner, RawAcl? dacl)
    {
        // Without DiscretionaryAclPresent the system reads the descriptor as having no DACL, which grants everyone access.
        var present = dacl is null ? ControlFlags.None : ControlFlags.DiscretionaryAclPresent;
        var descriptor = new RawSecurityDescriptor(flags | present, owner, null, null, dacl);
        var bytes = new byte[descriptor.BinaryLength];
        descriptor.GetBinaryForm(bytes, 0);
        return bytes;
    }
}
