using LearnHubAI.Application.Abstractions.Semantic;
using LearnHubAI.Application.Features.Semantic;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Tokenizers.DotNet;

namespace LearnHubAI.Infrastructure.Semantic;

public sealed class OnnxEmbeddingService : IEmbeddingService, IDisposable
{
    private readonly SemanticOptions settings;
    private readonly string root;
    private readonly Lazy<(Tokenizer Tokenizer, InferenceSession Session)> resources;
    private readonly SemaphoreSlim inferenceGate;
    private readonly object tokenizerLock = new();

    public OnnxEmbeddingService(IOptions<SemanticOptions> options, IHostEnvironment environment)
    {
        settings = options.Value;
        root = environment.ContentRootPath;
        inferenceGate = new(settings.MaxConcurrentInference);
        resources = new(LoadResources);
    }

    public string ModelId => settings.ModelId;
    public int Dimensions => SemanticOptions.ModelDimensions;
    public int MaxInputTokens => SemanticOptions.ModelMaxTokens;

    public int CountTokens(string text)
    {
        var tokenizer = resources.Value.Tokenizer;
        lock (tokenizerLock) return tokenizer.Encode(text).Length;
    }

    public async Task<float[]> EmbedAsync(string text, CancellationToken cancellationToken)
    {
        var tokenizer = resources.Value.Tokenizer;
        uint[] ids;
        lock (tokenizerLock) ids = tokenizer.Encode(text);
        if (ids.Length is < 3 or > SemanticOptions.ModelMaxTokens)
            throw new SemanticRequestException("The text exceeds the embedding model token limit.");
        await inferenceGate.WaitAsync(cancellationToken);
        try { return await Task.Run(() => RunInference(ids, cancellationToken), cancellationToken); }
        finally { inferenceGate.Release(); }
    }

    private float[] RunInference(uint[] ids, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var session = resources.Value.Session;
        var tokenIds = ids.Select(x => (long)x).ToArray();
        var mask = Enumerable.Repeat(1L, ids.Length).ToArray();
        var shape = new[] { 1, ids.Length };
        var inputs = new List<NamedOnnxValue>
        {
            NamedOnnxValue.CreateFromTensor("input_ids", new DenseTensor<long>(tokenIds, shape)),
            NamedOnnxValue.CreateFromTensor("attention_mask", new DenseTensor<long>(mask, shape))
        };
        if (session.InputMetadata.ContainsKey("token_type_ids"))
            inputs.Add(NamedOnnxValue.CreateFromTensor("token_type_ids", new DenseTensor<long>(new long[ids.Length], shape)));
        using var outputs = session.Run(inputs);
        var hidden = outputs.Single(x => x.Name == "last_hidden_state").AsTensor<float>();
        if (hidden.Dimensions.Length != 3 || hidden.Dimensions[0] != 1 || hidden.Dimensions[1] != ids.Length || hidden.Dimensions[2] != Dimensions)
            throw new EmbeddingModelUnavailableException("The model output dimensions are invalid.");
        cancellationToken.ThrowIfCancellationRequested();
        return EmbeddingMath.MeanPoolAndNormalize(hidden.ToArray(), mask, Dimensions);
    }

    private (Tokenizer Tokenizer, InferenceSession Session) LoadResources()
    {
        var modelPath = Path.GetFullPath(settings.ModelPath, root);
        var tokenizerPath = Path.GetFullPath(settings.TokenizerPath, root);
        if (!File.Exists(modelPath) || !File.Exists(tokenizerPath))
            throw new EmbeddingModelUnavailableException("Local embedding model files are missing. See the Phase 5 model setup instructions.");
        Tokenizer? tokenizer = null;
        try
        {
            tokenizer = new Tokenizer(tokenizerPath);
            using var sessionOptions = new SessionOptions
            {
                IntraOpNumThreads = 2,
                InterOpNumThreads = 1,
                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL
            };
            var session = new InferenceSession(modelPath, sessionOptions);
            if (!session.InputMetadata.ContainsKey("input_ids") || !session.InputMetadata.ContainsKey("attention_mask")
                || !session.OutputMetadata.TryGetValue("last_hidden_state", out var output)
                || output.Dimensions.Length != 3 || output.Dimensions[2] != Dimensions)
            {
                session.Dispose();
                tokenizer.Dispose();
                throw new EmbeddingModelUnavailableException("The ONNX model does not match the expected MiniLM output.");
            }
            return (tokenizer, session);
        }
        catch (Exception ex) when (ex is not EmbeddingModelUnavailableException and not OutOfMemoryException)
        {
            tokenizer?.Dispose();
            throw new EmbeddingModelUnavailableException("The local embedding model could not be loaded.");
        }
    }

    public void Dispose()
    {
        if (resources.IsValueCreated)
        {
            resources.Value.Session.Dispose();
            resources.Value.Tokenizer.Dispose();
        }
        inferenceGate.Dispose();
    }
}
