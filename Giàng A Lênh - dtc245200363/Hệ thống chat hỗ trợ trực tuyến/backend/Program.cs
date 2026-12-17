using ChatSupport.Backend;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddJsonFile("appsettings.Development.local.json", optional: true, reloadOnChange: true);
builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
        policy.WithOrigins("http://localhost:5251", "https://localhost:7141")
            .AllowAnyHeader()
            .AllowAnyMethod());
});

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
    throw new InvalidOperationException("Thiếu ConnectionStrings:DefaultConnection. Hãy cấu hình backend/appsettings.Development.local.json.");

builder.Services.AddDbContext<ChatSupportDbContext>(options => options.UseNpgsql(connectionString));
builder.Services.AddHttpClient();
builder.Services.AddSingleton<AdminAccountService>();
builder.Services.AddSingleton<AdminSessionService>();
builder.Services.AddSingleton<StaffSessionService>();
builder.Services.AddSingleton<CustomerSessionService>();
builder.Services.AddSingleton<PasswordRecoveryService>();

var app = builder.Build();
app.UseCors("Frontend");
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api/admin"))
    {
        var sessions = context.RequestServices.GetRequiredService<AdminSessionService>();
        var header = context.Request.Headers.Authorization.ToString();
        var token = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header[7..] : null;
        if (!sessions.IsValid(token))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { message = "Phiên Admin không hợp lệ hoặc đã hết hạn." });
            return;
        }
    }

    if (context.Request.Path.StartsWithSegments("/api/staff") &&
        !context.Request.Path.Equals("/api/staff/auth/login", StringComparison.OrdinalIgnoreCase))
    {
        var sessions = context.RequestServices.GetRequiredService<StaffSessionService>();
        var header = context.Request.Headers.Authorization.ToString();
        var token = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header[7..] : null;
        if (!sessions.TryGetStaffId(token, out _))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { message = "Phiên nhân viên không hợp lệ hoặc đã hết hạn." });
            return;
        }
    }

    if (context.Request.Path.StartsWithSegments("/api/customer") &&
        !context.Request.Path.Equals("/api/customer/auth/login", StringComparison.OrdinalIgnoreCase) &&
        !context.Request.Path.Equals("/api/customer/auth/register", StringComparison.OrdinalIgnoreCase))
    {
        var sessions = context.RequestServices.GetRequiredService<CustomerSessionService>();
        if (!sessions.TryGetCustomerId(ReadBearerToken(context), out _))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new { message = "Phiên khách hàng không hợp lệ hoặc đã hết hạn." });
            return;
        }
    }

    await next();
});

await using (var scope = app.Services.CreateAsyncScope())
{
    var db = scope.ServiceProvider.GetRequiredService<ChatSupportDbContext>();
    await DatabaseInitializer.InitializeAsync(db, app.Environment.ContentRootPath);
}

app.MapGet("/api/health", () => Results.Ok(new
{
    status = "ok",
    service = "ChatSupport.Backend",
    message = "API hệ thống chat hỗ trợ trực tuyến đang hoạt động."
}));

app.MapPost("/api/auth/login", async (LoginRequest request, AdminAccountService accounts, AdminSessionService sessions, ChatSupportDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Password))
        return Results.BadRequest(new { message = "Vui lòng nhập tên đăng nhập và mật khẩu." });

    var account = await accounts.AuthenticateAsync(db, request.Username, request.Password);
    if (account is null)
        return Results.Json(new { message = "Tên đăng nhập hoặc mật khẩu không chính xác." }, statusCode: StatusCodes.Status401Unauthorized);

    return Results.Ok(new LoginResponse("Đăng nhập thành công.", account.DisplayName, account.Username, account.Role, sessions.Create()));
});

