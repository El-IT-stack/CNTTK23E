using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Tracking.Api.Contracts;
using Tracking.Api.Data;
using Tracking.Api.Models;

namespace Tracking.Api.Api;

public static class AccountEndpoints
{
    private static readonly SemaphoreSlim SetupLock = new(1, 1);
    private static readonly PasswordHasher<UserAccount> PasswordHasher = new();

    public static void MapAccountEndpoints(this WebApplication app)
    {
        app.MapGet("/api/auth/status", async (TrackingDbContext database, CancellationToken cancellationToken) =>
            Results.Ok(new { needsSetup = !await database.UserAccounts.AnyAsync(cancellationToken) }));

        app.MapPost("/api/auth/setup", async (
            AdminSetupRequest request,
            TrackingDbContext database,
            HttpContext context,
            TimeProvider timeProvider,
            CancellationToken cancellationToken) =>
        {
            if (!IsValidIdentity(request.DisplayName, request.Email, request.Password))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["account"] = ["Vui lòng nhập tên, email hợp lệ và mật khẩu có ít nhất 12 ký tự."]
                });
            }

            await SetupLock.WaitAsync(cancellationToken);
            try
            {
                if (await database.UserAccounts.AnyAsync(cancellationToken))
                {
                    return Results.Conflict(new { message = "Tài khoản quản trị đã được thiết lập." });
                }

                var account = NewAccount(request.DisplayName, request.Email, request.Password, UserRoles.Admin, timeProvider);
                database.UserAccounts.Add(account);
                await database.SaveChangesAsync(cancellationToken);
                var csrfToken = await SignInAsync(context, account);
                return Results.Ok(ToSession(account, csrfToken));
            }
            finally
            {
                SetupLock.Release();
            }
        }).AllowAnonymous();

        app.MapPost("/api/auth/login", async (
            LoginRequest request,
            TrackingDbContext database,
            HttpContext context,
            CancellationToken cancellationToken) =>
        {
            var email = NormalizeEmail(request.Email);
            var account = await database.UserAccounts.SingleOrDefaultAsync(
                user => user.Email == email,
                cancellationToken);
            if (account is null || !account.IsActive
                || PasswordHasher.VerifyHashedPassword(account, account.PasswordHash, request.Password)
                    == PasswordVerificationResult.Failed)
            {
                return Results.Problem(
                    statusCode: StatusCodes.Status401Unauthorized,
                    title: "Email hoặc mật khẩu không chính xác.");
            }

            var csrfToken = await SignInAsync(context, account);
            return Results.Ok(ToSession(account, csrfToken));
        }).AllowAnonymous();

        app.MapGet("/api/auth/me", (ClaimsPrincipal principal) =>
            Results.Ok(ToSession(principal))).RequireAuthorization();

        app.MapPost("/api/auth/logout", async (HttpContext context) =>
        {
            await context.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Results.NoContent();
        }).RequireAuthorization(policy => policy.RequireRole(UserRoles.Sender, UserRoles.Manager, UserRoles.Admin));

        app.MapGet("/api/admin/users", async (TrackingDbContext database, CancellationToken cancellationToken) =>
        {
            var accounts = await database.UserAccounts.AsNoTracking()
                .OrderBy(user => user.Role)
                .ThenBy(user => user.DisplayName)
                .Select(user => new AccountResponse(user.Id, user.DisplayName, user.Email, user.Role, user.IsActive, user.CreatedAt))
                .ToListAsync(cancellationToken);
            return Results.Ok(accounts);
        }).RequireAuthorization("AdminOnly");

        app.MapPost("/api/admin/users", async (
            CreateAccountRequest request,
            TrackingDbContext database,
            TimeProvider timeProvider,
            CancellationToken cancellationToken) =>
        {
            if (!IsValidIdentity(request.DisplayName, request.Email, request.Password)
                || !UserRoles.All.Contains(request.Role, StringComparer.Ordinal))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["account"] = ["Tên, email, mật khẩu (ít nhất 12 ký tự) hoặc vai trò không hợp lệ."]
                });
            }

            var email = NormalizeEmail(request.Email);
            if (await database.UserAccounts.AnyAsync(user => user.Email == email, cancellationToken))
            {
                return Results.Conflict(new { message = "Email này đã được sử dụng." });
            }

            var account = NewAccount(request.DisplayName, email, request.Password, request.Role, timeProvider);
            database.UserAccounts.Add(account);
            await database.SaveChangesAsync(cancellationToken);
            return Results.Created($"/api/admin/users/{account.Id}", ToResponse(account));
        }).RequireAuthorization("AdminOnly");

        app.MapPut("/api/admin/users/{id:int}", async (
            int id,
            UpdateAccountRequest request,
            ClaimsPrincipal principal,
            TrackingDbContext database,
            CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(request.DisplayName)
                || !UserRoles.All.Contains(request.Role, StringComparer.Ordinal)
                || (request.Password is not null && request.Password.Length < 12))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["account"] = ["Tên hiển thị, vai trò hoặc mật khẩu không hợp lệ."]
                });
            }

            var account = await database.UserAccounts.SingleOrDefaultAsync(user => user.Id == id, cancellationToken);
            if (account is null)
            {
                return Results.NotFound();
            }

            if (id == AuthIdentity.GetUserId(principal)
                && (request.Role != UserRoles.Admin || !request.IsActive))
            {
                return Results.Conflict(new { message = "Không thể tự hạ quyền hoặc vô hiệu hóa tài khoản đang đăng nhập." });
            }

            account.DisplayName = request.DisplayName.Trim();
            account.Role = request.Role;
            account.IsActive = request.IsActive;
            if (request.Password is not null)
            {
                account.PasswordHash = PasswordHasher.HashPassword(account, request.Password);
            }

            await database.SaveChangesAsync(cancellationToken);
            return Results.NoContent();
        }).RequireAuthorization("AdminOnly");

        app.MapGet("/api/directory/senders", async (TrackingDbContext database, CancellationToken cancellationToken) =>
        {
            var accounts = await database.UserAccounts.AsNoTracking()
                .Where(user => user.IsActive && user.Role == UserRoles.Sender)
                .OrderBy(user => user.DisplayName)
                .Select(user => new DirectoryAccount(user.Id, user.DisplayName, user.Email))
                .ToListAsync(cancellationToken);
            return Results.Ok(accounts);
        }).RequireAuthorization("ManagerOrAdmin");

        app.MapGet("/api/directory/recipients", async (TrackingDbContext database, CancellationToken cancellationToken) =>
        {
            var accounts = await database.UserAccounts.AsNoTracking()
                .Where(user => user.IsActive && user.Role == UserRoles.Recipient)
                .OrderBy(user => user.DisplayName)
                .Select(user => new DirectoryAccount(user.Id, user.DisplayName, user.Email))
                .ToListAsync(cancellationToken);
            return Results.Ok(accounts);
        }).RequireAuthorization();
    }

    private static UserAccount NewAccount(
        string displayName,
        string email,
        string password,
        string role,
        TimeProvider timeProvider)
    {
        var account = new UserAccount
        {
            DisplayName = displayName.Trim(),
            Email = NormalizeEmail(email),
            Role = role,
            PasswordHash = string.Empty,
            IsActive = true,
            CreatedAt = timeProvider.GetUtcNow()
        };
        account.PasswordHash = PasswordHasher.HashPassword(account, password);
        return account;
    }

    private static bool IsValidIdentity(string displayName, string email, string password) =>
        !string.IsNullOrWhiteSpace(displayName)
        && new EmailAddressAttribute().IsValid(email)
        && !string.IsNullOrWhiteSpace(password)
        && password.Length >= 12;

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private static async Task<string> SignInAsync(HttpContext context, UserAccount account)
    {
        var csrfToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, account.Id.ToString()),
            new Claim(ClaimTypes.Name, account.DisplayName),
            new Claim(ClaimTypes.Email, account.Email),
            new Claim(ClaimTypes.Role, account.Role),
            new Claim(AuthIdentity.CsrfClaim, csrfToken)
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await context.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity));
        return csrfToken;
    }

    private static AccountSession ToSession(UserAccount account, string csrfToken) =>
        new(account.Id, account.DisplayName, account.Email, account.Role, csrfToken);

    private static AccountSession ToSession(ClaimsPrincipal principal) =>
        new(
            AuthIdentity.GetUserId(principal) ?? 0,
            principal.Identity?.Name ?? string.Empty,
            principal.FindFirstValue(ClaimTypes.Email) ?? string.Empty,
            principal.FindFirstValue(ClaimTypes.Role) ?? string.Empty,
            principal.FindFirstValue(AuthIdentity.CsrfClaim));

    private static AccountResponse ToResponse(UserAccount account) =>
        new(account.Id, account.DisplayName, account.Email, account.Role, account.IsActive, account.CreatedAt);

    private sealed record AccountSession(int Id, string DisplayName, string Email, string Role, string? CsrfToken);
    private sealed record AccountResponse(int Id, string DisplayName, string Email, string Role, bool IsActive, DateTimeOffset CreatedAt);
    private sealed record DirectoryAccount(int Id, string DisplayName, string Email);
}
