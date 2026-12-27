using System.Security.Claims;
using LearnHubAI.Api.Auth;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace LearnHubAI.Api.Controllers;

public sealed record AuthRequest(string? Email, string? Password);

[ApiController]
[Route("api/auth")]
public sealed class AuthController(AuthService auth, IAntiforgery antiforgery, IWebHostEnvironment environment) : ControllerBase
{
    private const string CookieName = "lhai.refresh";

    [HttpGet("csrf")]
    public IActionResult Csrf() => Ok(new { requestToken = antiforgery.GetAndStoreTokens(HttpContext).RequestToken });

    [HttpPost("register")]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Register([FromBody] AuthRequest request)
    {
        var (user, errors) = await auth.RegisterAsync(request.Email, request.Password);
        return user is null ? BadRequest(new ProblemDetails { Status = 400, Title = "Registration failed", Detail = string.Join(' ', errors) }) : StatusCode(201, user);
    }

    [HttpPost("login")]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Login([FromBody] AuthRequest request)
    {
        if (!await ValidCsrf()) return BadRequest(new ProblemDetails { Status = 400, Title = "Invalid CSRF token" });
        var result = await auth.LoginAsync(request.Email, request.Password);
        if (result is null) return Unauthorized(new ProblemDetails { Status = 401, Title = "Invalid credentials" });
        SetCookie(result.Value.RefreshToken);
        return Ok(result.Value.Response);
    }

    [HttpPost("refresh")]
    [EnableRateLimiting("login")]
    public async Task<IActionResult> Refresh()
    {
        if (!await ValidCsrf()) return BadRequest(new ProblemDetails { Status = 400, Title = "Invalid CSRF token" });
        var result = await auth.RefreshAsync(Request.Cookies[CookieName]);
        if (result is null) { ClearCookie(); return Unauthorized(new ProblemDetails { Status = 401, Title = "Invalid refresh session" }); }
        SetCookie(result.Value.RefreshToken);
        return Ok(result.Value.Response);
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        if (!await ValidCsrf()) return BadRequest(new ProblemDetails { Status = 400, Title = "Invalid CSRF token" });
        await auth.LogoutAsync(Request.Cookies[CookieName]);
        ClearCookie();
        return NoContent();
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        var user = await auth.MeAsync(Guid.Parse(User.FindFirstValue("sub")!));
        return user is null ? Unauthorized() : Ok(user);
    }

    private async Task<bool> ValidCsrf()
    {
        try { await antiforgery.ValidateRequestAsync(HttpContext); return true; }
        catch (AntiforgeryValidationException) { return false; }
    }

    private void SetCookie(string token) => Response.Cookies.Append(CookieName, token, CookieOptions());
    private void ClearCookie() => Response.Cookies.Delete(CookieName, CookieOptions());
    private CookieOptions CookieOptions() => new() { HttpOnly = true, Secure = !environment.IsDevelopment() || Request.IsHttps, SameSite = SameSiteMode.Strict, Path = "/api/auth", Expires = DateTimeOffset.UtcNow.AddDays(7) };
}