app.MapPost("/api/auth/password-recovery/request", async (PasswordRecoveryRequest request, ChatSupportDbContext db, PasswordRecoveryService recovery, ILogger<Program> logger) =>
{
    var channel = request.Channel?.Trim().ToLowerInvariant();
    var destination = request.Destination?.Trim();
    if (channel is not ("email" or "phone") || string.IsNullOrWhiteSpace(destination))
        return Results.BadRequest(new { message = "Nhập email hoặc số điện thoại hợp lệ." });

    (string Type, Guid Id)[] accounts;
    if (channel == "email")
    {
        accounts = (await db.Customers.Where(item => item.Email.ToLower() == destination.ToLower() && item.PasswordHash != null && item.IsActive).Select(item => new { item.Id }).ToListAsync())
            .Select(item => ("customer", item.Id))
            .Concat((await db.StaffMembers.Where(item => item.Email.ToLower() == destination.ToLower() && item.PasswordHash != null).Select(item => new { item.Id }).ToListAsync()).Select(item => ("staff", item.Id))).ToArray();
    }
    else
    {
        var normalizedPhone = NormalizePhone(destination);
        var customers = await db.Customers.Where(item => item.PasswordHash != null && item.IsActive && item.Phone != "").Select(item => new { item.Id, item.Phone }).ToListAsync();
        var staff = await db.StaffMembers.Where(item => item.PasswordHash != null && item.Phone != "").Select(item => new { item.Id, item.Phone }).ToListAsync();
        accounts = customers.Where(item => NormalizePhone(item.Phone) == normalizedPhone).Select(item => ("customer", item.Id))
            .Concat(staff.Where(item => NormalizePhone(item.Phone) == normalizedPhone).Select(item => ("staff", item.Id))).ToArray();
    }

    // Keep the same response whether or not a matching account exists.
    if (accounts.Length == 1)
    {
        try { await recovery.SendAsync(channel, destination, accounts[0].Type, accounts[0].Id); }
        catch (InvalidOperationException ex)
        {
            logger.LogWarning("OTP delivery is not configured for channel {Channel}: {Reason}", channel, ex.Message);
            return Results.Json(new { message = ex.Message }, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "OTP delivery failed for channel {Channel}", channel);
            return Results.Json(new { message = "Không gửi được mã OTP lúc này. Vui lòng thử lại sau." }, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }
    return Results.Ok(new { message = "Nếu thông tin thuộc tài khoản hợp lệ, mã OTP sẽ được gửi đến bạn. Hãy kiểm tra hộp thư hoặc tin nhắn." });
});

app.MapPost("/api/auth/password-recovery/verify", (PasswordRecoveryVerifyRequest request, PasswordRecoveryService recovery) =>
{
    var channel = request.Channel?.Trim().ToLowerInvariant();
    var destination = request.Destination?.Trim();
    if (channel is not ("email" or "phone") || string.IsNullOrWhiteSpace(destination) || string.IsNullOrWhiteSpace(request.Code))
        return Results.BadRequest(new { message = "Nhập thông tin nhận mã và mã OTP." });
    if (!recovery.VerifyCode(channel, destination, request.Code.Trim(), out var resetToken))
        return Results.BadRequest(new { message = "Mã OTP không đúng hoặc đã hết hạn. Hãy yêu cầu mã mới." });
    return Results.Ok(new { resetToken, message = "Mã OTP hợp lệ. Hãy nhập mật khẩu mới." });
});

app.MapPost("/api/auth/password-recovery/reset", async (PasswordRecoveryResetRequest request, PasswordRecoveryService recovery, ChatSupportDbContext db) =>
{
    var channel = request.Channel?.Trim().ToLowerInvariant();
    var destination = request.Destination?.Trim();
    if (channel is not ("email" or "phone") || string.IsNullOrWhiteSpace(destination) || string.IsNullOrWhiteSpace(request.ResetToken))
        return Results.BadRequest(new { message = "Thiếu phiên xác nhận OTP. Hãy xác nhận mã OTP trước." });
    if (string.IsNullOrWhiteSpace(request.NewPassword) || request.NewPassword.Length < 8 || request.NewPassword.Length > 100)
        return Results.BadRequest(new { message = "Mật khẩu mới cần có từ 8 đến 100 ký tự." });
    if (!recovery.TryConsumeResetToken(channel, destination, request.ResetToken, out var accountType, out var accountId))
        return Results.BadRequest(new { message = "Phiên xác nhận OTP không hợp lệ hoặc đã hết hạn. Hãy nhập lại mã OTP." });

    var (salt, hash) = AdminAccountService.HashPassword(request.NewPassword);
    if (accountType == "customer")
    {
        var customer = await db.Customers.FindAsync(accountId);
        if (customer is null || !customer.IsActive) return Results.BadRequest(new { message = "Không thể đặt lại mật khẩu cho tài khoản này." });
        customer.PasswordSalt = salt;
        customer.PasswordHash = hash;
    }
    else if (accountType == "staff")
    {
        var staff = await db.StaffMembers.FindAsync(accountId);
        if (staff is null) return Results.BadRequest(new { message = "Không thể đặt lại mật khẩu cho tài khoản này." });
        staff.PasswordSalt = salt;
        staff.PasswordHash = hash;
    }
    else return Results.BadRequest(new { message = "Không thể đặt lại mật khẩu cho tài khoản này." });
    await db.SaveChangesAsync();
    return Results.Ok(new { message = "Đã đổi mật khẩu. Bạn có thể đăng nhập bằng mật khẩu mới." });
});

app.MapPost("/api/auth/register", async (RegisterRequest request, ChatSupportDbContext db, CustomerSessionService sessions) =>
{
    var fullName = request.FullName?.Trim();
    var email = request.Email?.Trim();
    var phone = request.Phone?.Trim() ?? "";
    if (string.IsNullOrWhiteSpace(fullName) || fullName.Length is < 2 or > 100)
        return Results.BadRequest(new { message = "Họ tên cần có từ 2 đến 100 ký tự." });
    if (string.IsNullOrWhiteSpace(email) || email.Length > 254 || !System.Net.Mail.MailAddress.TryCreate(email, out var parsedEmail) || parsedEmail.Address != email)
        return Results.BadRequest(new { message = "Email chưa đúng định dạng." });
    if (string.IsNullOrWhiteSpace(request.Password) || request.Password.Length < 8 || request.Password.Length > 100)
        return Results.BadRequest(new { message = "Mật khẩu cần có từ 8 đến 100 ký tự." });
    if (phone.Length > 30)
        return Results.BadRequest(new { message = "Số điện thoại không hợp lệ." });
    var customer = await db.Customers.SingleOrDefaultAsync(item => item.Email.ToLower() == email.ToLower());
    if (customer is not null && customer.PasswordHash is not null)
        return Results.Conflict(new { message = "Email này đã được đăng ký. Hãy đăng nhập hoặc dùng email khác." });
    if (customer is { IsActive: false })
        return Results.Conflict(new { message = "Tài khoản này đang bị khóa. Vui lòng liên hệ bộ phận hỗ trợ." });

    var (salt, hash) = AdminAccountService.HashPassword(request.Password);
    if (customer is null)
    {
        customer = new Customer { Id = Guid.NewGuid(), FullName = fullName, Email = email, Phone = phone, CreatedAt = DateTimeOffset.UtcNow, IsActive = true };
        db.Customers.Add(customer);
    }
    customer.FullName = fullName;
    customer.Email = email;
    customer.Phone = phone;
    customer.PasswordSalt = salt;
    customer.PasswordHash = hash;
    try
    {
        await db.SaveChangesAsync();
    }
    catch (DbUpdateException)
    {
        return Results.Conflict(new { message = "Email này đã được đăng ký. Hãy đăng nhập hoặc dùng email khác." });
    }
    return Results.Created("/api/auth/register", new CustomerLoginResponse("Đăng ký thành công.", customer.Id, customer.FullName, customer.Email, "Customer", sessions.Create(customer.Id)));
});

app.MapPost("/api/customer/auth/login", async (CustomerLoginRequest request, ChatSupportDbContext db, CustomerSessionService sessions) =>
{
    var email = request.Email?.Trim();
    if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(request.Password))
        return Results.BadRequest(new { message = "Nhập email và mật khẩu." });
    var customer = await db.Customers.SingleOrDefaultAsync(item => item.Email.ToLower() == email.ToLower());
    if (customer is null || !customer.IsActive || !AdminAccountService.VerifyPassword(request.Password, customer.PasswordSalt, customer.PasswordHash))
        return Results.Json(new { message = "Email hoặc mật khẩu không đúng, hoặc tài khoản chưa được kích hoạt." }, statusCode: StatusCodes.Status401Unauthorized);
    return Results.Ok(new CustomerLoginResponse("Đăng nhập thành công.", customer.Id, customer.FullName, customer.Email, "Customer", sessions.Create(customer.Id)));
});

app.MapPost("/api/customer/auth/logout", (HttpContext context, CustomerSessionService sessions) =>
{
    sessions.Revoke(ReadBearerToken(context));
    return Results.Ok(new { message = "Đã đăng xuất." });
});

app.MapGet("/api/customer/me", async (HttpContext context, CustomerSessionService sessions, ChatSupportDbContext db) =>
{
    sessions.TryGetCustomerId(ReadBearerToken(context), out var customerId);
    var customer = await db.Customers.FindAsync(customerId);
    return customer is null || !customer.IsActive ? Results.NotFound() : Results.Ok(ToCustomerResponse(customer));
});
app.MapPut("/api/customer/me", async (CustomerProfileInput input, HttpContext context, CustomerSessionService sessions, ChatSupportDbContext db) =>
{
    sessions.TryGetCustomerId(ReadBearerToken(context), out var customerId);
    var customer = await db.Customers.FindAsync(customerId);
    if (customer is null || !customer.IsActive) return Results.NotFound();
    var fullName = input.FullName?.Trim();
    var email = input.Email?.Trim();
    var phone = input.Phone?.Trim() ?? "";
    if (string.IsNullOrWhiteSpace(fullName) || fullName.Length is < 2 or > 100 || string.IsNullOrWhiteSpace(email) ||
        email.Length > 254 || !System.Net.Mail.MailAddress.TryCreate(email, out _) || phone.Length > 30)
        return Results.BadRequest(new { message = "Kiểm tra lại họ tên, email và số điện thoại." });
    if (await db.Customers.AnyAsync(item => item.Id != customerId && item.Email.ToLower() == email.ToLower()))
        return Results.Conflict(new { message = "Email này đã được tài khoản khác sử dụng." });
    var oldEmail = customer.Email;
    customer.FullName = fullName;
    customer.Email = email;
    customer.Phone = phone;
    var conversations = await db.Conversations.Where(item => item.CustomerEmail.ToLower() == oldEmail.ToLower()).ToListAsync();
    foreach (var conversation in conversations)
    {
        conversation.CustomerName = fullName;
        conversation.CustomerEmail = email;
        conversation.CustomerPhone = phone;
    }
    await db.SaveChangesAsync();
    return Results.Ok(ToCustomerResponse(customer));
});

app.MapGet("/api/customer/conversations", async (HttpContext context, CustomerSessionService sessions, ChatSupportDbContext db) =>
{
    sessions.TryGetCustomerId(ReadBearerToken(context), out var customerId);
    var customer = await db.Customers.FindAsync(customerId);
    if (customer is null || !customer.IsActive) return Results.NotFound();
    return Results.Ok(await db.Conversations.Where(item => item.CustomerEmail.ToLower() == customer.Email.ToLower())
        .OrderByDescending(item => item.UpdatedAt).ToListAsync());
});
app.MapPost("/api/customer/conversations", async (CustomerRequestInput input, HttpContext context, CustomerSessionService sessions, ChatSupportDbContext db) =>
{
    sessions.TryGetCustomerId(ReadBearerToken(context), out var customerId);
    var customer = await db.Customers.FindAsync(customerId);
    if (customer is null || !customer.IsActive) return Results.NotFound();
    var subject = input.Subject?.Trim();
    var messageText = input.Message?.Trim();
    if (string.IsNullOrWhiteSpace(subject) || subject.Length > 150 || string.IsNullOrWhiteSpace(messageText) || messageText.Length > 5000)
        return Results.BadRequest(new { message = "Nhập chủ đề (tối đa 150 ký tự) và nội dung yêu cầu (tối đa 5.000 ký tự)." });
    var conversation = new Conversation { Id = Guid.NewGuid(), CustomerName = customer.FullName, CustomerEmail = customer.Email, CustomerPhone = customer.Phone, AssignedStaffId = null, Status = "Đang chờ", UpdatedAt = DateTimeOffset.UtcNow };
    db.Conversations.Add(conversation);
    db.Messages.Add(new ChatMessage { Id = Guid.NewGuid(), ConversationId = conversation.Id, Sender = "Khách hàng", SenderId = customer.Id, Text = $"Chủ đề: {subject}\n{messageText}", SentAt = conversation.UpdatedAt });
    await db.SaveChangesAsync();
    return Results.Created($"/api/customer/conversations/{conversation.Id}", conversation);
});
app.MapGet("/api/customer/conversations/{id:guid}/messages", async (Guid id, HttpContext context, CustomerSessionService sessions, ChatSupportDbContext db) =>
{
    sessions.TryGetCustomerId(ReadBearerToken(context), out var customerId);
    var customer = await db.Customers.FindAsync(customerId);
    if (customer is null || !customer.IsActive || !await db.Conversations.AnyAsync(item => item.Id == id && item.CustomerEmail.ToLower() == customer.Email.ToLower())) return Results.NotFound();
    return Results.Ok(await db.Messages.Where(item => item.ConversationId == id).OrderBy(item => item.SentAt)
        .Select(item => new PublicMessageResponse(item.Id, item.Sender, item.Text, item.SentAt, item.AttachmentName)).ToListAsync());
});
app.MapPost("/api/customer/conversations/{id:guid}/messages", async (Guid id, HttpContext context, CustomerSessionService sessions, ChatSupportDbContext db) =>
{
    sessions.TryGetCustomerId(ReadBearerToken(context), out var customerId);
    var customer = await db.Customers.FindAsync(customerId);
    var conversation = await db.Conversations.FindAsync(id);
    if (customer is null || !customer.IsActive || conversation is null || conversation.CustomerEmail.ToLower() != customer.Email.ToLower()) return Results.NotFound();
    if (conversation.Status == "Đã giải quyết") return Results.Conflict(new { message = "Yêu cầu đã kết thúc. Hãy mở yêu cầu mới nếu cần." });
    var form = await context.Request.ReadFormAsync();
    var messageText = form["text"].ToString().Trim();
    var file = form.Files.GetFile("file");
    if (messageText.Length > 5000) return Results.BadRequest(new { message = "Tin nhắn tối đa 5.000 ký tự." });
    if (messageText.Length == 0 && (file is null || file.Length == 0)) return Results.BadRequest(new { message = "Nhập tin nhắn hoặc chọn tệp đính kèm." });
    if (file is not null && file.Length > 10 * 1024 * 1024) return Results.BadRequest(new { message = "Tệp đính kèm tối đa 10 MB." });
    string? attachmentPath = null;
    string? attachmentName = null;
    if (file is not null && file.Length > 0)
    {
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var allowed = new[] { ".png", ".jpg", ".jpeg", ".gif", ".webp", ".pdf", ".txt", ".doc", ".docx", ".xls", ".xlsx" };
        if (!allowed.Contains(extension)) return Results.BadRequest(new { message = "Định dạng tệp chưa được hỗ trợ." });
        attachmentPath = $"{Guid.NewGuid():N}{extension}";
        attachmentName = Path.GetFileName(file.FileName);
        var directory = Path.Combine(app.Environment.ContentRootPath, "App_Data", "attachments");
        Directory.CreateDirectory(directory);
        await using var target = File.Create(Path.Combine(directory, attachmentPath));
        await file.CopyToAsync(target);
    }
    var message = new ChatMessage { Id = Guid.NewGuid(), ConversationId = id, Sender = "Khách hàng", SenderId = customerId, Text = messageText, SentAt = DateTimeOffset.UtcNow, AttachmentPath = attachmentPath, AttachmentName = attachmentName };
    db.Messages.Add(message);
    conversation.UpdatedAt = message.SentAt;
    await db.SaveChangesAsync();
    return Results.Ok(new PublicMessageResponse(message.Id, message.Sender, message.Text, message.SentAt, message.AttachmentName));
});
app.MapGet("/api/customer/messages/{id:guid}/attachment", async (Guid id, HttpContext context, CustomerSessionService sessions, ChatSupportDbContext db) =>
{
    sessions.TryGetCustomerId(ReadBearerToken(context), out var customerId);
    var customer = await db.Customers.FindAsync(customerId);
    var message = await db.Messages.FindAsync(id);
    if (customer is null || !customer.IsActive || message is null || message.AttachmentPath is null ||
        !await db.Conversations.AnyAsync(item => item.Id == message.ConversationId && item.CustomerEmail.ToLower() == customer.Email.ToLower())) return Results.NotFound();
    var path = Path.Combine(app.Environment.ContentRootPath, "App_Data", "attachments", Path.GetFileName(message.AttachmentPath));
    if (!File.Exists(path)) return Results.NotFound();
    return Results.File(path, "application/octet-stream", message.AttachmentName ?? "attachment");
});
app.MapPost("/api/customer/conversations/{id:guid}/rating", async (Guid id, CustomerRatingInput input, HttpContext context, CustomerSessionService sessions, ChatSupportDbContext db) =>
{
    sessions.TryGetCustomerId(ReadBearerToken(context), out var customerId);
    var customer = await db.Customers.FindAsync(customerId);
    var conversation = await db.Conversations.FindAsync(id);
    if (customer is null || conversation is null || conversation.CustomerEmail.ToLower() != customer.Email.ToLower()) return Results.NotFound();
    if (conversation.Status != "Đã giải quyết") return Results.Conflict(new { message = "Chỉ có thể đánh giá yêu cầu đã hoàn thành." });
    if (input.Rating is < 1 or > 5 || input.Comment?.Length > 1000) return Results.BadRequest(new { message = "Đánh giá từ 1 đến 5 sao; nhận xét tối đa 1.000 ký tự." });
    conversation.Rating = input.Rating;
    conversation.RatingComment = input.Comment?.Trim() ?? "";
    await db.SaveChangesAsync();
    return Results.Ok(new { message = "Cảm ơn bạn đã đánh giá dịch vụ." });
});

app.MapPost("/api/auth/logout", (HttpContext context, AdminSessionService sessions) =>
{
    var header = context.Request.Headers.Authorization.ToString();
    sessions.Revoke(header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header[7..] : null);
    return Results.Ok(new { message = "Đã đăng xuất." });
});

app.MapPost("/api/staff/auth/login", async (StaffLoginRequest request, ChatSupportDbContext db, StaffSessionService sessions) =>
{
    var email = request.Email?.Trim();
    if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(request.Password))
        return Results.BadRequest(new { message = "Nhập email và mật khẩu." });
    var staff = await db.StaffMembers.SingleOrDefaultAsync(item => item.Email.ToLower() == email.ToLower());
    if (staff is null || staff.Status == "Tạm khóa" || !AdminAccountService.VerifyPassword(request.Password, staff.PasswordSalt, staff.PasswordHash))
        return Results.Json(new { message = "Email hoặc mật khẩu không đúng, hoặc tài khoản đang bị khóa." }, statusCode: StatusCodes.Status401Unauthorized);
    return Results.Ok(new StaffLoginResponse(staff.Id, staff.FullName, staff.Email, staff.Role, staff.Status, sessions.Create(staff.Id)));
});

