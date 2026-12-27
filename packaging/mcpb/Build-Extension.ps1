# Builds the Claude Desktop extensions, one per provider, in artifacts/mcpb. Needs the .NET SDK and Node.js.
$ErrorActionPreference = 'Stop'

$root = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path
$output = Join-Path $root 'artifacts/mcpb'
$stage = Join-Path $output 'stage'
$published = Join-Path $stage 'publish'
$packages = @(
    @{ Name = 'mail-mcp-seznam'; Manifest = 'manifest.json' }
    @{ Name = 'mail-mcp-gmail'; Manifest = 'manifest.gmail.json' }
)

# The staging folder holds only this script's output; stale files in it would end up in a package.
if (Test-Path $stage) {
    Remove-Item $stage -Recurse -Force
}
New-Item -ItemType Directory -Force $stage | Out-Null

dotnet publish (Join-Path $root 'src/MailMcp/MailMcp.csproj') `
    --configuration Release `
    --runtime win-x64 `
    --self-contained `
    --output $published `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=none
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed.' }

foreach ($extension in $packages) {
    $folder = Join-Path $stage $extension.Name
    New-Item -ItemType Directory -Force $folder | Out-Null
    Copy-Item $published (Join-Path $folder 'server') -Recurse
    Copy-Item (Join-Path $PSScriptRoot $extension.Manifest) (Join-Path $folder 'manifest.json')

    $package = Join-Path $output "$($extension.Name).mcpb"
    npx --yes '@anthropic-ai/mcpb@2.1.2' pack $folder $package
    if ($LASTEXITCODE -ne 0) { throw "mcpb pack failed for $($extension.Name)." }

    Write-Host "Extension created: $package"
}
