using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Booking.Contracts;
using Microsoft.IdentityModel.Tokens;

namespace Booking.Api.Auth;

public sealed class JwtService(IConfiguration configuration)
{
    public AuthResponse CreateToken(AuthUserDto user)
    {
        var secret = configuration["Jwt:Secret"] ?? "AnTamCare_Dev_Jwt_Secret_Key_At_Least_32_Chars_2026!";
        var hours = configuration.GetValue<int>("Jwt:ExpiresHours", 12);
        var expiresAt = DateTimeOffset.UtcNow.AddHours(hours);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.UserId.ToString()),
            new(ClaimTypes.NameIdentifier, user.UserId.ToString()),
            new(JwtRegisteredClaimNames.Email, user.Email),
            new(ClaimTypes.Name, user.FullName)
        };

        foreach (var role in user.Roles)
            claims.Add(new Claim(ClaimTypes.Role, role));

        if (user.PatientId.HasValue)
            claims.Add(new Claim("patient_id", user.PatientId.Value.ToString()));

        if (user.DoctorId.HasValue)
            claims.Add(new Claim("doctor_id", user.DoctorId.Value.ToString()));

        var creds = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret)),
            SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            claims: claims,
            expires: expiresAt.UtcDateTime,
            signingCredentials: creds);

        return new AuthResponse(new JwtSecurityTokenHandler().WriteToken(token), expiresAt, user);
    }

    public static Guid? GetUserId(ClaimsPrincipal user)
        => Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public static Guid? GetPatientId(ClaimsPrincipal user)
        => Guid.TryParse(user.FindFirstValue("patient_id"), out var id) ? id : null;

    public static int? GetDoctorId(ClaimsPrincipal user)
        => int.TryParse(user.FindFirstValue("doctor_id"), out var id) ? id : null;

    public static bool IsPrivileged(ClaimsPrincipal user)
        => user.IsInRole(AppRoles.Admin) || user.IsInRole(AppRoles.Staff) || user.IsInRole(AppRoles.Doctor);
}