app.MapPost("/api/staff/auth/logout", (HttpContext context, StaffSessionService sessions) =>
{
    sessions.Revoke(ReadBearerToken(context));
    return Results.Ok(new { message = "Đã đăng xuất." });
});

app.MapPost("/api/support/requests", async (SupportRequestInput input, ChatSupportDbContext db) =>
{
    var name = input.CustomerName?.Trim();
    var email = input.Email?.Trim();
    var phone = input.Phone?.Trim() ?? "";
    var firstMessage = input.Message?.Trim();
    if (string.IsNullOrWhiteSpace(name) || name.Length > 100 || string.IsNullOrWhiteSpace(email) ||
        !System.Net.Mail.MailAddress.TryCreate(email, out _) || string.IsNullOrWhiteSpace(firstMessage) || firstMessage.Length > 5000)
        return Results.BadRequest(new { message = "Nhập họ tên, email hợp lệ và nội dung yêu cầu (tối đa 5.000 ký tự)." });
    var customer = await db.Customers.FirstOrDefaultAsync(item => item.Email.ToLower() == email.ToLower());
    if (customer is null)
    {
        customer = new Customer { Id = Guid.NewGuid(), FullName = name, Email = email, Phone = phone, CreatedAt = DateTimeOffset.UtcNow, IsActive = true };
        db.Customers.Add(customer);
    }
    else if (!customer.IsActive)
        return Results.BadRequest(new { message = "Tài khoản khách hàng hiện không hoạt động. Vui lòng liên hệ bộ phận hỗ trợ." });
    else
    {
        customer.FullName = name;
        customer.Phone = phone;
    }
    var conversation = new Conversation { Id = Guid.NewGuid(), CustomerName = name, CustomerEmail = email, CustomerPhone = phone, AssignedStaffId = null, Status = "Đang chờ", UpdatedAt = DateTimeOffset.UtcNow };
    db.Conversations.Add(conversation);
    db.Messages.Add(new ChatMessage { Id = Guid.NewGuid(), ConversationId = conversation.Id, Sender = "Khách hàng", SenderId = customer.Id, Text = firstMessage, SentAt = conversation.UpdatedAt });
    await db.SaveChangesAsync();
    return Results.Created($"/api/support/conversations/{conversation.Id}", new { conversation.Id, conversation.CustomerName, conversation.Status, conversation.UpdatedAt });
});
app.MapGet("/api/support/conversations/{id:guid}/messages", async (Guid id, ChatSupportDbContext db) =>
{
    if (!await db.Conversations.AnyAsync(item => item.Id == id)) return Results.NotFound();
    return Results.Ok(await db.Messages.Where(item => item.ConversationId == id).OrderBy(item => item.SentAt)
        .Select(item => new PublicMessageResponse(item.Id, item.Sender, item.Text, item.SentAt, item.AttachmentName)).ToListAsync());
});
app.MapPost("/api/support/conversations/{id:guid}/messages", async (Guid id, PublicMessageInput input, ChatSupportDbContext db) =>
{
    var conversation = await db.Conversations.FindAsync(id);
    if (conversation is null) return Results.NotFound();
    if (conversation.Status == "Đã giải quyết") return Results.Conflict(new { message = "Yêu cầu đã kết thúc. Hãy gửi yêu cầu hỗ trợ mới nếu cần." });
    var text = input.Text?.Trim();
    if (string.IsNullOrWhiteSpace(text) || text.Length > 5000) return Results.BadRequest(new { message = "Tin nhắn cần có nội dung (tối đa 5.000 ký tự)." });
    var message = new ChatMessage { Id = Guid.NewGuid(), ConversationId = id, Sender = "Khách hàng", Text = text, SentAt = DateTimeOffset.UtcNow };
    db.Messages.Add(message);
    conversation.UpdatedAt = message.SentAt;
    await db.SaveChangesAsync();
    return Results.Ok(new PublicMessageResponse(message.Id, message.Sender, message.Text, message.SentAt));
});
app.MapGet("/api/support/messages/{id:guid}/attachment", async (Guid id, ChatSupportDbContext db) =>
{
    var message = await db.Messages.FindAsync(id);
    if (message is null || message.AttachmentPath is null) return Results.NotFound();
    var path = Path.Combine(app.Environment.ContentRootPath, "App_Data", "attachments", Path.GetFileName(message.AttachmentPath));
    if (!File.Exists(path)) return Results.NotFound();
    return Results.File(path, "application/octet-stream", message.AttachmentName ?? "attachment");
});

