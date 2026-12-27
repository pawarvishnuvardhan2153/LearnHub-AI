using System.Text;
using LearnHubAI.Application.Abstractions.Documents;
using LearnHubAI.Application.Features.Documents;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace LearnHubAI.Infrastructure.Documents;

public sealed class PdfDocumentTextExtractor : IDocumentTextExtractor
{
    public bool Supports(string extension) => extension == ".pdf";

    public IReadOnlyList<ExtractedPage> Extract(byte[] bytes, DocumentOptions options, CancellationToken cancellationToken)
    {
        if (bytes.Length < 5 || Encoding.ASCII.GetString(bytes, 0, 5) != "%PDF-")
            throw new DocumentInputException("The PDF signature is invalid.");
        try
        {
            using var pdf = PdfDocument.Open(bytes);
            if (pdf.NumberOfPages > options.MaxPages) throw new DocumentInputException("The PDF has too many pages.");
            var pages = new List<ExtractedPage>(pdf.NumberOfPages);
            var totalCharacters = 0L;
            for (var pageNumber = 1; pageNumber <= pdf.NumberOfPages; pageNumber++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var page = pdf.GetPage(pageNumber);
                var content = ContentOrderTextExtractor.GetText(page).Trim();
                totalCharacters += content.Length;
                if (totalCharacters > options.MaxExtractedCharacters) throw new DocumentInputException("The document exceeds the extracted text limit.");
                pages.Add(new ExtractedPage(pageNumber, content));
            }
            return pages;
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not OutOfMemoryException and not DocumentInputException)
        {
            throw new DocumentInputException("The PDF is malformed, encrypted, or cannot be read.");
        }
    }
}
