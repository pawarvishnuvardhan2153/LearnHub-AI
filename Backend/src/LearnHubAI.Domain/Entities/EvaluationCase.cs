namespace LearnHubAI.Domain.Entities;

public sealed class EvaluationCase
{
    private EvaluationCase() { }
    public EvaluationCase(Guid userId, string name, string question, string expectedAnswer, string type, string documentIdsJson, bool enabled = true)
    { Id = Guid.NewGuid(); UserId = userId; Name = name; Question = question; ExpectedAnswer = expectedAnswer; EvaluationType = type; DocumentIdsJson = documentIdsJson; IsEnabled = enabled; CreatedAt = UpdatedAt = DateTimeOffset.UtcNow; }
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string Name { get; private set; } = "";
    public string Question { get; private set; } = "";
    public string ExpectedAnswer { get; private set; } = "";
    public string EvaluationType { get; private set; } = "";
    public string DocumentIdsJson { get; private set; } = "[]";
    public bool IsEnabled { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public void Update(string name, string question, string expectedAnswer, string type, string documentIdsJson, bool enabled)
    { Name = name; Question = question; ExpectedAnswer = expectedAnswer; EvaluationType = type; DocumentIdsJson = documentIdsJson; IsEnabled = enabled; UpdatedAt = DateTimeOffset.UtcNow; }
}
