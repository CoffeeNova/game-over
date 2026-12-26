using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GameOver.ArchitectureTests.Code;

internal static class MemberGroups
{
    private static readonly SyntaxKind[] _visibleModifiers =
    [
        SyntaxKind.PublicKeyword,
        SyntaxKind.InternalKeyword,
        SyntaxKind.ProtectedKeyword,
    ];

    public static MemberGroup Of(MemberDeclarationSyntax member) =>
        member switch
        {
            BaseFieldDeclarationSyntax field => field.Modifiers.Any(SyntaxKind.ConstKeyword)
                ? MemberGroup.Constant
                : MemberGroup.Field,
            ConstructorDeclarationSyntax => MemberGroup.Constructor,
            // An extension block is a type declaration in the syntax tree, but it holds members of the class around it.
            ExtensionBlockDeclarationSyntax or DestructorDeclarationSyntax => MemberGroup.NonPrivate,
            BaseTypeDeclarationSyntax or DelegateDeclarationSyntax => MemberGroup.NestedType,
            _ when IsNativeImport(member) => MemberGroup.NativeImport,
            _ => IsPrivate(member) ? MemberGroup.Private : MemberGroup.NonPrivate,
        };

    public static string DescribeOne(MemberGroup group) =>
        group switch
        {
            MemberGroup.Field => "a field",
            MemberGroup.Constant => "a constant",
            MemberGroup.Constructor => "a constructor",
            MemberGroup.NonPrivate => "a non-private member",
            MemberGroup.Private => "a private member",
            MemberGroup.NativeImport => "a P/Invoke declaration",
            MemberGroup.NestedType => "a nested type",
            _ => throw new ArgumentOutOfRangeException(nameof(group), group, null),
        };

    public static string DescribeMany(MemberGroup group) =>
        group switch
        {
            MemberGroup.Field => "fields",
            MemberGroup.Constant => "constants",
            MemberGroup.Constructor => "constructors",
            MemberGroup.NonPrivate => "non-private members",
            MemberGroup.Private => "private members",
            MemberGroup.NativeImport => "P/Invoke declarations",
            MemberGroup.NestedType => "nested types",
            _ => throw new ArgumentOutOfRangeException(nameof(group), group, null),
        };

    private static bool IsNativeImport(MemberDeclarationSyntax member) =>
        member
            .AttributeLists.SelectMany(list => list.Attributes)
            .Select(attribute => attribute.Name.ToString().Split('.')[^1])
            .Any(name => name is "LibraryImport" or "DllImport");

    private static bool IsPrivate(MemberDeclarationSyntax member)
    {
        if (member.ChildNodes().OfType<ExplicitInterfaceSpecifierSyntax>().Any())
            return false;

        if (member.Modifiers.Any(modifier => _visibleModifiers.Contains(modifier.Kind())))
            return false;

        return member.Parent is not InterfaceDeclarationSyntax || member.Modifiers.Any(SyntaxKind.PrivateKeyword);
    }
}
