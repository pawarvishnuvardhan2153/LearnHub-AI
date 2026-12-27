using LearnHubAI.Application.Abstractions.Conversations;
using LearnHubAI.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace LearnHubAI.Infrastructure.Persistence;

public sealed class EfConversationStore(AppDbContext db) : IConversationStore
{
    public async Task<Conversation> CreateAsync(Conversation conversation, CancellationToken cancellationToken)
    {
        db.Conversations.Add(conversation);
        await db.SaveChangesAsync(cancellationToken);
        return conversation;
    }

    public async Task<ConversationPage> ListAsync(Guid userId, int page, int pageSize, CancellationToken cancellationToken)
    {
        var total = await db.Conversations.CountAsync(c => c.UserId == userId, cancellationToken);
        var skip = checked((page - 1) * pageSize);
        var items = await db.Conversations.AsNoTracking().Where(c => c.UserId == userId).OrderByDescending(c => c.UpdatedAt).ThenByDescending(c => c.Id).Skip(skip).Take(pageSize).ToListAsync(cancellationToken);
        return new(items, total);
    }

    public Task<Conversation?> GetAsync(Guid userId, Guid id, CancellationToken cancellationToken) => db.Conversations.AsNoTracking().Include(c => c.Messages).ThenInclude(m => m.Citations).SingleOrDefaultAsync(c => c.Id == id && c.UserId == userId, cancellationToken);

    public async Task<bool> RenameAsync(Guid userId, Guid id, string title, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var conversation = await db.Conversations.SingleOrDefaultAsync(c => c.Id == id && c.UserId == userId, cancellationToken);
        if (conversation is null) return false;
        conversation.Rename(title, now);
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> DeleteAsync(Guid userId, Guid id, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var conversation = db.Database.IsNpgsql()
            ? await db.Conversations.FromSqlInterpolated($"SELECT * FROM \"Conversations\" WHERE \"Id\" = {id} AND \"UserId\" = {userId} FOR UPDATE").SingleOrDefaultAsync(cancellationToken)
            : await db.Conversations.SingleOrDefaultAsync(c => c.Id == id && c.UserId == userId, cancellationToken);
        if (conversation is null) return false;
        if (await db.Messages.AnyAsync(m => m.ConversationId == id && m.Role == ConversationMessageRole.Assistant && m.Status == ConversationMessageStatus.Streaming, cancellationToken))
            throw new ConversationGenerationInProgressException();
        db.Conversations.Remove(conversation);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    public async Task<ConversationTurnStart?> StartTurnAsync(Guid userId, Guid id, string content, int contextMessageLimit, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var conversation = db.Database.IsNpgsql()
            ? await db.Conversations.FromSqlInterpolated($"SELECT * FROM \"Conversations\" WHERE \"Id\" = {id} AND \"UserId\" = {userId} FOR UPDATE").SingleOrDefaultAsync(cancellationToken)
            : await db.Conversations.SingleOrDefaultAsync(c => c.Id == id && c.UserId == userId, cancellationToken);
        if (conversation is null) return null;

        var isGenerating = await db.Messages.AnyAsync(m => m.ConversationId == id && m.Role == ConversationMessageRole.Assistant && m.Status == ConversationMessageStatus.Streaming, cancellationToken);
        if (isGenerating) throw new ConversationGenerationInProgressException();

        var latestSequence = await db.Messages
            .Where(m => m.ConversationId == id)
            .MaxAsync(m => (long?)m.SequenceNumber, cancellationToken);
        var sequence = latestSequence ?? 0L;
        var hasPriorUserMessage = await db.Messages.AnyAsync(m => m.ConversationId == id && m.Role == ConversationMessageRole.User, cancellationToken);
        if (!hasPriorUserMessage && conversation.Title == "New conversation") conversation.Rename(CreateTitle(content), now);
        else conversation.Touch(now);

        var userMessage = new ConversationMessage(Guid.NewGuid(), id, ConversationMessageRole.User, content, ConversationMessageStatus.Completed, checked(sequence + 1), now);
        var assistantMessage = new ConversationMessage(Guid.NewGuid(), id, ConversationMessageRole.Assistant, "", ConversationMessageStatus.Streaming, checked(sequence + 2), now);
        db.Messages.AddRange(userMessage, assistantMessage);
        await db.SaveChangesAsync(cancellationToken);

        var context = await db.Messages.AsNoTracking()
            .Where(m => m.ConversationId == id && m.Status == ConversationMessageStatus.Completed)
            .OrderByDescending(m => m.SequenceNumber)
            .Take(contextMessageLimit)
            .OrderBy(m => m.SequenceNumber)
            .ToListAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new(userMessage.Id, assistantMessage.Id, context);
    }

    public async Task FinishAssistantMessageAsync(Guid userId, Guid conversationId, Guid assistantMessageId, string content, ConversationMessageStatus status, DateTimeOffset now, CancellationToken cancellationToken, IReadOnlyList<MessageCitation>? citations = null)
    {
        if (status == ConversationMessageStatus.Streaming) throw new ArgumentOutOfRangeException(nameof(status));
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var message = await db.Messages.SingleOrDefaultAsync(m => m.Id == assistantMessageId && m.ConversationId == conversationId && m.Conversation != null && m.Conversation.UserId == userId, cancellationToken);
        if (message is null) return;
        message.Finish(content, status);
        if (status == ConversationMessageStatus.Completed && citations is { Count: > 0 }) db.MessageCitations.AddRange(citations);
        var conversation = await db.Conversations.SingleAsync(c => c.Id == conversationId && c.UserId == userId, cancellationToken);
        conversation.Touch(now);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<int> FailAbandonedGenerationsAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var abandoned = await db.Messages.Where(m => m.Role == ConversationMessageRole.Assistant && m.Status == ConversationMessageStatus.Streaming).ToListAsync(cancellationToken);
        if (abandoned.Count == 0) return 0;
        var conversationIds = abandoned.Select(m => m.ConversationId).Distinct().ToArray();
        foreach (var message in abandoned) message.Finish(message.Content, ConversationMessageStatus.Failed);
        var conversations = await db.Conversations.Where(c => conversationIds.Contains(c.Id)).ToListAsync(cancellationToken);
        foreach (var conversation in conversations) conversation.Touch(now);
        await db.SaveChangesAsync(cancellationToken);
        return abandoned.Count;
    }

    private static string CreateTitle(string content)
    {
        var normalized = string.Join(' ', content.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return normalized.Length <= 60 ? normalized : normalized[..57].TrimEnd() + "...";
    }
}