app.MapGet("/api/staff/me", async (HttpContext context, StaffSessionService sessions, ChatSupportDbContext db) =>
{
    sessions.TryGetStaffId(ReadBearerToken(context), out var staffId);
    var staff = await db.StaffMembers.FindAsync(staffId);
    return staff is null ? Results.NotFound() : Results.Ok(new StaffProfileResponse(staff.Id, staff.FullName, staff.Email, staff.Phone, staff.Role, staff.Status));
});
app.MapPut("/api/staff/me", async (StaffProfileInput input, HttpContext context, StaffSessionService sessions, ChatSupportDbContext db) =>
{
    sessions.TryGetStaffId(ReadBearerToken(context), out var staffId);
    var staff = await db.StaffMembers.FindAsync(staffId);
    if (staff is null) return Results.NotFound();
    var fullName = input.FullName?.Trim();
    if (string.IsNullOrWhiteSpace(fullName) || fullName.Length > 100)
        return Results.BadRequest(new { message = "Họ tên cần có từ 2 đến 100 ký tự." });
    staff.FullName = fullName;
    staff.Phone = input.Phone?.Trim() ?? "";
    if (staff.Phone.Length > 30) return Results.BadRequest(new { message = "Số điện thoại tối đa 30 ký tự." });
    await db.SaveChangesAsync();
    return Results.Ok(new StaffProfileResponse(staff.Id, staff.FullName, staff.Email, staff.Phone, staff.Role, staff.Status));
});
app.MapPut("/api/staff/me/status", async (StaffStatusInput input, HttpContext context, StaffSessionService sessions, ChatSupportDbContext db) =>
{
    sessions.TryGetStaffId(ReadBearerToken(context), out var staffId);
    var staff = await db.StaffMembers.FindAsync(staffId);
    if (staff is null) return Results.NotFound();
    if (input.Status is not ("Đang hoạt động" or "Ngoại tuyến"))
        return Results.BadRequest(new { message = "Trạng thái chỉ có thể là Đang hoạt động hoặc Ngoại tuyến." });
    staff.Status = input.Status;
    await db.SaveChangesAsync();
    return Results.Ok(new StaffProfileResponse(staff.Id, staff.FullName, staff.Email, staff.Phone, staff.Role, staff.Status));
});
app.MapGet("/api/staff/colleagues", async (ChatSupportDbContext db) => Results.Ok(await db.StaffMembers
    .Where(item => item.Status == "Đang hoạt động")
    .OrderBy(item => item.FullName)
    .Select(item => new StaffResponse(item.Id, item.FullName, item.Email, item.Phone, item.Role, item.Status)).ToListAsync()));

