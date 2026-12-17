using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Mail;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace ChatSupport.Backend;

public sealed class PasswordRecoveryService(IConfiguration configuration, IHttpClientFactory httpClientFactory, IHostEnvironment hostEnvironment)
{
    private readonly ConcurrentDictionary<string, RecoveryChallenge> challenges = new();
    private readonly ConcurrentDictionary<string, DateTimeOffset> lastSent = new();

    public async Task<bool> SendAsync(string channel, string destination, string accountType, Guid accountId)
    {
        var key = MakeKey(channel, destination);
        var now = DateTimeOffset.UtcNow;
        if (lastSent.TryGetValue(key, out var sentAt) && now - sentAt < TimeSpan.FromSeconds(60)) return false;

        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");
        var message = $"Mã OTP đặt lại mật khẩu của bạn là {code}. Mã có hiệu lực trong 10 phút. Nếu bạn không yêu cầu, hãy bỏ qua email này.";
        if (channel == "email") await SendEmailAsync(destination, message);
        else await SendSmsAsync(destination, message);
        challenges[key] = new RecoveryChallenge(Hash(code), accountType, accountId, now.AddMinutes(10), 0);
        lastSent[key] = now;
        return true;
    }

    public bool VerifyCode(string channel, string destination, string code, out string resetToken)
    {
        resetToken = "";
        var key = MakeKey(channel, destination);
        if (!challenges.TryGetValue(key, out var challenge) || challenge.ExpiresAt <= DateTimeOffset.UtcNow || challenge.Attempts >= 5)
        {
            challenges.TryRemove(key, out _);
            return false;
        }
        if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(challenge.CodeHash), Convert.FromHexString(Hash(code))))
        {
            challenges[key] = challenge with { Attempts = challenge.Attempts + 1 };
            return false;
        }
        resetToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        challenges[key] = challenge with { ResetTokenHash = Hash(resetToken) };
        return true;
    }

    public bool TryConsumeResetToken(string channel, string destination, string resetToken, out string accountType, out Guid accountId)
    {
        accountType = "";
        accountId = Guid.Empty;
        var key = MakeKey(channel, destination);
        if (!challenges.TryGetValue(key, out var challenge) || challenge.ExpiresAt <= DateTimeOffset.UtcNow ||
            string.IsNullOrWhiteSpace(challenge.ResetTokenHash)) return false;
        if (!CryptographicOperations.FixedTimeEquals(Convert.FromHexString(challenge.ResetTokenHash), Convert.FromHexString(Hash(resetToken)))) return false;
        challenges.TryRemove(key, out _);
        lastSent.TryRemove(key, out _);
        accountType = challenge.AccountType;
        accountId = challenge.AccountId;
        return true;
    }

    private async Task SendEmailAsync(string destination, string message)
    {
        var host = configuration["PasswordRecovery:Smtp:Host"];
        var from = configuration["PasswordRecovery:Smtp:From"];
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(from))
            throw new InvalidOperationException("Chưa cấu hình SMTP để gửi OTP email.");
        var username = configuration["PasswordRecovery:Smtp:Username"];
        var password = configuration["PasswordRecovery:Smtp:Password"]?.Replace(" ", "", StringComparison.Ordinal).Trim();
        if (host.Equals("smtp.gmail.com", StringComparison.OrdinalIgnoreCase) && password?.Length != 16)
            throw new InvalidOperationException("Mật khẩu ứng dụng Gmail trong cấu hình cần đúng 16 ký tự sau khi bỏ khoảng trắng. Hãy tạo mật khẩu ứng dụng mới và cập nhật cấu hình.");

        using var client = new SmtpClient(host, int.TryParse(configuration["PasswordRecovery:Smtp:Port"], out var port) ? port : 587)
        {
            EnableSsl = !bool.TryParse(configuration["PasswordRecovery:Smtp:EnableSsl"], out var ssl) || ssl,
            DeliveryMethod = SmtpDeliveryMethod.Network
        };
        if (!string.IsNullOrWhiteSpace(username)) client.Credentials = new NetworkCredential(username, password);
        using var mail = new MailMessage(from, destination, "Mã OTP đặt lại mật khẩu", message);
        try
        {
            await client.SendMailAsync(mail);
        }
        catch (SmtpException ex) when (ex.InnerException is AuthenticationException)
        {
            await SendEmailWithOpenSslFallbackAsync(destination, mail.Subject, message, host, from, username, password,
                int.TryParse(configuration["PasswordRecovery:Smtp:Port"], out var fallbackPort) ? fallbackPort : 587,
                !bool.TryParse(configuration["PasswordRecovery:Smtp:EnableSsl"], out var fallbackSsl) || fallbackSsl);
        }
    }

    private async Task SendEmailWithOpenSslFallbackAsync(string destination, string subject, string body, string host, string from, string? username, string? password, int port, bool enableSsl)
    {
        var scriptPath = Path.Combine(hostEnvironment.ContentRootPath, "send_otp_email.py");
        if (!File.Exists(scriptPath)) throw new InvalidOperationException("Không tìm thấy bộ gửi email OTP dự phòng.");

        var startInfo = new ProcessStartInfo
        {
            FileName = configuration["PasswordRecovery:Python:Executable"] ?? "python",
            WorkingDirectory = hostEnvironment.ContentRootPath,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        startInfo.ArgumentList.Add(scriptPath);
        startInfo.Environment["OTP_SMTP_HOST"] = host;
        startInfo.Environment["OTP_SMTP_PORT"] = port.ToString(System.Globalization.CultureInfo.InvariantCulture);
        startInfo.Environment["OTP_SMTP_ENABLE_SSL"] = enableSsl ? "true" : "false";
        startInfo.Environment["OTP_SMTP_USERNAME"] = username ?? "";
        startInfo.Environment["OTP_SMTP_PASSWORD"] = password ?? "";

        using var process = Process.Start(startInfo) ?? throw new InvalidOperationException("Không khởi động được bộ gửi email OTP dự phòng.");
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteAsync(JsonSerializer.Serialize(new { from, destination, subject, body }));
        process.StandardInput.Close();
        await process.WaitForExitAsync();
        var stdout = await stdoutTask;
        var stderr = await stderrTask;
        if (process.ExitCode != 0)
            throw new SmtpException($"Bộ gửi email OTP dự phòng thất bại (mã {process.ExitCode}). {stderr.Trim()}");
        if (!stdout.Contains("SENT", StringComparison.Ordinal))
            throw new SmtpException("Bộ gửi email OTP dự phòng không xác nhận đã gửi thư.");
    }

    private async Task SendSmsAsync(string destination, string message)
    {
        var accountSid = configuration["PasswordRecovery:Twilio:AccountSid"];
        var authToken = configuration["PasswordRecovery:Twilio:AuthToken"];
        var from = configuration["PasswordRecovery:Twilio:From"];
        if (string.IsNullOrWhiteSpace(accountSid) || string.IsNullOrWhiteSpace(authToken) || string.IsNullOrWhiteSpace(from))
            throw new InvalidOperationException("Chưa cấu hình dịch vụ SMS để gửi OTP.");

        using var request = new HttpRequestMessage(HttpMethod.Post, $"https://api.twilio.com/2010-04-01/Accounts/{Uri.EscapeDataString(accountSid)}/Messages.json");
        var credentials = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{accountSid}:{authToken}"));
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Basic", credentials);
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["To"] = ToE164(destination), ["From"] = from, ["Body"] = message });
        using var response = await httpClientFactory.CreateClient().SendAsync(request);
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException("Không gửi được SMS OTP qua nhà cung cấp.");
    }

    private static string MakeKey(string channel, string destination) => $"{channel}:{destination.Trim().ToLowerInvariant()}";
    private static string ToE164(string phone)
    {
        var digits = new string(phone.Where(char.IsDigit).ToArray());
        if (phone.TrimStart().StartsWith('+')) return $"+{digits}";
        if (digits.StartsWith("0")) return $"+84{digits[1..]}";
        return $"+{digits}";
    }
    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private sealed record RecoveryChallenge(string CodeHash, string AccountType, Guid AccountId, DateTimeOffset ExpiresAt, int Attempts, string? ResetTokenHash = null);
}
