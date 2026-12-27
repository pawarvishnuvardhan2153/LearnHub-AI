using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LearnHubAI.Application.Abstractions.Documents;
using LearnHubAI.Application.Abstractions.Semantic;
using LearnHubAI.Application.Features.Documents;
using LearnHubAI.Domain.Entities;
using LearnHubAI.Infrastructure.Documents;
using LearnHubAI.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace LearnHubAI.UnitTests;

public sealed class DocumentsIntegrationTests
{
    private const string Password = "ExampleStrongPassword1!";

    [Fact]
    public void PdfFixtureExtractsPageText()
    {
        var pages = new PdfDocumentTextExtractor().Extract(PdfFixture(), new DocumentOptions(), CancellationToken.None);
        Assert.Single(pages);
        Assert.Equal(1, pages[0].PageNumber);
        Assert.Contains("Learning notes", pages[0].Content);
    }

    [Fact]
    public async Task UploadValidationAndOwnerScopedCrud()
    {
        await using var app = new TestApp();
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        await app.InitializeAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Upload(client, null, "a.txt", "text/plain", "hello"u8.ToArray())).StatusCode);
        var a = await RegisterAndLogin(client, "doc-a@example.com");
        var b = await RegisterAndLogin(client, "doc-b@example.com");
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(client, a, "empty.txt", "text/plain", [])).StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await Upload(client, a, "large.txt", "text/plain", new byte[5 * 1024 * 1024 + 1])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(client, a, "image.png", "image/png", "image"u8.ToArray())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(client, a, "bad.pdf", "application/pdf", "%PDF-broken"u8.ToArray())).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await Upload(client, a, "fake.txt", "text/plain", [0, 1, 2])).StatusCode);

        var txt = await Upload(client, a, "..\\..\\notes.txt", "text/plain", "ASP.NET Core notes"u8.ToArray());
        Assert.Equal(HttpStatusCode.Created, txt.StatusCode);
        var txtJson = (await txt.Content.ReadFromJsonAsync<JsonElement>());
        var txtId = txtJson.GetProperty("id").GetGuid();
        Assert.Equal("notes.txt", txtJson.GetProperty("fileName").GetString());
        Assert.Equal("ready", txtJson.GetProperty("status").GetString());
        Assert.Equal(1, txtJson.GetProperty("pageCount").GetInt32());
        var markdown = await Upload(client, b, "notes.md", "text/markdown", "# Markdown lesson"u8.ToArray());
        Assert.Equal(HttpStatusCode.Created, markdown.StatusCode);
        var pdf = await Upload(client, a, "lesson.pdf", "application/pdf", PdfFixture());
        Assert.Equal(HttpStatusCode.Created, pdf.StatusCode);

        var listA = await Send(client, HttpMethod.Get, "/api/documents", a);
        var itemsA = await listA.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(2, itemsA.GetArrayLength());
        Assert.Equal(HttpStatusCode.NotFound, (await Send(client, HttpMethod.Get, $"/api/documents/{txtId}", b)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(client, HttpMethod.Delete, $"/api/documents/{txtId}", b)).StatusCode);
        var detail = await Send(client, HttpMethod.Get, $"/api/documents/{txtId}", a);
        Assert.Equal("ASP.NET Core notes", (await detail.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("pages")[0].GetProperty("content").GetString());
        Assert.Equal(HttpStatusCode.NoContent, (await Send(client, HttpMethod.Delete, $"/api/documents/{txtId}", a)).StatusCode);
        using var scope = app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.Documents.AnyAsync(x => x.Id == txtId));
        Assert.False(await db.DocumentPages.AnyAsync(x => x.DocumentId == txtId));
    }

    [Fact]
    public async Task MemoriesAreOwnerScopedAndOptIn()
    {
        await using var app = new TestApp();
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        await app.InitializeAsync();
        var owner = await RegisterAndLogin(client, "memory-owner@example.com");
        var other = await RegisterAndLogin(client, "memory-other@example.com");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/memories")).StatusCode);
        using var create = new HttpRequestMessage(HttpMethod.Post, "/api/memories") { Content = JsonContent.Create(new { content = "I prefer C# examples", category = "preference" }) };
        create.Headers.Authorization = new AuthenticationHeaderValue("Bearer", owner);
        var created = await client.SendAsync(create);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using (var scope = app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var userId = await db.Users.Where(x => x.Email == "memory-owner@example.com").Select(x => x.Id).SingleAsync();
            var now = DateTimeOffset.UtcNow;
            db.UserMemories.AddRange(Enumerable.Range(1, 99).Select(i => new UserMemory(Guid.NewGuid(), userId,
                $"Learning preference {i}", $"LEARNING PREFERENCE {i}", MemoryCategory.Preference, now.AddSeconds(i))));
            await db.SaveChangesAsync();
        }
        var ownList = await Send(client, HttpMethod.Get, "/api/memories", owner);
        Assert.Equal(100, (await ownList.Content.ReadFromJsonAsync<JsonElement>()).GetArrayLength());
        using var overLimit = new HttpRequestMessage(HttpMethod.Post, "/api/memories")
        { Content = JsonContent.Create(new { content = "A further memory", category = "preference" }) };
        overLimit.Headers.Authorization = new AuthenticationHeaderValue("Bearer", owner);
        Assert.Equal(HttpStatusCode.Conflict, (await client.SendAsync(overLimit)).StatusCode);
        var otherList = await Send(client, HttpMethod.Get, "/api/memories", other);
        Assert.Empty((await otherList.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, (await Send(client, HttpMethod.Delete, $"/api/memories/{id}", other)).StatusCode);
        var settings = await Send(client, HttpMethod.Get, "/api/memories/settings", owner);
        Assert.False((await settings.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("enabled").GetBoolean());
        using var duplicate = new HttpRequestMessage(HttpMethod.Post, "/api/memories") { Content = JsonContent.Create(new { content = "I prefer C# examples", category = "preference" }) };
        duplicate.Headers.Authorization = new AuthenticationHeaderValue("Bearer", owner);
        Assert.Equal(HttpStatusCode.Conflict, (await client.SendAsync(duplicate)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Send(client, HttpMethod.Delete, $"/api/memories/{id}", owner)).StatusCode);
    }

    [Fact]
    public async Task SemanticEndpointsRequireJwtAndFilterByOwner()
    {
        await using var app = new TestApp(fakeEmbedding: true);
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        await app.InitializeAsync();
        var owner = await RegisterAndLogin(client, "semantic-owner@example.com");
        var other = await RegisterAndLogin(client, "semantic-other@example.com");
        var uploaded = await Upload(client, owner, "lesson.txt", "text/plain", "apple learning notes"u8.ToArray());
        var id = (await uploaded.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync($"/api/documents/{id}/index", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/search/semantic", new { query = "apple" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(client, HttpMethod.Post, $"/api/documents/{id}/index", other)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Send(client, HttpMethod.Get, $"/api/documents/{id}/index-status", other)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Send(client, HttpMethod.Post, $"/api/documents/{id}/index", owner)).StatusCode);
        var status = await Send(client, HttpMethod.Get, $"/api/documents/{id}/index-status", owner);
        Assert.Equal("indexed", (await status.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("status").GetString());
        async Task<HttpResponseMessage> Search(string jwt)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/search/semantic") { Content = JsonContent.Create(new { query = "apple", topK = 5 }) };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
            return await client.SendAsync(request);
        }
        var ownResults = await Search(owner);
        Assert.Single((await ownResults.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("results").EnumerateArray());
        var otherResults = await Search(other);
        Assert.Empty((await otherResults.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("results").EnumerateArray());
    }

    [Fact]
    public async Task DatabaseFailureReturnsSafeProblem()
    {
        await using var app = new TestApp(failStorage: true);
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        await app.InitializeAsync();
        var jwt = await RegisterAndLogin(client, "db-failure@example.com");
        var response = await Upload(client, jwt, "notes.txt", "text/plain", "valid content"u8.ToArray());
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.DoesNotContain("valid content", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task CancellationStopsBeforePersistence()
    {
        var store = new MemoryDocumentStore();
        var options = new DocumentOptions();
        using var gate = new DocumentExtractionGate(options);
        var service = new DocumentService(store, [new PlainTextDocumentTextExtractor()], gate, Options.Create(options));
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.UploadAsync(Guid.NewGuid(), "notes.txt", "text/plain", "lesson"u8.ToArray(), cancelled.Token));
        Assert.False(store.Saved);
    }

    [Fact]
    public async Task CleansPdfControlCharactersBeforeSavingToPostgreSqlText()
    {
        var store = new MemoryDocumentStore();
        var options = new DocumentOptions();
        using var gate = new DocumentExtractionGate(options);
        var service = new DocumentService(store, [new StubPdfExtractor("Learn\0ing\u0001 notes")], gate, Options.Create(options));

        await service.UploadAsync(Guid.NewGuid(), "lesson.pdf", "application/pdf", "%PDF-"u8.ToArray(), CancellationToken.None);

        Assert.Equal("Learning notes", Assert.Single(store.SavedDocument!.Pages).Content);
    }

    [Fact]
    public async Task RejectsPdfWithOnlyUnusableControlCharacters()
    {
        var store = new MemoryDocumentStore();
        var options = new DocumentOptions();
        using var gate = new DocumentExtractionGate(options);
        var service = new DocumentService(store, [new StubPdfExtractor("\0\u0001")], gate, Options.Create(options));

        await Assert.ThrowsAsync<DocumentInputException>(() => service.UploadAsync(Guid.NewGuid(), "lesson.pdf", "application/pdf", "%PDF-"u8.ToArray(), CancellationToken.None));

        Assert.False(store.Saved);
    }

    private static byte[] PdfFixture()
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(PageSize.A4);
        page.AddText("Learning notes", 12, new PdfPoint(25, 700), font);
        return builder.Build();
    }

    private static async Task<HttpResponseMessage> Upload(HttpClient client, string? jwt, string fileName, string contentType, byte[] bytes)
    {
        using var form = new MultipartFormDataContent();
        using var part = new ByteArrayContent(bytes);
        part.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(part, "file", fileName);
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/documents") { Content = form };
        if (jwt is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> Send(HttpClient client, HttpMethod method, string path, string jwt)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", jwt);
        return await client.SendAsync(request);
    }

    private static async Task<string> RegisterAndLogin(HttpClient client, string email)
    {
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/auth/register", new { email, password = Password })).StatusCode);
        var csrfResponse = await client.GetAsync("/api/auth/csrf");
        var csrf = (await csrfResponse.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("requestToken").GetString();
        var csrfCookie = csrfResponse.Headers.GetValues("Set-Cookie").Select(x => x.Split(';')[0]).Single(x => x.StartsWith("lhai.csrf="));
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login") { Content = JsonContent.Create(new { email, password = Password }) };
        request.Headers.Add("Cookie", csrfCookie);
        request.Headers.Add("X-CSRF-TOKEN", csrf);
        var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
    }

    private sealed class MemoryDocumentStore : IDocumentStore
    {
        public bool Saved { get; private set; }
        public Document? SavedDocument { get; private set; }
        public Task SaveAsync(Document document, CancellationToken cancellationToken) { Saved = true; SavedDocument = document; return Task.CompletedTask; }
        public Task<IReadOnlyList<DocumentSummaryDto>> ListAsync(Guid userId, int maxItems, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<DocumentSummaryDto>>([]);
        public Task<Document?> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken) => Task.FromResult<Document?>(null);
        public Task<bool> DeleteAsync(Guid userId, Guid id, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class StubPdfExtractor(string content) : IDocumentTextExtractor
    {
        public bool Supports(string extension) => extension == ".pdf";
        public IReadOnlyList<ExtractedPage> Extract(byte[] bytes, DocumentOptions options, CancellationToken cancellationToken) => [new ExtractedPage(1, content)];
    }

    private sealed class FailingDocumentStore : IDocumentStore
    {
        public Task SaveAsync(Document document, CancellationToken cancellationToken) => throw new DbUpdateException("Storage unavailable.");
        public Task<IReadOnlyList<DocumentSummaryDto>> ListAsync(Guid userId, int maxItems, CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<DocumentSummaryDto>>([]);
        public Task<Document?> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken) => Task.FromResult<Document?>(null);
        public Task<bool> DeleteAsync(Guid userId, Guid id, CancellationToken cancellationToken) => Task.FromResult(false);
    }

    private sealed class FakeEmbeddingService : IEmbeddingService
    {
        public string ModelId => "test-model";
        public int Dimensions => 384;
        public int MaxInputTokens => 256;
        public int CountTokens(string text) => text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length + 2;
        public Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken)
        {
            var vector = new float[384];
            vector[0] = 1;
            return Task.FromResult(vector);
        }
    }

    private sealed class TestApp(bool failStorage = false, bool fakeEmbedding = false) : WebApplicationFactory<Program>, IAsyncDisposable
    {
        private readonly SqliteConnection connection = new("Data Source=:memory:");

        static TestApp()
        {
            Environment.SetEnvironmentVariable("Jwt__Issuer", "test-issuer");
            Environment.SetEnvironmentVariable("Jwt__Audience", "test-audience");
            Environment.SetEnvironmentVariable("Jwt__SigningKey", "TestSigningKeyAtLeast32BytesLongForIntegrationTests!");
            Environment.SetEnvironmentVariable("LEARNHUB_SKIP_STARTUP_RECOVERY", "1");
            Environment.SetEnvironmentVariable("ChatProvider__Mode", "Mock");
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            connection.Open();
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Diagnostics:SkipStartupRecovery"] = "true", ["ChatProvider:Mode"] = "Mock"
            }));
            builder.ConfigureTestServices(services =>
            {
                services.AddDataProtection().UseEphemeralDataProtectionProvider();
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
                services.AddDbContext<AppDbContext>(o => o.UseSqlite(connection));
                if (failStorage) { services.RemoveAll<IDocumentStore>(); services.AddScoped<IDocumentStore, FailingDocumentStore>(); }
                if (fakeEmbedding) { services.RemoveAll<IEmbeddingService>(); services.AddSingleton<IEmbeddingService, FakeEmbeddingService>(); }
            });
        }

        public async Task InitializeAsync()
        {
            using var scope = Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.EnsureCreatedAsync();
        }

        public new async ValueTask DisposeAsync()
        {
            base.Dispose();
            await connection.DisposeAsync();
        }
    }
}
