FROM mcr.microsoft.com/dotnet/sdk:10.0.404 AS build
WORKDIR /source

COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/MailMcp.Http/MailMcp.Http.csproj src/MailMcp.Http/
COPY src/MailMcp.Email/MailMcp.Email.csproj src/MailMcp.Email/
COPY src/MailMcp.Email.Gmail/MailMcp.Email.Gmail.csproj src/MailMcp.Email.Gmail/
COPY src/MailMcp.Email.Seznam/MailMcp.Email.Seznam.csproj src/MailMcp.Email.Seznam/
COPY src/MailMcp.Tools/MailMcp.Tools.csproj src/MailMcp.Tools/
RUN dotnet restore src/MailMcp.Http/MailMcp.Http.csproj

COPY src/MailMcp.Http src/MailMcp.Http
COPY src/MailMcp.Email src/MailMcp.Email
COPY src/MailMcp.Email.Gmail src/MailMcp.Email.Gmail
COPY src/MailMcp.Email.Seznam src/MailMcp.Email.Seznam
COPY src/MailMcp.Tools src/MailMcp.Tools
RUN dotnet publish src/MailMcp.Http -c Release -o /app --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled
COPY --from=build /app /app
# All interfaces inside the container; what the host exposes is decided by the published port.
ENV ASPNETCORE_URLS=http://0.0.0.0:5080
EXPOSE 5080
USER 1654
WORKDIR /app
ENTRYPOINT ["dotnet", "MailMcp.Http.dll"]
