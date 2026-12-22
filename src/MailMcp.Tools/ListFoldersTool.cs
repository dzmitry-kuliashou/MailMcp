using System.ComponentModel;
using System.Text.Json.Serialization;
using MailMcp.Email.Errors;
using MailMcp.Email.Folders;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace MailMcp.Tools;

[McpServerToolType]
public sealed class ListFoldersTool(IMailFolderService folderService)
{
    [McpServerTool(Name = "list_folders", ReadOnly = true)]
    [Description("Lists the folders of the connected mailbox (read-only). Returns each folder's display name and full name; use the full name to refer to a folder in other tools.")]
    public async Task<ListFoldersResult> ListFoldersAsync(
        [Description("When true (default), lists all folders including nested ones; when false, lists only top-level folders.")]
        bool include_subfolders = true,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var folders = await folderService.ListFoldersAsync(include_subfolders, cancellationToken);
            return new ListFoldersResult([.. folders.Select(folder => new FolderInfo(folder.Name, folder.FullName))]);
        }
        catch (MailAccessException exception)
        {
            throw new McpException(exception.Message);
        }
    }
}

public sealed record ListFoldersResult(
    [property: JsonPropertyName("folders")] IReadOnlyList<FolderInfo> Folders);

public sealed record FolderInfo(
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("full_name")] string FullName);
