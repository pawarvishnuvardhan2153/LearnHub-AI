using LearnHubAI.Application.Features.Semantic;

namespace LearnHubAI.Infrastructure.Semantic;

public static class EmbeddingMath
{
    public static float[] MeanPoolAndNormalize(ReadOnlySpan<float> hiddenStates, ReadOnlySpan<long> attentionMask, int dimensions)
    {
        if (dimensions != SemanticOptions.ModelDimensions || hiddenStates.Length != attentionMask.Length * dimensions)
            throw new EmbeddingModelUnavailableException("The model output dimensions are invalid.");
        var pooled = new float[dimensions];
        var visible = 0;
        for (var token = 0; token < attentionMask.Length; token++)
        {
            if (attentionMask[token] == 0) continue;
            visible++;
            for (var dimension = 0; dimension < dimensions; dimension++)
                pooled[dimension] += hiddenStates[token * dimensions + dimension];
        }
        if (visible == 0) throw new EmbeddingModelUnavailableException("The model returned no visible tokens.");
        var normSquared = 0d;
        for (var dimension = 0; dimension < dimensions; dimension++)
        {
            pooled[dimension] /= visible;
            normSquared += pooled[dimension] * pooled[dimension];
        }
        if (normSquared <= 0 || !double.IsFinite(normSquared))
            throw new EmbeddingModelUnavailableException("The model returned an invalid embedding.");
        var norm = Math.Sqrt(normSquared);
        for (var dimension = 0; dimension < dimensions; dimension++) pooled[dimension] = (float)(pooled[dimension] / norm);
        return pooled;
    }
}
