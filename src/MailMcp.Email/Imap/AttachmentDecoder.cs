using MimeKit;
using MimeKit.Encodings;

namespace MailMcp.Email.Imap;

internal static class AttachmentDecoder
{
    private const int ReadChunkBytes = 81920;

    // Returns null when the decoded size exceeds maxBytes; no partial content is returned.
    public static async Task<byte[]?> DecodeAsync(
        Stream source,
        ContentEncoding encoding,
        int maxBytes,
        CancellationToken cancellationToken)
    {
        var decoder = CreateDecoder(encoding);
        var result = new MemoryStream();
        var input = new byte[ReadChunkBytes];
        var output = decoder is null ? input : new byte[decoder.EstimateOutputLength(ReadChunkBytes)];

        while (true)
        {
            var read = await source.ReadAsync(input.AsMemory(0, ReadChunkBytes), cancellationToken);
            if (read == 0)
            {
                return result.ToArray();
            }

            var decoded = decoder?.Decode(input, 0, read, output) ?? read;
            if (result.Length + decoded > maxBytes)
            {
                return null;
            }

            await result.WriteAsync(output.AsMemory(0, decoded), cancellationToken);
        }
    }

    private static IMimeDecoder? CreateDecoder(ContentEncoding encoding) => encoding switch
    {
        ContentEncoding.Base64 => new Base64Decoder(),
        ContentEncoding.QuotedPrintable => new QuotedPrintableDecoder(),
        ContentEncoding.UUEncode => new UUDecoder(),
        _ => null,
    };
}
