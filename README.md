# MailMcp

A local, strictly read-only [MCP](https://modelcontextprotocol.io) server that gives Claude access to a mailbox over IMAP. It signs in to the mail provider with OAuth. Seznam is the first supported provider.

There are two ways to run it. Use either or both:

| Client | How the server runs | Who keeps the sign-in |
|---|---|---|
| [Claude Code](#claude-code-with-the-server-in-docker) | HTTP server in Docker on your computer | Claude Code; the server stores no user data |
| [Claude Desktop](#claude-desktop-extension) | Installable extension (Windows) | the extension, in a file on your computer |

## Tools

| Tool | What it does |
|---|---|
| `list_folders` | Lists the mailbox folders with their display and full names. |
| `search_emails` | Searches one folder by sender, recipient, subject, text, date range or unread state and returns one page of message metadata, newest first. |
| `read_email` | Reads one message: headers, decoded plain-text and HTML bodies (capped by the body limit) and attachment metadata. |
| `get_attachment` | Downloads one attachment inline as Base64, rejecting attachments above the size limit. |
| `login` | Extension only: opens the sign-in page in your browser. |
| `logout` | Extension only: revokes the access and deletes the stored token. |

The mail tools are read-only: messages are never marked as read, moved, changed or deleted.

## Claude Code with the server in Docker

### Prerequisites

- Docker with Docker Compose
- Claude Code
- PowerShell 7.3 or later, to generate the two keys
- A Seznam OAuth client ID and client secret, with the redirect URI `http://127.0.0.1:5080/oauth/seznam/callback/` allowed in the Seznam client settings (with the trailing `/`)

### 1. Set the secrets

Create `.env` from the example, in the repository folder:

```powershell
Copy-Item .env.example .env
```

If you already have a `.env`, do not overwrite it: copy the two missing `MAILMCP_TOKEN_...` lines from the example into it.

Run the two commands below in PowerShell 7: type `pwsh` first. In Windows PowerShell 5.1 they fail with "does not contain a method named".

Generate the encryption key:

```powershell
[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
```

Generate the signing key:

```powershell
[Security.Cryptography.RSA]::Create(2048).ExportPkcs8PrivateKeyPem()
```

Put the four values into `.env`, each between single quotes. The signing key keeps its line breaks, with one quote before `-----BEGIN` and one after the last dashes:

```
SEZNAM_OAUTH_CLIENT_ID='your client ID'
SEZNAM_OAUTH_CLIENT_SECRET='your client secret'
MAILMCP_TOKEN_ENCRYPTION_KEY='output of the first command'
MAILMCP_TOKEN_SIGNING_KEY='-----BEGIN PRIVATE KEY-----
...
-----END PRIVATE KEY-----'
```

A variable of the same name in your shell takes precedence over the file.

### 2. Start the server

```powershell
docker compose up --detach --build --force-recreate
```

Use the same command after changing the code or `.env`; `--force-recreate` is needed for a changed secret to reach the container. The server listens on `http://127.0.0.1:5080`, reachable from this computer only.

```powershell
docker compose logs      # errors at startup name the missing or invalid setting
docker compose down      # stop and remove the container
```

### 3. Connect Claude Code and sign in

In the folder where you want to use the mailbox:

```powershell
claude mcp add --transport http --client-id mail-mcp --callback-port 8765 mail-seznam http://127.0.0.1:5080/mcp
claude mcp login mail-seznam
```

A browser opens: confirm the consent page and sign in to Seznam. Then start `claude` and ask it to list your mail folders. You can also sign in from inside Claude Code with `/mcp`. The sign-in stays valid when the server is restarted.

`claude mcp add` registers the server for that folder only, so run the other `claude mcp` commands there too. Add `--scope user` to have it in all your projects. Instead of `add`, you can copy `.mcp.json.example` to `.mcp.json` in a project folder.

Use `127.0.0.1` in the address, not `localhost`: the server rejects other host names.

### Sign out

```powershell
claude mcp logout mail-seznam
```

Claude Code asks the server to revoke the access at Seznam and forgets its tokens. The server must be running for the access to be revoked.

## Claude Desktop extension

The extension runs the server on your computer and signs in from the chat. It does not need Docker or `.env`.

### Prerequisites

- Windows and Claude Desktop
- To build the package: .NET SDK 10.0.404 or a later 10.0, Node.js, and PowerShell 7 (`pwsh`)
- A Seznam OAuth client ID and client secret, with the redirect URI `http://127.0.0.1:47321/callback/` allowed in the Seznam client settings (with the trailing `/`)

### 1. Build the package

```powershell
pwsh packaging/mcpb/Build-Extension.ps1
```

This creates `artifacts/mcpb/mail-mcp.mcpb`. It contains no secrets.

### 2. Install

In Claude Desktop open Settings → Extensions (in some versions Settings → Desktop app → Extensions), choose **Advanced settings** → **Install Extension…** and pick the `.mcpb` file. Enter the Seznam client ID and client secret when asked. The tools are also available in the Code tab of Claude Desktop.

### 3. Sign in and out

Ask Claude to sign in to your mailbox. The `login` tool opens the sign-in page in your browser and you have 5 minutes to finish; then tell Claude you are done. Ask Claude to sign out to revoke the access and delete the stored token. The token is deleted even if Seznam could not be reached; `logout` then reports that the access could not be revoked.

The packaged (MSIX) Claude Desktop keeps the extension's data apart from other programs, so the token is under `%LOCALAPPDATA%\Packages\Claude_pzs8sxrjxfjjc\LocalCache\Local\MailMcp\`. Without that packaging it is under `%LOCALAPPDATA%\MailMcp\`.

### Update

Build the package again and install the new `.mcpb` file over the old one.

## Settings

The Docker setup needs the four secrets above. `MAILMCP_PROVIDER` selects the mail provider and defaults to `seznam`; `docker-compose.yml` passes no other setting to the container. The extension asks only for the client ID and secret.

The HTTP server also reads the variables below. To change one, add it to `environment` in `docker-compose.yml`; the commands above assume the defaults.

| Variable | Default |
|---|---|
| `MAILMCP_PUBLIC_URL` | `http://127.0.0.1:5080` (`https`, or `http` on a loopback address) |
| `MAILMCP_CLIENT_ID` | `mail-mcp`, the `--client-id` of `claude mcp add` |
| `MAILMCP_ALLOWED_REDIRECT_URIS` | `http://localhost:8765/callback`, which is why the callback port is 8765 |
| `MAILMCP_TOKEN_ENCRYPTION_KEY_PREVIOUS` | none; an earlier encryption key whose tokens are still accepted |

Both therefore use these limits:

| Limit | Value |
|---|---|
| Message body | 262144 bytes (`MAILMCP_MAX_BODY_BYTES`) |
| Attachment | 10485760 bytes (`MAILMCP_MAX_ATTACHMENT_BYTES`) |
| Search results per page | 100 (`MAILMCP_MAX_PAGE_SIZE`) |
| IMAP connect timeout | 15 seconds (`MAILMCP_IMAP_CONNECT_TIMEOUT_SECONDS`) |
| IMAP operation timeout | 60 seconds (`MAILMCP_IMAP_OPERATION_TIMEOUT_SECONDS`) |

## Tests

The integration tests run the real IMAP code against a local Dovecot server, so they need Docker and the .NET SDK. No mail account is used.

| Command | Runs |
|---|---|
| `dotnet test MailMcp.sln` | All tests |
| `dotnet test MailMcp.sln --filter "Category=Integration"` | Integration tests only |
| `dotnet test MailMcp.sln --filter "Category!=Integration"` | Everything else; Docker is not needed |

Without Docker the integration tests fail; they are not skipped. The first run downloads the Dovecot image and the Testcontainers cleanup image.

## Security notes

- The server only reads mail. It signs in with OAuth only; there are no app passwords.
- Never commit `.env`. It holds the secrets as plain text; it is ignored by git and left out of the Docker image. The image and the extension package contain no credentials.
- Logs never contain credentials or tokens.
- **HTTP server:**
  - It speaks plain HTTP and is published on `127.0.0.1` only. It rejects other host names and requests from other web pages. Do not expose it to a network.
  - It stores no tokens. The tokens it gives to Claude Code are encrypted and carry the Seznam tokens inside, so it cannot cancel a single one of them: signing out revokes the access at Seznam. A copy of a token stays usable until Seznam rejects it or it expires.
  - Revoking only an access token revokes only Seznam's access token; the sign-in can still be refreshed.
  - Changing either key signs you out. Keep the keys as private as the Seznam client secret.
- **Extension:** the refresh token is stored in a file on your computer, protected with Windows DPAPI for your user account.

## Troubleshooting

- **The container stops right after starting:** run `docker compose logs`.
- **Seznam rejects the sign-in:** check that the redirect URI for your setup is allowed exactly, with the trailing `/`.
- **You have to sign in again in Claude Code:** this happens after about 14 days without use, after either key was changed, or after Seznam revoked the access.
- **"Could not listen for the sign-in response on the redirect address" (extension):** something else uses port 47321.
