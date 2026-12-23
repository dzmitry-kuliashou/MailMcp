using System.Reflection;
using ModelContextProtocol.Server;
using MailMcp.Tests.Unit.Host;
using MailMcp.Tools;

namespace MailMcp.Tests.Unit.Architecture;

/// <summary>
/// Which assemblies declare which tools. The HTTP host serves the tools of <c>MailMcp.Tools</c>, and the tools of the
/// stdio host's own assembly are covered by <see cref="HostProcessTests"/>.
/// </summary>
public class ToolListTests
{
    [Fact]
    public void SharedToolsAreTheFourReadOnlyMailTools()
    {
        var tools = DeclaredTools(typeof(ListFoldersTool).Assembly);

        Assert.Equal(
            ["get_attachment", "list_folders", "read_email", "search_emails"],
            tools.Select(tool => tool.Name).Order());
        Assert.All(tools, tool => Assert.True(tool.ReadOnly, $"{tool.Name} is not read-only."));
    }

    [Theory]
    [InlineData("MailMcp.Http")]
    [InlineData("MailMcp.Email")]
    [InlineData("MailMcp.Email.Seznam")]
    public void OtherAssembliesDeclareNoTools(string assemblyName)
    {
        Assert.Empty(DeclaredTools(Assembly.Load(assemblyName)));
    }

    private static List<McpServerToolAttribute> DeclaredTools(Assembly assembly) =>
        assembly.GetTypes()
            .SelectMany(type => type.GetMethods(
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Select(method => method.GetCustomAttribute<McpServerToolAttribute>())
            .OfType<McpServerToolAttribute>()
            .ToList();
}
