# MailMcp

A local, strictly read-only [MCP](https://modelcontextprotocol.io) server that gives an AI client (primarily Claude Code) access to a mailbox over IMAP. It talks to the client over stdio and signs in to the mail provider with OAuth. Seznam is the first supported provider.

## Tools

| Tool | What it does |
|---|---|
| `list_folders` | Lists the mailbox folders with their display and full names. |
| `search_emails` | Searches one folder by sender, recipient, subject, text, date range or unread state and returns one page of message metadata, newest first. |
| `read_email` | Reads one message: headers, decoded plain-text and HTML bodies (capped by the body limit) and attachment metadata. |
| `get_attachment` | Downloads one attachment inline as Base64, rejecting attachments above the size limit. |

All tools are read-only: messages are never marked as read, moved, changed or deleted, and nothing is written to disk except the OAuth token file.

## Security notes

- The server only reads mail. It never changes flags, moves or deletes messages.
- It signs in with OAuth only. There are no app passwords.
- The OAuth client ID and secret come only from environment variables (`.env`). The refresh token is stored only in the token directory (`/data` in the container).
- `.env` is ignored by git and excluded from the Docker build context. Never commit it. The image contains no credentials.
- Logs go to stderr and never contain credentials or tokens; stdout carries only MCP protocol messages.

## Run with Docker

### Prerequisites

- Docker
- A Seznam OAuth client ID and client secret, with the redirect URI `http://127.0.0.1:47321/callback/` allowed in the Seznam client settings

### 1. Build the image

```
docker build -t mail-mcp .
```

### 2. Configure

```
cp .env.example .env
```

Fill in `SEZNAM_OAUTH_CLIENT_ID` and `SEZNAM_OAUTH_CLIENT_SECRET` in `.env`. Use one `KEY=value` per line, without quotes (`docker --env-file` does not strip them).

The other variables are optional. Uncomment one only to change its default; an empty value for a numeric limit is rejected.

| Variable | Default | Allowed range |
|---|---|---|
| `SEZNAM_OAUTH_CLIENT_ID` | required | |
| `SEZNAM_OAUTH_CLIENT_SECRET` | required | |
| `MAILMCP_PROVIDER` | `seznam` (or pass `--provider seznam`) | |
| `MAILMCP_MAX_BODY_BYTES` | `262144` | 1 to 4194304 |
| `MAILMCP_MAX_ATTACHMENT_BYTES` | `10485760` | 1 to 52428800 |
| `MAILMCP_MAX_PAGE_SIZE` | `100` | 1 to 500 |
| `MAILMCP_IMAP_CONNECT_TIMEOUT_SECONDS` | `15` | 1 to 120 |
| `MAILMCP_IMAP_OPERATION_TIMEOUT_SECONDS` | `60` | 1 to 600 |

Do not set `MAILMCP_OAUTH_LISTEN_ADDRESS` for Docker. The image sets it to `0.0.0.0` so the published login port works, and a value in `.env` would override it.

### 3. Sign in once

```
docker run --rm -p 127.0.0.1:47321:47321 --env-file .env -v mail-mcp-data:/data mail-mcp login --provider seznam
```

`login` must be the first argument. The sign-in URL is printed to stderr; open it in your browser. After you approve access, the browser is redirected to `http://127.0.0.1:47321/callback/`, which reaches the container through the published port, and the refresh token is saved in the `mail-mcp-data` volume. The port is published only for this command.

### 4. Run the server

```
docker run -i --rm --env-file .env -v mail-mcp-data:/data mail-mcp --provider seznam
```

The server speaks MCP over stdio and exits when stdin closes. You normally do not run it by hand; Claude Code starts it.

### 5. Connect Claude Code

```
cp .mcp.json.example .mcp.json
```

Run Claude Code from the directory that contains `.env` and `.mcp.json`: the relative `--env-file .env` is resolved against Claude Code's working directory.

### 6. Verify

In Claude Code, run `/mcp` and check that `mail-seznam` is connected and lists the four tools. From a terminal, `claude mcp list` shows the configured servers and their status. Then ask Claude to list your mail folders.

## Troubleshooting

- **"Not signed in" or authentication refused:** run the `login` command from step 3 again.
- **Server fails to connect in Claude Code:** check that the image `mail-mcp` exists (`docker images mail-mcp`), that `.env` exists in Claude Code's working directory, and run the command from step 4 manually to read the error on stderr.
- **Login callback is not reached:** make sure nothing else uses port 47321, the redirect URI above is allowed in the Seznam client, and `MAILMCP_OAUTH_LISTEN_ADDRESS` is not set in `.env`.
- **Permission error writing the token on an old volume:** a volume created by an earlier image may be root-owned. Remove it with `docker volume rm mail-mcp-data` and sign in again. This only deletes the stored token.
