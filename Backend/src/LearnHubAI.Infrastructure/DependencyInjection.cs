using LearnHubAI.Application.Abstractions.AI;
using LearnHubAI.Application.Abstractions.Conversations;
using LearnHubAI.Application.Abstractions.Documents;
using LearnHubAI.Infrastructure.AI.Groq;
using LearnHubAI.Infrastructure.AI.Mock;
using LearnHubAI.Infrastructure.Persistence;
using LearnHubAI.Infrastructure.Documents;
using LearnHubAI.Infrastructure.Semantic;
using LearnHubAI.Application.Abstractions.Semantic;
using LearnHubAI.Application.Features.Tools;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using LearnHubAI.Infrastructure.Mcp;
using LearnHubAI.Application.Features.Workflows;
using LearnHubAI.Infrastructure.AI;
using LearnHubAI.Application.Features.Evaluations;
using LearnHubAI.Application.Features.Approvals;

namespace LearnHubAI.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            try
            {
                var parsed = new NpgsqlConnectionStringBuilder(connectionString);
                if (string.IsNullOrWhiteSpace(parsed.SearchPath)) parsed.SearchPath = "public,extensions";
                connectionString = parsed.ConnectionString;
            }
            catch (ArgumentException) { /* Startup reports invalid connection strings without exposing their values. */ }
        }
        services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString, npgsql => npgsql.UseVector()));
        services.AddScoped<IConversationStore, EfConversationStore>();
        services.AddScoped<IStudyPlanStore, EfStudyPlanStore>();
        services.AddScoped<ApprovalService>();
        services.AddScoped<EvaluationService>();
        services.AddScoped<IApprovalService>(sp => sp.GetRequiredService<ApprovalService>());
        services.AddScoped<IEvaluationService>(sp => sp.GetRequiredService<EvaluationService>());
        services.AddScoped<IUserMemoryReader, EfUserMemoryReader>();
        services.AddScoped<IToolAuditStore, EfToolAuditStore>();
        services.AddScoped<IDocumentStore, EfDocumentStore>();
        services.AddSingleton<IDocumentTextExtractor, PdfDocumentTextExtractor>();
        services.AddSingleton<IDocumentTextExtractor, PlainTextDocumentTextExtractor>();
        services.AddSingleton<IEmbeddingService, OnnxEmbeddingService>();
        services.AddScoped<IVectorSearchRepository, EfVectorSearchRepository>();
        services.AddSingleton<McpClientService>();
        if (configuration.GetValue<bool>("Mcp:Enabled"))
        {
            services.AddScoped<IChatTool>(sp => new McpToolAdapter(sp.GetRequiredService<McpClientService>(), "mcp_calculate"));
            services.AddScoped<IChatTool>(sp => new McpToolAdapter(sp.GetRequiredService<McpClientService>(), "mcp_get_current_datetime"));
        }
        var mode = configuration["ChatProvider:Mode"] ?? "Mock";
        if (mode.Equals("Mock", StringComparison.OrdinalIgnoreCase))
        {
            services.AddScoped<IStudyPlanGenerator, MockStudyPlanGenerator>();
            services.AddScoped<ILlmJudge, MockEvaluationJudge>();
            services.AddSingleton<IChatProvider, MockChatProvider>();
            services.AddSingleton<IToolChatProvider, MockToolChatProvider>();
        }
        else if (mode.Equals("Groq", StringComparison.OrdinalIgnoreCase))
        {
            services.AddHttpClient<StudyPlanGenerator>((sp, client) =>
            {
                var o = sp.GetRequiredService<IOptions<GroqOptions>>().Value;
                client.BaseAddress = new Uri(o.BaseUrl.EndsWith('/') ? o.BaseUrl : o.BaseUrl + "/");
                client.Timeout = TimeSpan.FromSeconds(90);
            });
            services.AddScoped<IStudyPlanGenerator>(sp => sp.GetRequiredService<StudyPlanGenerator>());
            services.AddScoped<ILlmJudge, EvaluationJudge>();
            services.AddOptions<GroqOptions>().Bind(configuration.GetSection(GroqOptions.SectionName))
                .Validate(o => !string.IsNullOrWhiteSpace(o.ApiKey) && !string.IsNullOrWhiteSpace(o.Model)
                    && o.MaxRetries is >= 0 and <= 3 && o.MaxRetryDelaySeconds is >= 1 and <= 10,
                    "Groq configuration is invalid.").ValidateOnStart();
            services.AddHttpClient<GroqChatProvider>((sp, client) =>
            {
                var o = sp.GetRequiredService<IOptions<GroqOptions>>().Value;
                client.BaseAddress = new Uri(o.BaseUrl.EndsWith('/') ? o.BaseUrl : o.BaseUrl + "/");
                client.Timeout = TimeSpan.FromMinutes(3);
            });
            services.AddScoped<IChatProvider>(sp => sp.GetRequiredService<GroqChatProvider>());
            services.AddScoped<IToolChatProvider>(sp => sp.GetRequiredService<GroqChatProvider>());
        }
        else throw new InvalidOperationException("ChatProvider:Mode must be Mock or Groq.");
        return services;
    }
}
