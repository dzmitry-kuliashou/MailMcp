# Builds artifacts/mcpb/mail-mcp.mcpb, the Claude Desktop extension. Needs the .NET SDK and Node.js.
$ErrorActionPreference = 'Stop'

$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$output = Join-Path $root 'artifacts/mcpb'
$stage = Join-Path $output 'stage'
$package = Join-Path $output 'mail-mcp.mcpb'

# The staging folder holds only this script's output; stale files in it would end up in the package.
if (Test-Path $stage) {
    Remove-Item $stage -Recurse -Force
}
New-Item -ItemType Directory -Force $stage | Out-Null

dotnet publish (Join-Path $root 'src/MailMcp/MailMcp.csproj') `
    --configuration Release `
    --runtime win-x64 `
    --self-contained `
    --output (Join-Path $stage 'server') `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=none
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }

Copy-Item (Join-Path $PSScriptRoot 'manifest.json') $stage

npx --yes '@anthropic-ai/mcpb@2.1.2' pack $stage $package
if ($LASTEXITCODE -ne 0) { throw 'mcpb pack failed.' }

Write-Host "Extension created: $package"
