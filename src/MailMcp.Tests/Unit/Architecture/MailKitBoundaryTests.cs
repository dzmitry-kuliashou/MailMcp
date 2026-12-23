using System.Reflection;
using System.Xml.Linq;
using MailKit.Net.Imap;

namespace MailMcp.Tests.Unit.Architecture;

public class MailKitBoundaryTests
{
    [Fact]
    public void OnlyEmailProjectReferencesMailKit()
    {
        var root = FindRepositoryRoot();

        var referencing = Directory.EnumerateFiles(root, "*.csproj", SearchOption.AllDirectories)
            .Where(path => XDocument.Load(path).Descendants("PackageReference")
                .Any(reference => string.Equals((string?)reference.Attribute("Include"), "MailKit", StringComparison.OrdinalIgnoreCase)))
            .Select(Path.GetFileName)
            .ToArray();

        Assert.Equal(new[] { "MailMcp.Email.csproj" }, referencing);
    }

    [Theory]
    [InlineData("MailMcp")]
    [InlineData("MailMcp.Tools")]
    public void PublicTypesExposeNoMailKitTypes(string assemblyName)
    {
        var assembly = Assembly.Load(assemblyName);

        Assert.Equal(assemblyName, assembly.GetName().Name);
        var leaking = assembly.GetExportedTypes()
            .Where(ExposesMailKit)
            .Select(type => type.FullName)
            .ToArray();

        Assert.Empty(leaking);
    }

    [Fact]
    public void ExposesMailKit_FlagsPublicMemberTypedWithMailKit()
    {
        Assert.True(ExposesMailKit(typeof(MailKitLeakSample)));
    }

    public sealed class MailKitLeakSample
    {
        public ImapClient Connect(string host) => throw new NotSupportedException(host);
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "Directory.Packages.props")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    private static bool ExposesMailKit(Type type)
    {
        const BindingFlags publicMembers = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

        var used = new List<Type?> { type.BaseType };
        used.AddRange(type.GetInterfaces());
        used.AddRange(type.GetProperties(publicMembers).Select(property => property.PropertyType));
        used.AddRange(type.GetFields(publicMembers).Select(field => field.FieldType));
        used.AddRange(type.GetMethods(publicMembers).SelectMany(method => method.GetParameters().Select(parameter => parameter.ParameterType).Append(method.ReturnType)));
        used.AddRange(type.GetConstructors(publicMembers).SelectMany(constructor => constructor.GetParameters().Select(parameter => parameter.ParameterType)));

        return used.Any(candidate => candidate is not null && IsMailKitType(candidate));
    }

    private static bool IsMailKitType(Type type) =>
        type.Namespace?.StartsWith("MailKit", StringComparison.Ordinal) == true
        || (type.HasElementType && type.GetElementType() is { } element && IsMailKitType(element))
        || (type.IsGenericType && type.GetGenericArguments().Any(IsMailKitType));
}
