using LearnHubAI.Domain.Entities;
using LearnHubAI.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LearnHubAI.Api.Controllers;

[ApiController, Authorize, Route("api/memories")]
public sealed class MemoriesController(AppDbContext db) : ControllerBase
{
    private const int MaxMemoriesPerUser = 100;
    private Guid Owner => Guid.Parse(User.FindFirst("sub")!.Value);
    public sealed record MemoryRequest(string? Content, string? Category, bool? IsEnabled = null);
    public sealed record SettingRequest(bool Enabled);
    private static object View(UserMemory x) => new { x.Id, x.Content, category = x.Category.ToString().ToLowerInvariant(), x.IsEnabled, x.CreatedAt, x.UpdatedAt };

    [HttpGet]
    public async Task<IActionResult> List(CancellationToken token)
    {
        var query = db.UserMemories.AsNoTracking().Where(x => x.UserId == Owner);
        var memories = db.Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite"
            ? (await query.Take(MaxMemoriesPerUser).ToArrayAsync(token)).OrderByDescending(x => x.UpdatedAt).ThenByDescending(x => x.Id).ToArray()
            : await query.OrderByDescending(x => x.UpdatedAt).ThenByDescending(x => x.Id).Take(MaxMemoriesPerUser).ToArrayAsync(token);
        return Ok(memories.Select(View));
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] MemoryRequest request, CancellationToken token)
    {
        if (!TryValidate(request, out var content, out var normalized, out var category, out var error)) return BadRequest(new ProblemDetails { Status = 400, Title = "Invalid memory", Detail = error });
        await using var transaction = await db.Database.BeginTransactionAsync(token);
        if (db.Database.IsNpgsql())
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT \"Id\" FROM \"AspNetUsers\" WHERE \"Id\" = {Owner} FOR UPDATE", token);
        if (await db.UserMemories.AnyAsync(x => x.UserId == Owner && x.NormalizedContent == normalized, token)) return Conflict(new ProblemDetails { Status = 409, Title = "Memory already exists" });
        if (await db.UserMemories.CountAsync(x => x.UserId == Owner, token) >= MaxMemoriesPerUser)
            return Conflict(new ProblemDetails { Status = 409, Title = "Memory limit reached", Detail = $"A maximum of {MaxMemoriesPerUser} memories is allowed." });
        var memory = new UserMemory(Guid.NewGuid(), Owner, content, normalized, category, DateTimeOffset.UtcNow);
        db.UserMemories.Add(memory);
        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return StatusCode(201, View(memory));
    }

    [HttpPatch("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] MemoryRequest request, CancellationToken token)
    {
        var memory = await db.UserMemories.SingleOrDefaultAsync(x => x.Id == id && x.UserId == Owner, token);
        if (memory is null) return NotFound();
        var candidate = new MemoryRequest(request.Content ?? memory.Content, request.Category ?? memory.Category.ToString(), request.IsEnabled);
        if (!TryValidate(candidate, out var content, out var normalized, out var category, out var error)) return BadRequest(new ProblemDetails { Status = 400, Title = "Invalid memory", Detail = error });
        if (await db.UserMemories.AnyAsync(x => x.UserId == Owner && x.Id != id && x.NormalizedContent == normalized, token)) return Conflict(new ProblemDetails { Status = 409, Title = "Memory already exists" });
        memory.Update(content, normalized, category, request.IsEnabled ?? memory.IsEnabled, DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(token);
        return Ok(View(memory));
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken token)
    {
        var memory = await db.UserMemories.SingleOrDefaultAsync(x => x.Id == id && x.UserId == Owner, token);
        if (memory is null) return NotFound();
        db.UserMemories.Remove(memory);
        await db.SaveChangesAsync(token);
        return NoContent();
    }

    [HttpGet("settings")]
    public async Task<IActionResult> Settings(CancellationToken token) => Ok(new { enabled = (await db.UserMemorySettings.AsNoTracking().SingleOrDefaultAsync(x => x.UserId == Owner, token))?.Enabled ?? false });

    [HttpPut("settings")]
    public async Task<IActionResult> Settings([FromBody] SettingRequest request, CancellationToken token)
    {
        var setting = await db.UserMemorySettings.SingleOrDefaultAsync(x => x.UserId == Owner, token);
        if (setting is null) db.UserMemorySettings.Add(new UserMemorySetting(Owner, request.Enabled));
        else setting.SetEnabled(request.Enabled);
        await db.SaveChangesAsync(token);
        return Ok(new { enabled = request.Enabled });
    }

    private static bool TryValidate(MemoryRequest request, out string content, out string normalized, out MemoryCategory category, out string error)
    {
        content = request.Content?.Trim() ?? "";
        normalized = string.Join(' ', content.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
        category = default;
        error = "";
        if (content.Length is < 3 or > 500) { error = "Memory must contain 3 to 500 characters."; return false; }
        if (!Enum.TryParse<MemoryCategory>(request.Category, true, out category) || !Enum.IsDefined(category)) { error = "Category must be preference or learningGoal."; return false; }
        var lower = content.ToLowerInvariant();
        if (lower.Contains("password") || lower.Contains("api key") || lower.Contains("token") || lower.Contains("secret")) { error = "Do not save credentials as memory."; return false; }
        return true;
    }
}
