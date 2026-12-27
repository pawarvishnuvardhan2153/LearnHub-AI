using System.Threading.RateLimiting;
using System.Text;
using LearnHubAI.Api.Auth;
using LearnHubAI.Api.Middleware;
using LearnHubAI.Application;
using LearnHubAI.Application.Features.Conversations;
using LearnHubAI.Application.Features.Documents;
using LearnHubAI.Application.Abstractions.Semantic;
using LearnHubAI.Infrastructure;
using Npgsql;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.IdentityModel.Tokens;
using LearnHubAI.Infrastructure.Identity;
using LearnHubAI.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using LearnHubAI.Application.Features.Workflows;

var builder = WebApplication.CreateBuilder(args);
// Render supplies PORT at runtime. Keep the local ASP.NET Core default when it is absent.
var renderPort = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrWhiteSpace(renderPort))
{
    if (!int.TryParse(renderPort, out var port) || port is < 1 or > 65535)
        throw new InvalidOperationException("PORT must be a valid TCP port.");
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Services.AddControllers().AddJsonOptions(o => o.JsonSerializerOptions.PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase);
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
var jwt = builder.Configuration.GetSection("Jwt").Get<JwtSettings>() ?? new();
if (string.IsNullOrWhiteSpace(jwt.Issuer) || string.IsNullOrWhiteSpace(jwt.Audience) || Encoding.UTF8.GetByteCount(jwt.SigningKey) < 32)
    throw new InvalidOperationException("Jwt:Issuer, Jwt:Audience and a signing key of at least 32 UTF-8 bytes are required.");
builder.Services.AddSingleton(jwt);
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(o =>
{
    o.MapInboundClaims = false;
    o.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuerSigningKey = true, IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
        ValidateIssuer = true, ValidIssuer = jwt.Issuer, ValidateAudience = true, ValidAudience = jwt.Audience,
        ValidateLifetime = true, ClockSkew = TimeSpan.Zero,
        NameClaimType = "sub", RoleClaimType = "role"
    };
});
builder.Services.AddAuthorization();
builder.Services.AddAntiforgery(o => { o.HeaderName = "X-CSRF-TOKEN"; o.Cookie.Name = "lhai.csrf"; o.Cookie.HttpOnly = true; o.Cookie.SameSite = SameSiteMode.Strict; o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always; });
builder.Services.AddScoped<AuthService>();
builder.Services.AddIdentityCore<AppUser>(o =>
{
    o.User.RequireUniqueEmail = true;
    o.Password.RequiredLength = 12;
    o.Password.RequireDigit = true;
    o.Password.RequireUppercase = true;
    o.Password.RequireLowercase = true;
    o.Password.RequireNonAlphanumeric = true;
    o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    o.Lockout.MaxFailedAccessAttempts = 5;
    o.Lockout.AllowedForNewUsers = true;
}).AddRoles<IdentityRole<Guid>>().AddEntityFrameworkStores<AppDbContext>().AddDefaultTokenProviders();
var maxDocumentBytes = builder.Configuration.GetValue<long>("Documents:MaxFileBytes", 5 * 1024 * 1024);
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = Math.Clamp(maxDocumentBytes, 1, 20_971_520) + 64 * 1024);
var origins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? ["http://localhost:5173"];
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("chat", context => RateLimitPartition.GetFixedWindowLimiter(context.User.FindFirst("sub")?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true }));
    o.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true }));
    o.AddPolicy("upload", context => RateLimitPartition.GetFixedWindowLimiter(context.User.FindFirst("sub")?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true }));
    o.AddPolicy("index", context => RateLimitPartition.GetFixedWindowLimiter(context.User.FindFirst("sub")?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true }));
    o.AddPolicy("semantic-search", context => RateLimitPartition.GetFixedWindowLimiter(context.User.FindFirst("sub")?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true }));
    o.AddPolicy("evaluation", context => RateLimitPartition.GetFixedWindowLimiter(context.User.FindFirst("sub")?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions { PermitLimit = 2, Window = TimeSpan.FromMinutes(1), QueueLimit = 0, AutoReplenishment = true }));
});
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
var app = builder.Build();
var skipStartupRecovery = builder.Configuration.GetValue<bool>("Diagnostics:SkipStartupRecovery") || Environment.GetEnvironmentVariable("LEARNHUB_SKIP_STARTUP_RECOVERY") == "1";
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
var databaseConfigurationValid = false;
if (!string.IsNullOrWhiteSpace(connectionString))
{
    try
    {
        var parsedConnection = new NpgsqlConnectionStringBuilder(connectionString);
        databaseConfigurationValid = !string.IsNullOrWhiteSpace(parsedConnection.Host)
            && !string.IsNullOrWhiteSpace(parsedConnection.Database)
            && !string.IsNullOrWhiteSpace(parsedConnection.Username);
    }
    catch (ArgumentException)
    {
        app.Logger.LogError("ConnectionStrings:DefaultConnection is not a valid Npgsql connection string. Use semicolon-separated key=value pairs; the API will start, but database operations will fail until it is corrected.");
    }
}
if (!skipStartupRecovery && databaseConfigurationValid)
{
    try
    {
        using var recoveryScope = app.Services.CreateScope();
        var conversationService = recoveryScope.ServiceProvider.GetRequiredService<ConversationService>();
        var recovered = await conversationService.FailAbandonedGenerationsAsync(CancellationToken.None);
        if (recovered > 0) app.Logger.LogWarning("Marked {Count} abandoned conversation generations as failed.", recovered);
        var workflowStore = recoveryScope.ServiceProvider.GetRequiredService<IStudyPlanStore>();
        var recoveredWorkflows = await workflowStore.RecoverAbandonedAsync(CancellationToken.None);
        if (recoveredWorkflows > 0) app.Logger.LogWarning("Marked {Count} abandoned study plans as failed.", recoveredWorkflows);
        var roleManager = recoveryScope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        foreach (var roleName in new[] { "User", "Admin" })
            if (!await roleManager.RoleExistsAsync(roleName)) await roleManager.CreateAsync(new IdentityRole<Guid>(roleName));
    }
    catch (Exception)
    {
        app.Logger.LogWarning("Startup recovery could not reach the configured database. The API will start, but conversation operations require a reachable database and applied migrations.");
    }
    try
    {
        using var indexRecoveryScope = app.Services.CreateScope();
        var vectorStore = indexRecoveryScope.ServiceProvider.GetRequiredService<IVectorSearchRepository>();
        var recoveredIndexes = await vectorStore.RecoverAbandonedAsync(CancellationToken.None);
        if (recoveredIndexes > 0) app.Logger.LogWarning("Marked {Count} interrupted document indexes as failed.", recoveredIndexes);
    }
    catch (Exception)
    {
        app.Logger.LogWarning("Document index recovery is unavailable. Check that the Phase 5 migration is applied to the configured database.");
    }
}
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.UseMiddleware<ExceptionMiddleware>();
app.UseMiddleware<CorrelationMiddleware>();
app.UseCors();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.MapGet("/", () => Results.Ok(new
{
    service = "LearnHub AI API",
    status = "running",
    endpoints = new { health = "GET /health", chatStream = "POST /api/chat/stream", conversations = "GET /api/conversations" }
}));
app.MapGet("/health", () => Results.Ok(new { status = "healthy" }));
app.MapGet("/health/ready", async (AppDbContext db, CancellationToken token) =>
{
    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
    timeout.CancelAfter(TimeSpan.FromSeconds(2));
    try { return await db.Database.CanConnectAsync(timeout.Token) ? Results.Ok(new { status = "ready" })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable); }
    catch { return Results.StatusCode(StatusCodes.Status503ServiceUnavailable); }
});
app.MapControllers();
app.Run();

public partial class Program { }
