namespace LearnHubAI.Domain.Entities;

public enum MemoryCategory { Preference, LearningGoal }

public sealed class UserMemory
{
    private UserMemory() { }
    public UserMemory(Guid id, Guid userId, string content, string normalizedContent, MemoryCategory category, DateTimeOffset now)
    {
        Id = id; UserId = userId; Content = content; NormalizedContent = normalizedContent;
        Category = category; IsEnabled = true; CreatedAt = now; UpdatedAt = now;
    }
    public Guid Id { get; private set; }
    public Guid UserId { get; private set; }
    public string Content { get; private set; } = "";
    public string NormalizedContent { get; private set; } = "";
    public MemoryCategory Category { get; private set; }
    public bool IsEnabled { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public void Update(string content, string normalizedContent, MemoryCategory category, bool isEnabled, DateTimeOffset now)
    { Content = content; NormalizedContent = normalizedContent; Category = category; IsEnabled = isEnabled; UpdatedAt = now; }
}

public sealed class UserMemorySetting
{
    private UserMemorySetting() { }
    public UserMemorySetting(Guid userId, bool enabled) { UserId = userId; Enabled = enabled; }
    public Guid UserId { get; private set; }
    public bool Enabled { get; private set; }
    public void SetEnabled(bool enabled) => Enabled = enabled;
}
