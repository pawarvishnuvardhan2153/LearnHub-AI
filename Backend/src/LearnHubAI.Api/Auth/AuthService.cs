using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using LearnHubAI.Infrastructure.Identity;
using LearnHubAI.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace LearnHubAI.Api.Auth;

public sealed record UserDto(Guid Id, string Email, string Role);
public sealed record AuthResponse(string AccessToken, int ExpiresIn, UserDto User);
public sealed record RegistrationResponse(Guid Id, string Email);

public sealed class AuthService(UserManager<AppUser> users, RoleManager<IdentityRole<Guid>> roles, AppDbContext db, JwtSettings jwt)
{
    private static readonly TimeSpan RefreshLifetime = TimeSpan.FromDays(7);

    public async Task<(RegistrationResponse? User, string[] Errors)> RegisterAsync(string? email, string? password)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password)) return (null, ["Email and password are required."]);
        email = email.Trim();
        if (!await roles.RoleExistsAsync("User"))
        {
            var roleResult = await roles.CreateAsync(new IdentityRole<Guid>("User"));
            if (!roleResult.Succeeded && !await roles.RoleExistsAsync("User")) throw new InvalidOperationException("Could not initialize User role.");
        }
        var user = new AppUser { Id = Guid.NewGuid(), UserName = email, Email = email };
        var created = await users.CreateAsync(user, password);
        if (!created.Succeeded) return (null, created.Errors.Select(x => x.Description).ToArray());
        var assigned = await users.AddToRoleAsync(user, "User");
        if (!assigned.Succeeded) throw new InvalidOperationException("Could not assign User role.");
        return (new(user.Id, user.Email!), []);
    }

    public async Task<(AuthResponse Response, string RefreshToken)?> LoginAsync(string? email, string? password)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password)) return null;
        var user = await users.FindByEmailAsync(email.Trim());
        if (user is null || await users.IsLockedOutAsync(user)) return null;
        if (!await users.CheckPasswordAsync(user, password))
        {
            await users.AccessFailedAsync(user);
            return null;
        }
        await users.ResetAccessFailedCountAsync(user);
        var refresh = NewToken();
        db.RefreshSessions.Add(new RefreshSession { Id = Guid.NewGuid(), UserId = user.Id, FamilyId = Guid.NewGuid(), TokenHash = Hash(refresh), ExpiresAt = DateTimeOffset.UtcNow.Add(RefreshLifetime) });
        await db.SaveChangesAsync();
        return (await AccessAsync(user), refresh);
    }

    public async Task<(AuthResponse Response, string RefreshToken)?> RefreshAsync(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 256) return null;
        var hash = Hash(token);
        await using var transaction = await db.Database.BeginTransactionAsync();
        var session = db.Database.IsNpgsql()
            ? await db.RefreshSessions.FromSqlInterpolated($"SELECT * FROM \"RefreshSessions\" WHERE \"TokenHash\" = {hash} FOR UPDATE").SingleOrDefaultAsync()
            : await db.RefreshSessions.SingleOrDefaultAsync(x => x.TokenHash == hash);
        if (session is null) return null;
        if (session.RevokedAt is not null)
        {
            await db.RefreshSessions.Where(x => x.FamilyId == session.FamilyId && x.RevokedAt == null)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, DateTimeOffset.UtcNow));
            await transaction.CommitAsync();
            return null;
        }
        if (session.ExpiresAt <= DateTimeOffset.UtcNow) return null;
        var user = await users.FindByIdAsync(session.UserId.ToString());
        if (user is null || await users.IsLockedOutAsync(user)) return null;
        var next = NewToken();
        session.RevokedAt = DateTimeOffset.UtcNow;
        db.RefreshSessions.Add(new RefreshSession { Id = Guid.NewGuid(), UserId = user.Id, FamilyId = session.FamilyId, TokenHash = Hash(next), ExpiresAt = DateTimeOffset.UtcNow.Add(RefreshLifetime) });
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return (await AccessAsync(user), next);
    }

    public async Task LogoutAsync(string? token)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 256) return;
        var session = await db.RefreshSessions.SingleOrDefaultAsync(x => x.TokenHash == Hash(token));
        if (session is null || session.RevokedAt is not null) return;
        session.RevokedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
    }

    public async Task<UserDto?> MeAsync(Guid userId)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        return user is null ? null : await ToUserAsync(user);
    }

    private async Task<AuthResponse> AccessAsync(AppUser user)
    {
        var dto = await ToUserAsync(user);
        var now = DateTime.UtcNow;
        var token = new JwtSecurityToken(jwt.Issuer, jwt.Audience,
            [new Claim(JwtRegisteredClaimNames.Sub, user.Id.ToString()), new Claim(JwtRegisteredClaimNames.Email, user.Email!),
             new Claim("role", dto.Role), new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())],
            now, now.AddMinutes(15), new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)), SecurityAlgorithms.HmacSha256));
        return new(new JwtSecurityTokenHandler().WriteToken(token), 900, dto);
    }

    private async Task<UserDto> ToUserAsync(AppUser user)
    {
        var assigned = await users.GetRolesAsync(user);
        return new(user.Id, user.Email!, assigned.Contains("Admin") ? "Admin" : "User");
    }

    private static string NewToken() => Microsoft.AspNetCore.WebUtilities.WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(64));
    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
