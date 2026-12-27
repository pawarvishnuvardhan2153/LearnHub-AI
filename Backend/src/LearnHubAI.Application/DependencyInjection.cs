using LearnHubAI.Application.Features.Chat;
using LearnHubAI.Application.Features.Conversations;
using LearnHubAI.Application.Features.Documents;
using LearnHubAI.Application.Features.Semantic;
using LearnHubAI.Application.Features.Tools;
using LearnHubAI.Application.Abstractions.Semantic;
using LearnHubAI.Application.Features.Workflows;
using LearnHubAI.Application.Features.Evaluations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LearnHubAI.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<ChatService>();
        services.AddScoped<StudyPlanWorkflow>();
        services.AddSingleton<WorkflowExecutionGate>();
        services.AddSingleton<EvaluationExecutionGate>();
        services.AddOptions<WorkflowOptions>().BindConfiguration(WorkflowOptions.SectionName)
            .Validate(x => x.MaxDays is >= 1 and <= 30 && x.MaxDocuments is >= 1 and <= 5 && x.MaxSteps is >= 3 and <= 10
                && x.MaxDurationSeconds is >= 10 and <= 180 && x.MaxAttempts is >= 1 and <= 5 && x.MaxResultCharacters is >= 4096 and <= 65536
                && x.MaxConcurrentRuns is >= 1 and <= 4,
                "Workflow limits are invalid.").ValidateOnStart();
        services.AddOptions<EvaluationOptions>().BindConfiguration(EvaluationOptions.SectionName)
            .Validate(x => x.MaxCasesPerRun is >= 1 and <= 10 && x.MaxRunSeconds is >= 30 and <= 300
                && x.MaxAnswerCharacters is >= 1000 and <= 16000 && x.PassingScore is >= 1 and <= 5 && x.MaxConcurrentRuns is >= 1 and <= 4,
                "Evaluation limits are invalid.").ValidateOnStart();
        services.AddScoped<ConversationService>();
        services.AddScoped<DocumentService>();
        services.AddScoped<SemanticService>();
        services.AddScoped<ToolCallingOrchestrator>();
        services.AddScoped<ChatToolRegistry>();
        services.AddScoped<IChatTool, CalculateTool>();
        services.AddScoped<IChatTool, DateTimeTool>();
        services.AddScoped<IChatTool, ListMyDocumentsTool>();
        services.AddScoped<IChatTool, SearchMyDocumentsTool>();
        services.AddScoped<IChatTool, ListMyConversationsTool>();
        services.AddSingleton<IndexingGate>();
        services.AddScoped<ITextChunker, TokenBoundTextChunker>();
        services.AddOptions<SemanticOptions>().BindConfiguration(SemanticOptions.SectionName)
            .Validate(o => !string.IsNullOrWhiteSpace(o.ModelId) && !string.IsNullOrWhiteSpace(o.ModelPath) && !string.IsNullOrWhiteSpace(o.TokenizerPath)
                && o.ChunkSizeTokens is >= 8 and <= SemanticOptions.ModelMaxTokens && o.ChunkOverlapTokens >= 0
                && o.ChunkOverlapTokens < o.ChunkSizeTokens - 2 && o.MaxChunksPerDocument is > 0 and <= 2048
                && o.MaxConcurrentIndexing is > 0 and <= 4 && o.MaxConcurrentInference is > 0 and <= 8
                && o.MaxSearchQueryCharacters is > 0 and <= 4000 && o.MaxTopK is > 0 and <= 50
                && o.RagTopK is > 0 and <= 20 && o.RagMaxDocuments is > 0 and <= 20
                && o.RagContextTokenBudget is >= 64 and <= 8000
                && o.RagMinimumSimilarity is >= -1 and <= 1,
                "Semantic configuration is invalid.").ValidateOnStart();
        services.AddOptions<DocumentOptions>().BindConfiguration(DocumentOptions.SectionName)
            .Validate(o => o.MaxFileBytes is > 0 and <= 20_971_520 && o.MaxPages is > 0 and <= 500 && o.MaxExtractedCharacters is > 0 and <= 5_000_000 && o.MaxConcurrentExtractions is > 0 and <= 8 && o.MaxListItems is > 0 and <= 100, "Document limits are invalid.")
            .ValidateOnStart();
        services.AddSingleton(sp => sp.GetRequiredService<IOptions<DocumentOptions>>().Value);
        services.AddSingleton<DocumentExtractionGate>();
        services.AddOptions<ConversationOptions>().BindConfiguration(ConversationOptions.SectionName).Validate(o => o.MaxMessageLength > 0 && o.MaxContextMessages > 0 && o.MaxContextCharacters >= o.MaxMessageLength && o.MaxOutputCharacters > 0 && o.CleanupTimeoutSeconds > 0 && o.DefaultPageSize > 0 && o.MaxPageSize >= o.DefaultPageSize, "Conversation limits are invalid.").ValidateOnStart();
        return services;
    }
}
