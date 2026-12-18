using System.Security.Cryptography;
using System.Text;

namespace MailMcp.Email.OAuth;

public sealed record PkceChallenge(string Verifier, string Challenge);

public static class Pkce
{
    public static PkceChallenge Create() => FromVerifier(Base64Url(RandomNumberGenerator.GetBytes(32)));

    public static PkceChallenge FromVerifier(string verifier) =>
        new(verifier, Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(verifier))));

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}