app.MapGet("/api/staff/conversations/queue", async (ChatSupportDbContext db) => Results.Ok(await db.Conversations
    .Where(item => item.AssignedStaffId == null && item.Status != "Đã giải quyết")
    .OrderBy(item => item.UpdatedAt).ToListAsync()));
app.MapPost("/api/staff/conversations/{id:guid}/claim", async (Guid id, HttpContext context, StaffSessionService sessions, ChatSupportDbContext db) =>
{
    sessions.TryGetStaffId(ReadBearerToken(context), out var staffId);
    var staff = await db.StaffMembers.FindAsync(staffId);
    var conversation = await db.Conversations.FindAsync(id);
    if (staff is null || conversation is null) return Results.NotFound();
    if (staff.Status != "Đang hoạt động") return Results.Conflict(new { message = "Chuyển sang trạng thái Đang hoạt động để nhận yêu cầu." });
    if (conversation.AssignedStaffId.HasValue || conversation.Status == "Đã giải quyết") return Results.Conflict(new { message = "Yêu cầu đã được nhận hoặc đã giải quyết." });
    conversation.AssignedStaffId = staffId;
    conversation.Status = "Đang xử lý";
    conversation.UpdatedAt = DateTimeOffset.UtcNow;
    await db.SaveChangesAsync();
    return Results.Ok(conversation);
});
app.MapGet("/api/staff/conversations", async (HttpContext context, StaffSessionService sessions, ChatSupportDbContext db) =>
{
    sessions.TryGetStaffId(ReadBearerToken(context), out var staffId);
    return Results.Ok(await db.Conversations.Where(item => item.AssignedStaffId == staffId).OrderByDescending(item => item.UpdatedAt).ToListAsync());
});
app.MapPost("/api/staff/conversations/{id:guid}/handoff", async (Guid id, HandoffInput input, HttpContext context, StaffSessionService sessions, ChatSupportDbContext db) =>
{
    sessions.TryGetStaffId(ReadBearerToken(context), out var staffId);
    var conversation = await db.Conversations.FindAsync(id);
    if (conversation is null || conversation.AssignedStaffId != staffId) return Results.NotFound();
    if (input.StaffId == staffId || !await db.StaffMembers.AnyAsync(item => item.Id == input.StaffId && item.Status == "Đang hoạt động"))
        return Results.BadRequest(new { message = "Chọn một nhân viên khác đang hoạt động." });
    conversation.AssignedStaffId = input.StaffId;
    conversation.UpdatedAt = DateTimeOffset.UtcNow;
    await db.SaveChangesAsync();
    return Results.Ok(conversation);
});
app.MapPost("/api/staff/conversations/{id:guid}/resolve", async (Guid id, HttpContext context, StaffSessionService sessions, ChatSupportDbContext db) =>
{
    sessions.TryGetStaffId(ReadBearerToken(context), out var staffId);
    var conversation = await db.Conversations.FindAsync(id);
    if (conversation is null || conversation.AssignedStaffId != staffId) return Results.NotFound();
    conversation.Status = "Đã giải quyết";
    conversation.UpdatedAt = DateTimeOffset.UtcNow;
    await db.SaveChangesAsync();
    return Results.Ok(conversation);
});
app.MapGet("/api/staff/conversations/{id:guid}/messages", async (Guid id, HttpContext context, StaffSessionService sessions, ChatSupportDbContext db) =>
{
    sessions.TryGetStaffId(ReadBearerToken(context), out var staffId);
    if (!await db.Conversations.AnyAsync(item => item.Id == id && (item.AssignedStaffId == staffId || item.AssignedStaffId == null))) return Results.NotFound();
    return Results.Ok(await db.Messages.Where(item => item.ConversationId == id).OrderBy(item => item.SentAt)
        .Select(item => new StaffMessageResponse(item.Id, item.Sender, item.Text, item.SentAt, item.AttachmentName)).ToListAsync());
});
app.MapPost("/api/staff/conversations/{id:guid}/messages", async (Guid id, HttpContext context, StaffSessionService sessions, ChatSupportDbContext db) =>
{
    sessions.TryGetStaffId(ReadBearerToken(context), out var staffId);
    var staff = await db.StaffMembers.FindAsync(staffId);
    var conversation = await db.Conversations.FindAsync(id);
    if (staff is null || conversation is null || conversation.AssignedStaffId != staffId) return Results.NotFound();
    var form = await context.Request.ReadFormAsync();
    var messageText = form["text"].ToString().Trim();
    var file = form.Files.GetFile("file");
    if (messageText.Length > 5000) return Results.BadRequest(new { message = "Tin nhắn tối đa 5.000 ký tự." });
    if (messageText.Length == 0 && (file is null || file.Length == 0)) return Results.BadRequest(new { message = "Nhập tin nhắn hoặc chọn tệp đính kèm." });
    if (file is not null && file.Length > 10 * 1024 * 1024) return Results.BadRequest(new { message = "Tệp đính kèm tối đa 10 MB." });
    var attachmentPath = (string?)null;
    var attachmentName = (string?)null;
    if (file is not null && file.Length > 0)
    {
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var allowed = new[] { ".png", ".jpg", ".jpeg", ".gif", ".webp", ".pdf", ".txt", ".doc", ".docx", ".xls", ".xlsx" };
        if (!allowed.Contains(extension)) return Results.BadRequest(new { message = "Định dạng tệp chưa được hỗ trợ." });
        attachmentPath = $"{Guid.NewGuid():N}{extension}";
        attachmentName = Path.GetFileName(file.FileName);
        var directory = Path.Combine(app.Environment.ContentRootPath, "App_Data", "attachments");
        Directory.CreateDirectory(directory);
        await using var target = File.Create(Path.Combine(directory, attachmentPath));
        await file.CopyToAsync(target);
    }
    var message = new ChatMessage { Id = Guid.NewGuid(), ConversationId = id, Sender = "Nhân viên hỗ trợ", SenderId = staffId, Text = messageText, SentAt = DateTimeOffset.UtcNow, AttachmentPath = attachmentPath, AttachmentName = attachmentName };
    db.Messages.Add(message);
    conversation.UpdatedAt = message.SentAt;
    await db.SaveChangesAsync();
    return Results.Ok(new StaffMessageResponse(message.Id, message.Sender, message.Text, message.SentAt, message.AttachmentName));
});
app.MapGet("/api/staff/messages/{id:guid}/attachment", async (Guid id, HttpContext context, StaffSessionService sessions, ChatSupportDbContext db) =>
{
    sessions.TryGetStaffId(ReadBearerToken(context), out var staffId);
    var message = await db.Messages.FindAsync(id);
    if (message is null || message.AttachmentPath is null || !await db.Conversations.AnyAsync(item => item.Id == message.ConversationId && item.AssignedStaffId == staffId)) return Results.NotFound();
    var path = Path.Combine(app.Environment.ContentRootPath, "App_Data", "attachments", Path.GetFileName(message.AttachmentPath));
    if (!File.Exists(path)) return Results.NotFound();
    var contentType = Path.GetExtension(path).ToLowerInvariant() switch { ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", ".gif" => "image/gif", ".webp" => "image/webp", ".pdf" => "application/pdf", _ => "application/octet-stream" };
    return Results.File(path, contentType, message.AttachmentName ?? "attachment");
});

app.MapGet("/api/admin/summary", async (ChatSupportDbContext db) => Results.Ok(new AdminSummary(
    await db.Customers.CountAsync(),
    await db.StaffMembers.CountAsync(),
    await db.StaffMembers.CountAsync(item => item.Status == "Đang hoạt động"),
    await db.Conversations.CountAsync(),
    await db.Conversations.CountAsync(item => item.Status == "Đang chờ" || item.Status == "Đang xử lý"),
    await db.Messages.CountAsync())));

app.MapGet("/api/admin/customers", async (ChatSupportDbContext db) => Results.Ok(await db.Customers
    .OrderByDescending(item => item.CreatedAt)
    .Select(item => new CustomerResponse(item.Id, item.FullName, item.Email, item.Phone, item.CreatedAt, item.IsActive))
    .ToListAsync()));
app.MapPost("/api/admin/customers", async (CustomerInput input, ChatSupportDbContext db) =>
{
    if (string.IsNullOrWhiteSpace(input.FullName) || string.IsNullOrWhiteSpace(input.Email))
        return Results.BadRequest(new { message = "Cần nhập họ tên và email khách hàng." });
    var customer = new Customer { Id = Guid.NewGuid(), FullName = input.FullName.Trim(), Email = input.Email.Trim(), Phone = input.Phone?.Trim() ?? "", CreatedAt = DateTimeOffset.UtcNow, IsActive = true };
    db.Customers.Add(customer);
    await db.SaveChangesAsync();
    return Results.Created($"/api/admin/customers/{customer.Id}", ToCustomerResponse(customer));
});
app.MapPut("/api/admin/customers/{id:guid}", async (Guid id, CustomerInput input, ChatSupportDbContext db, CustomerSessionService sessions) =>
{
    var customer = await db.Customers.FindAsync(id);
    if (customer is null) return Results.NotFound();
    var oldEmail = customer.Email;
    customer.FullName = input.FullName.Trim();
    customer.Email = input.Email.Trim();
    customer.Phone = input.Phone?.Trim() ?? "";
    customer.IsActive = input.IsActive;
    var conversations = await db.Conversations.Where(item => item.CustomerEmail.ToLower() == oldEmail.ToLower()).ToListAsync();
    foreach (var conversation in conversations)
    {
        conversation.CustomerName = customer.FullName;
        conversation.CustomerEmail = customer.Email;
        conversation.CustomerPhone = customer.Phone;
    }
    if (!customer.IsActive) sessions.RevokeCustomer(customer.Id);
    await db.SaveChangesAsync();
    return Results.Ok(ToCustomerResponse(customer));
});
app.MapDelete("/api/admin/customers/{id:guid}", async (Guid id, ChatSupportDbContext db, CustomerSessionService sessions) =>
{
    var customer = await db.Customers.FindAsync(id);
    if (customer is null) return Results.NotFound();
    sessions.RevokeCustomer(customer.Id);
    db.Customers.Remove(customer);
    await db.SaveChangesAsync();
    return Results.NoContent();
});

app.MapGet("/api/admin/staff", async (ChatSupportDbContext db) => Results.Ok(await db.StaffMembers.OrderBy(item => item.FullName)
    .Select(item => new StaffResponse(item.Id, item.FullName, item.Email, item.Phone, item.Role, item.Status)).ToListAsync()));
app.MapPost("/api/admin/staff", async (StaffInput input, ChatSupportDbContext db) =>
{
    var fullName = input.FullName?.Trim();
    var email = input.Email?.Trim();
    if (string.IsNullOrWhiteSpace(fullName) || fullName.Length is < 2 or > 100 || string.IsNullOrWhiteSpace(email) ||
        !System.Net.Mail.MailAddress.TryCreate(email, out _) || string.IsNullOrWhiteSpace(input.Password))
        return Results.BadRequest(new { message = "Cần nhập họ tên, email và mật khẩu đăng nhập cho nhân viên." });
    if (!ValidStaffRole(input.Role) || !ValidStaffStatus(input.Status))
        return Results.BadRequest(new { message = "Vai trò hoặc trạng thái nhân viên không hợp lệ." });
    if (input.Phone?.Length > 30) return Results.BadRequest(new { message = "Số điện thoại tối đa 30 ký tự." });
    if (input.Password.Length < 8 || input.Password.Length > 100)
        return Results.BadRequest(new { message = "Mật khẩu nhân viên cần có từ 8 đến 100 ký tự." });
    if (await db.StaffMembers.AnyAsync(item => item.Email.ToLower() == email.ToLower()))
        return Results.Conflict(new { message = "Email nhân viên đã được sử dụng." });
    var (salt, hash) = AdminAccountService.HashPassword(input.Password);
    var staff = new StaffMember { Id = Guid.NewGuid(), FullName = fullName, Email = email, Phone = input.Phone?.Trim() ?? "", Role = input.Role.Trim(), Status = input.Status, PasswordSalt = salt, PasswordHash = hash };
    db.StaffMembers.Add(staff);
    await db.SaveChangesAsync();
    return Results.Created($"/api/admin/staff/{staff.Id}", ToStaffResponse(staff));
});
app.MapPut("/api/admin/staff/{id:guid}", async (Guid id, StaffInput input, ChatSupportDbContext db, StaffSessionService sessions) =>
{
    var staff = await db.StaffMembers.FindAsync(id);
    if (staff is null) return Results.NotFound();
    var fullName = input.FullName?.Trim();
    var email = input.Email?.Trim();
    if (string.IsNullOrWhiteSpace(fullName) || fullName.Length is < 2 or > 100 || string.IsNullOrWhiteSpace(email) || !System.Net.Mail.MailAddress.TryCreate(email, out _))
        return Results.BadRequest(new { message = "Nhập họ tên và email hợp lệ." });
    if (!ValidStaffRole(input.Role) || !ValidStaffStatus(input.Status))
        return Results.BadRequest(new { message = "Vai trò hoặc trạng thái nhân viên không hợp lệ." });
    if (input.Phone?.Length > 30) return Results.BadRequest(new { message = "Số điện thoại tối đa 30 ký tự." });
    if (!string.IsNullOrWhiteSpace(input.Password) && (input.Password.Length < 8 || input.Password.Length > 100))
        return Results.BadRequest(new { message = "Mật khẩu nhân viên cần có từ 8 đến 100 ký tự." });
    if (await db.StaffMembers.AnyAsync(item => item.Id != id && item.Email.ToLower() == email.ToLower()))
        return Results.Conflict(new { message = "Email nhân viên đã được sử dụng." });
    staff.FullName = fullName;
    staff.Email = email;
    staff.Phone = input.Phone?.Trim() ?? "";
    staff.Role = input.Role.Trim();
    staff.Status = input.Status;
    if (!string.IsNullOrWhiteSpace(input.Password))
    {
        var (salt, hash) = AdminAccountService.HashPassword(input.Password);
        staff.PasswordSalt = salt;
        staff.PasswordHash = hash;
    }
    if (staff.Status == "Tạm khóa") sessions.RevokeStaff(staff.Id);
    await db.SaveChangesAsync();
    return Results.Ok(ToStaffResponse(staff));
});
app.MapDelete("/api/admin/staff/{id:guid}", async (Guid id, ChatSupportDbContext db, StaffSessionService sessions) =>
{
    var staff = await db.StaffMembers.FindAsync(id);
    if (staff is null) return Results.NotFound();
    var assignedConversations = await db.Conversations.Where(item => item.AssignedStaffId == id).ToListAsync();
    foreach (var conversation in assignedConversations)
    {
        conversation.AssignedStaffId = null;
        conversation.UpdatedAt = DateTimeOffset.UtcNow;
    }
    sessions.RevokeStaff(id);
    db.StaffMembers.Remove(staff);
    await db.SaveChangesAsync();
    return Results.NoContent();
});

app.MapPost("/api/admin/conversations", async (ConversationInput input, ChatSupportDbContext db) =>
{
    var customerName = input.CustomerName?.Trim();
    if (string.IsNullOrWhiteSpace(customerName) || customerName.Length > 150)
        return Results.BadRequest(new { message = "Cần nhập tên khách hàng (tối đa 150 ký tự)." });
    if (!ValidConversationStatus(input.Status))
        return Results.BadRequest(new { message = "Trạng thái hội thoại không hợp lệ." });
    if (input.AssignedStaffId.HasValue && !await db.StaffMembers.AnyAsync(item => item.Id == input.AssignedStaffId && item.Status == "Đang hoạt động"))
        return Results.BadRequest(new { message = "Chỉ có thể phân công cho nhân viên đang hoạt động." });
    var conversation = new Conversation
    {
        Id = Guid.NewGuid(), CustomerName = customerName, CustomerEmail = input.CustomerEmail?.Trim() ?? "", CustomerPhone = input.CustomerPhone?.Trim() ?? "", AssignedStaffId = input.AssignedStaffId,
        Status = input.Status, UpdatedAt = DateTimeOffset.UtcNow
    };
    db.Conversations.Add(conversation);
    await db.SaveChangesAsync();
    return Results.Created($"/api/admin/conversations/{conversation.Id}", conversation);
});
app.MapPut("/api/admin/conversations/{id:guid}", async (Guid id, ConversationInput input, ChatSupportDbContext db) =>
{
    var conversation = await db.Conversations.FindAsync(id);
    if (conversation is null) return Results.NotFound();
    if (!ValidConversationStatus(input.Status))
        return Results.BadRequest(new { message = "Trạng thái hội thoại không hợp lệ." });
    if (input.AssignedStaffId.HasValue && !await db.StaffMembers.AnyAsync(item => item.Id == input.AssignedStaffId && item.Status == "Đang hoạt động"))
        return Results.BadRequest(new { message = "Chỉ có thể phân công cho nhân viên đang hoạt động." });
    conversation.AssignedStaffId = input.AssignedStaffId;
    conversation.CustomerEmail = input.CustomerEmail?.Trim() ?? "";
    conversation.CustomerPhone = input.CustomerPhone?.Trim() ?? "";
    conversation.Status = input.Status;
    conversation.UpdatedAt = DateTimeOffset.UtcNow;
    await db.SaveChangesAsync();
    return Results.Ok(conversation);
});
app.MapGet("/api/admin/conversations", async (ChatSupportDbContext db) => Results.Ok(await db.Conversations.OrderByDescending(item => item.UpdatedAt).ToListAsync()));
app.MapGet("/api/admin/messages", async (ChatSupportDbContext db) => Results.Ok(await db.Messages.OrderByDescending(item => item.SentAt)
    .Select(item => new AdminMessageResponse(item.Id, item.ConversationId, item.Sender, item.Text, item.SentAt, item.AttachmentName)).ToListAsync()));
app.MapGet("/api/admin/performance", async (ChatSupportDbContext db) =>
{
    var staff = await db.StaffMembers.ToListAsync();
    var conversations = await db.Conversations.ToListAsync();
    var messages = await db.Messages.ToListAsync();
    return Results.Ok(staff.Select(item => new StaffPerformance(
        item.Id, item.FullName, item.Role,
        conversations.Count(conversation => conversation.AssignedStaffId == item.Id),
        messages.Count(message => message.SenderId == item.Id), item.Status)));
});
app.MapGet("/api/admin/settings", async (ChatSupportDbContext db) => Results.Ok(await db.SystemSettings.FirstAsync()));
app.MapPut("/api/admin/settings", async (SystemSettingsInput input, ChatSupportDbContext db) =>
{
    var settings = await db.SystemSettings.FirstAsync();
    settings.SystemName = input.SystemName.Trim();
    settings.SupportEmail = input.SupportEmail.Trim();
    settings.AutoReplyEnabled = input.AutoReplyEnabled;
    settings.WelcomeMessage = input.WelcomeMessage.Trim();
    await db.SaveChangesAsync();
    return Results.Ok(settings);
});

app.Run();

static CustomerResponse ToCustomerResponse(Customer item) =>
    new(item.Id, item.FullName, item.Email, item.Phone, item.CreatedAt, item.IsActive);
static StaffResponse ToStaffResponse(StaffMember item) => new(item.Id, item.FullName, item.Email, item.Phone, item.Role, item.Status);

static bool ValidConversationStatus(string? status) => status is "Đang chờ" or "Đang xử lý" or "Đã giải quyết";
static bool ValidStaffRole(string? role) => role is "Nhân viên hỗ trợ" or "Trưởng nhóm hỗ trợ";
static bool ValidStaffStatus(string? status) => status is "Đang hoạt động" or "Ngoại tuyến" or "Tạm khóa";
static string NormalizePhone(string? phone)
{
    var digits = new string((phone ?? "").Where(char.IsDigit).ToArray());
    if (digits.StartsWith("84") && digits.Length > 2) return $"0{digits[2..]}";
    return digits;
}

static string? ReadBearerToken(HttpContext context)
{
    var header = context.Request.Headers.Authorization.ToString();
    return header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header[7..] : null;
}

internal sealed record LoginRequest(string Username, string Password, bool RememberMe = false);
internal sealed record PasswordRecoveryRequest(string? Channel, string? Destination);
internal sealed record PasswordRecoveryVerifyRequest(string? Channel, string? Destination, string? Code);
internal sealed record PasswordRecoveryResetRequest(string? Channel, string? Destination, string? ResetToken, string? NewPassword);
internal sealed record RegisterRequest(string? FullName, string? Email, string? Phone, string? Password);
internal sealed record CustomerLoginRequest(string? Email, string? Password);
internal sealed record CustomerLoginResponse(string Message, Guid CustomerId, string DisplayName, string Email, string Role, string AccessToken);
internal sealed record CustomerProfileInput(string? FullName, string? Email, string? Phone);
internal sealed record CustomerRequestInput(string? Subject, string? Message);
internal sealed record CustomerRatingInput(int Rating, string? Comment);
internal sealed record CustomerResponse(Guid Id, string FullName, string Email, string Phone, DateTimeOffset CreatedAt, bool IsActive);
internal sealed record StaffResponse(Guid Id, string FullName, string Email, string Phone, string Role, string Status);
internal sealed record ConversationInput(string? CustomerName, string? CustomerEmail, string? CustomerPhone, Guid? AssignedStaffId, string Status);
internal sealed record AdminMessageResponse(Guid Id, Guid ConversationId, string Sender, string Text, DateTimeOffset SentAt, string? AttachmentName);
internal sealed record StaffLoginRequest(string? Email, string? Password);
internal sealed record StaffLoginResponse(Guid StaffId, string DisplayName, string Email, string Role, string Status, string AccessToken);
internal sealed record StaffProfileResponse(Guid Id, string DisplayName, string Email, string Phone, string Role, string Status);
internal sealed record StaffProfileInput(string? FullName, string? Phone);
internal sealed record StaffStatusInput(string Status);
internal sealed record StaffMessageResponse(Guid Id, string Sender, string Text, DateTimeOffset SentAt, string? AttachmentName);
internal sealed record HandoffInput(Guid StaffId);
internal sealed record SupportRequestInput(string? CustomerName, string? Email, string? Phone, string? Message);
internal sealed record PublicMessageInput(string? Text);
internal sealed record PublicMessageResponse(Guid Id, string Sender, string Text, DateTimeOffset SentAt, string? AttachmentName = null);
internal sealed record LoginResponse(string Message, string DisplayName, string Username, string Role, string AccessToken);
internal sealed record SystemSettingsInput(string SystemName, string SupportEmail, bool AutoReplyEnabled, string WelcomeMessage);
