FROM mcr.microsoft.com/dotnet/sdk:10.0.404 AS build
WORKDIR /source

COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/MailMcp/MailMcp.csproj src/MailMcp/
COPY src/MailMcp.Email/MailMcp.Email.csproj src/MailMcp.Email/
COPY src/MailMcp.Email.Seznam/MailMcp.Email.Seznam.csproj src/MailMcp.Email.Seznam/
COPY src/MailMcp.Tools/MailMcp.Tools.csproj src/MailMcp.Tools/
RUN dotnet restore src/MailMcp/MailMcp.csproj

COPY src/MailMcp src/MailMcp
COPY src/MailMcp.Email src/MailMcp.Email
COPY src/MailMcp.Email.Seznam src/MailMcp.Email.Seznam
COPY src/MailMcp.Tools src/MailMcp.Tools
RUN dotnet publish src/MailMcp -c Release -o /app --no-restore /p:UseAppHost=false
RUN mkdir /data

FROM mcr.microsoft.com/dotnet/runtime:10.0-noble-chiseled
COPY --from=build /app /app
COPY --from=build --chown=1654:1654 /data /data
ENV XDG_DATA_HOME=/data \
    MAILMCP_OAUTH_LISTEN_ADDRESS=0.0.0.0
USER 1654
WORKDIR /app
ENTRYPOINT ["dotnet", "MailMcp.dll"]
