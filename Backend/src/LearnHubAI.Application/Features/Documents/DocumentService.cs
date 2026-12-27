using LearnHubAI.Application.Abstractions.Documents;
using LearnHubAI.Domain.Entities;
using Microsoft.Extensions.Options;
using System.Text;

namespace LearnHubAI.Application.Features.Documents;

public sealed class DocumentService(IDocumentStore store, IEnumerable<IDocumentTextExtractor> extractors, DocumentExtractionGate gate, IOptions<DocumentOptions> options)
{
    private readonly DocumentOptions settings = options.Value;

    public async Task<DocumentSummaryDto> UploadAsync(Guid userId, string fileName, string contentType, byte[] bytes, CancellationToken cancellationToken)
    {
        if (userId == Guid.Empty) throw new DocumentInputException("A valid user is required.");
        if (bytes.Length == 0) throw new DocumentInputException("The file is empty.");
        if (bytes.LongLength > settings.MaxFileBytes) throw new DocumentInputException("The file exceeds the upload limit.");
        var safeName = SanitizeName(fileName);
        var extension = Path.GetExtension(safeName).ToLowerInvariant();
        var canonicalType = ValidateType(extension, contentType);
        var extractor = extractors.SingleOrDefault(x => x.Supports(extension));
        if (extractor is null) throw new DocumentInputException("The file type is unsupported.");

        using var slot = await gate.EnterAsync(cancellationToken);
        var extractedPages = await Task.Run(() => extractor.Extract(bytes, settings, cancellationToken), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var pages = extractedPages.Select(page => new ExtractedPage(page.PageNumber, CleanDatabaseText(page.Content))).ToArray();
        if (pages.Length == 0 || pages.All(x => string.IsNullOrWhiteSpace(x.Content)))
            throw new DocumentInputException("The file contains no extractable text. Scanned PDFs require OCR, which is not supported.");
        if (pages.Length > settings.MaxPages || pages.Sum(x => (long)x.Content.Length) > settings.MaxExtractedCharacters)
            throw new DocumentInputException("The document exceeds extraction limits.");

        var document = new Document(Guid.NewGuid(), userId, safeName, canonicalType, bytes.LongLength, DateTimeOffset.UtcNow);
        foreach (var page in pages) document.Pages.Add(new DocumentPage(Guid.NewGuid(), document.Id, page.PageNumber, page.Content));
        await store.SaveAsync(document, cancellationToken);
        return ToSummary(document);
    }

    public Task<IReadOnlyList<DocumentSummaryDto>> ListAsync(Guid userId, CancellationToken cancellationToken) => store.ListAsync(userId, settings.MaxListItems, cancellationToken);

    public async Task<DocumentDetailsDto?> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        var document = await store.GetAsync(userId, id, cancellationToken);
        return document is null ? null : new(document.Id, document.FileName, document.ContentType, document.SizeBytes,
            document.Status.ToString().ToLowerInvariant(), document.Pages.Count, document.CreatedAt,
            document.Pages.OrderBy(x => x.PageNumber).Select(x => new DocumentPageDto(x.PageNumber, x.Content)).ToArray());
    }

    public Task<bool> DeleteAsync(Guid userId, Guid id, CancellationToken cancellationToken) => store.DeleteAsync(userId, id, cancellationToken);

    private static DocumentSummaryDto ToSummary(Document document) => new(document.Id, document.FileName, document.ContentType,
        document.SizeBytes, document.Status.ToString().ToLowerInvariant(), document.Pages.Count, document.CreatedAt);

    private static string SanitizeName(string name)
    {
        var leaf = name.Replace('\\', '/').Split('/').LastOrDefault() ?? "";
        var cleaned = new string(leaf.Where(c => !char.IsControl(c) && c != '<' && c != '>' && c != ':' && c != '"' && c != '|' && c != '?' && c != '*').ToArray()).Trim().Trim('.');
        if (cleaned.Length == 0 || cleaned.Length > 255) throw new DocumentInputException("The file name is invalid.");
        return cleaned;
    }

    private static string ValidateType(string extension, string contentType)
    {
        var normalized = contentType.Split(';', 2)[0].Trim().ToLowerInvariant();
        return extension switch
        {
            ".pdf" when normalized == "application/pdf" => "application/pdf",
            ".txt" when normalized == "text/plain" => "text/plain",
            ".md" when normalized is "text/markdown" or "text/plain" => "text/markdown",
            _ => throw new DocumentInputException("The file extension and content type are unsupported or do not match.")
        };
    }

    private static string CleanDatabaseText(string content)
    {
        var cleaned = new StringBuilder(content.Length);
        for (var i = 0; i < content.Length; i++)
        {
            var current = content[i];
            if (char.IsControl(current) && current is not '\r' and not '\n' and not '\t') continue;
            if (char.IsHighSurrogate(current))
            {
                if (i + 1 < content.Length && char.IsLowSurrogate(content[i + 1]))
                    cleaned.Append(current).Append(content[++i]);
                else cleaned.Append('\uFFFD');
            }
            else if (char.IsLowSurrogate(current)) cleaned.Append('\uFFFD');
            else cleaned.Append(current);
        }
        return cleaned.ToString().Trim();
    }
}
