using System.Text;
using LearnHubAI.Application.Abstractions.Documents;
using LearnHubAI.Application.Features.Documents;

namespace LearnHubAI.Infrastructure.Documents;

public sealed class PlainTextDocumentTextExtractor : IDocumentTextExtractor
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public bool Supports(string extension) => extension is ".txt" or ".md";

    public IReadOnlyList<ExtractedPage> Extract(byte[] bytes, DocumentOptions options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string text;
        try { text = StrictUtf8.GetString(bytes); }
        catch (DecoderFallbackException) { throw new DocumentInputException("The text file must use UTF-8 encoding."); }
        text = text.TrimStart('\uFEFF');
        if (text.Any(c => c == '\0' || (char.IsControl(c) && c is not '\r' and not '\n' and not '\t')))
            throw new DocumentInputException("The text file contains binary or unsupported control characters.");
        if (text.Length > options.MaxExtractedCharacters) throw new DocumentInputException("The document exceeds the extracted text limit.");
        return [new ExtractedPage(1, text)];
    }
}
