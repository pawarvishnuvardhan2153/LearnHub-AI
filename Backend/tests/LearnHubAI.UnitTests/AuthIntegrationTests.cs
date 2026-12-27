using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using LearnHubAI.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http;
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
using Microsoft.IdentityModel.Tokens;

namespace LearnHubAI.UnitTests;

public sealed class AuthIntegrationTests
{
    private const string Password = "ExampleStrongPassword1!";

    [Fact]
    public async Task LegacyChatEndpointRequiresAuthentication()
    {
        await using var app = new TestApp();
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        await app.InitializeAsync();
        var response = await client.PostAsJsonAsync("/api/chat/stream", new
        {
            messages = new[] { new { role = "user", content = "hello" } }
        });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task AntiforgeryCookieIsSecureOutsideDevelopment()
    {
        await using var app = new TestApp("Production");
        var options = app.Services.GetRequiredService<IOptions<AntiforgeryOptions>>().Value;
        Assert.Equal(CookieSecurePolicy.Always, options.Cookie.SecurePolicy);
    }

    [Fact]
    public async Task RegistrationPasswordAndDuplicateEmail()
    {
        await using var app = new TestApp();
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        await app.InitializeAsync();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/register", new { email = "a@example.com", password = "weak" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await client.PostAsJsonAsync("/api/auth/register", new { email = "a@example.com", password = Password })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/register", new { email = "A@EXAMPLE.COM", password = Password })).StatusCode);
    }

    [Fact]
    public async Task LoginCsrfRefreshReuseLogoutAndJwtValidation()
    {
        await using var app = new TestApp();
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        await app.InitializeAsync();
        await client.PostAsJsonAsync("/api/auth/register", new { email = "a@example.com", password = Password });
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/login", new { email = "a@example.com", password = Password })).StatusCode);
        var csrf = await GetCsrf(client);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post(client, "/api/auth/login", new { email = "a@example.com", password = "wrong" }, csrf)).StatusCode);
        var login = await Post(client, "/api/auth/login", new { email = "a@example.com", password = Password }, csrf);
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var access = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString();
        var firstCookie = Cookie(login, "lhai.refresh");
        using var me = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        me.Headers.Authorization = new AuthenticationHeaderValue("Bearer", access);
        Assert.Equal(HttpStatusCode.OK, (await client.SendAsync(me)).StatusCode);
        using var badJwt = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        badJwt.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "invalid.jwt.token");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(badJwt)).StatusCode);
        var expired = new JwtSecurityToken("test-issuer", "test-audience", [new Claim("sub", Guid.NewGuid().ToString())],
            DateTime.UtcNow.AddHours(-1), DateTime.UtcNow.AddMinutes(-1),
            new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes("TestSigningKeyAtLeast32BytesLongForIntegrationTests!")), SecurityAlgorithms.HmacSha256));
        using var expiredRequest = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        expiredRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(expired));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(expiredRequest)).StatusCode);
        var rotated = await Post(client, "/api/auth/refresh", null, csrf, firstCookie);
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        var secondCookie = Cookie(rotated, "lhai.refresh");
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post(client, "/api/auth/refresh", null, csrf, firstCookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post(client, "/api/auth/refresh", null, csrf, secondCookie)).StatusCode);
        var loginAgain = await Post(client, "/api/auth/login", new { email = "a@example.com", password = Password }, csrf);
        var currentCookie = Cookie(loginAgain, "lhai.refresh");
        Assert.Equal(HttpStatusCode.NoContent, (await Post(client, "/api/auth/logout", null, csrf, currentCookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Post(client, "/api/auth/refresh", null, csrf, currentCookie)).StatusCode);
    }

    [Fact]
    public async Task ConversationsRequireOwnerIncludingStream()
    {
        await using var app = new TestApp();
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        await app.InitializeAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/conversations")).StatusCode);
        var a = await RegisterAndLogin(client, "a@example.com");
        var b = await RegisterAndLogin(client, "b@example.com");
        using var create = new HttpRequestMessage(HttpMethod.Post, "/api/conversations") { Content = JsonContent.Create(new { title = "mine" }) };
        create.Headers.Authorization = new AuthenticationHeaderValue("Bearer", a);
        var created = await client.SendAsync(create);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.OK, (await SendWithBearer(client, HttpMethod.Get, $"/api/conversations/{id}", a)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendWithBearer(client, HttpMethod.Get, $"/api/conversations/{id}", b)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendWithBearer(client, HttpMethod.Post, $"/api/conversations/{id}/messages/stream", b, new { content = "question" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendWithBearer(client, HttpMethod.Delete, $"/api/conversations/{id}", b)).StatusCode);
        var ownStream = await SendWithBearer(client, HttpMethod.Post, $"/api/conversations/{id}/messages/stream", a, new { content = "question" });
        Assert.Equal(HttpStatusCode.OK, ownStream.StatusCode);
        Assert.Contains("event: done", await ownStream.Content.ReadAsStringAsync());
    }

    private static async Task<string> RegisterAndLogin(HttpClient client, string email)
    {
        await client.PostAsJsonAsync("/api/auth/register", new { email, password = Password });
        var csrf = await GetCsrf(client);
        var response = await Post(client, "/api/auth/login", new { email, password = Password }, csrf);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("accessToken").GetString()!;
    }

    private static async Task<(string Token, string Cookie)> GetCsrf(HttpClient client)
    {
        var response = await client.GetAsync("/api/auth/csrf");
        var token = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("requestToken").GetString()!;
        return (token, Cookie(response, "lhai.csrf"));
    }

    private static string Cookie(HttpResponseMessage response, string name) => response.Headers.GetValues("Set-Cookie").Select(x => x.Split(';')[0]).Single(x => x.StartsWith(name + "=", StringComparison.Ordinal));

    private static async Task<HttpResponseMessage> Post(HttpClient client, string path, object? body, (string Token, string Cookie) csrf, string? refreshCookie = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Headers.Add("X-CSRF-TOKEN", csrf.Token);
        request.Headers.Add("Cookie", refreshCookie is null ? csrf.Cookie : csrf.Cookie + "; " + refreshCookie);
        if (body is not null) request.Content = JsonContent.Create(body);
        return await client.SendAsync(request);
    }

    private static async Task<HttpResponseMessage> SendWithBearer(HttpClient client, HttpMethod method, string path, string token, object? body = null)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) request.Content = JsonContent.Create(body);
        return await client.SendAsync(request);
    }

    private sealed class TestApp : WebApplicationFactory<Program>, IAsyncDisposable
    {
        private readonly SqliteConnection connection = new("Data Source=:memory:");
        private readonly string environment;

        public TestApp(string environment = "Development")
        {
            this.environment = environment;
            Environment.SetEnvironmentVariable("Jwt__Issuer", "test-issuer");
            Environment.SetEnvironmentVariable("Jwt__Audience", "test-audience");
            Environment.SetEnvironmentVariable("Jwt__SigningKey", "TestSigningKeyAtLeast32BytesLongForIntegrationTests!");
            Environment.SetEnvironmentVariable("LEARNHUB_SKIP_STARTUP_RECOVERY", "1");
            Environment.SetEnvironmentVariable("ChatProvider__Mode", "Mock");
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            connection.Open();
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Issuer"] = "test-issuer", ["Jwt:Audience"] = "test-audience", ["Jwt:SigningKey"] = "TestSigningKeyAtLeast32BytesLongForIntegrationTests!",
                ["LEARNHUB_SKIP_STARTUP_RECOVERY"] = "1", ["Diagnostics:SkipStartupRecovery"] = "true", ["ChatProvider:Mode"] = "Mock"
            }));
            builder.ConfigureTestServices(services =>
            {
                services.AddDataProtection().UseEphemeralDataProtectionProvider();
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
                services.AddDbContext<AppDbContext>(o => o.UseSqlite(connection));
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
