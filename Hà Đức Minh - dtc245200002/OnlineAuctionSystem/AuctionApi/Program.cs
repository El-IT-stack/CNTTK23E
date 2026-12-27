using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Auction.Grpc;
using Dapper;
using Grpc.Net.Client;
using MySqlConnector;
using RabbitMQ.Client;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.UseUrls("http://localhost:5000");

var connStr = builder.Configuration.GetConnectionString("MySql")!;
var rabbitHost = builder.Configuration["RabbitMQ:HostName"] ?? "localhost";
var grpcUrl = builder.Configuration["Grpc:BidValidationUrl"] ?? "http://localhost:5001";
var tokenSecret = Encoding.UTF8.GetBytes(builder.Configuration["Auth:Secret"] ?? "OnlineAuctionSystem-Secret-Key-2026!");

builder.Services.AddSignalR();
builder.Services.AddHostedService<RabbitMqConsumer>();
builder.Services.AddSingleton(_ =>
{
    var channel = GrpcChannel.ForAddress(grpcUrl);
    return new BidValidation.BidValidationClient(channel);
});

var app = builder.Build();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapHub<AuctionHub>("/hubs/auction");

string HashPassword(string password) =>
    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(password))).ToLowerInvariant();

string Base64UrlEncode(byte[] bytes) =>
    Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

byte[] Base64UrlDecode(string input)
{
    var s = input.Replace('-', '+').Replace('_', '/');
    switch (s.Length % 4)
    {
        case 2: s += "=="; break;
        case 3: s += "="; break;
    }
    return Convert.FromBase64String(s);
}

string CreateToken(AuthUser user)
{
    var payload = new TokenPayload(user.Id, user.Username, user.FullName, user.Role,
        DateTimeOffset.UtcNow.AddHours(24).ToUnixTimeSeconds());
    var payloadBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload));
    var payloadPart = Base64UrlEncode(payloadBytes);
    using var hmac = new HMACSHA256(tokenSecret);
    var sigPart = Base64UrlEncode(hmac.ComputeHash(Encoding.UTF8.GetBytes(payloadPart)));
    return $"{payloadPart}.{sigPart}";
}

AuthUser? GetCurrentUser(HttpContext ctx)
{
    var authHeader = ctx.Request.Headers.Authorization.FirstOrDefault();
    if (string.IsNullOrWhiteSpace(authHeader) || !authHeader.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        return null;

    var token = authHeader["Bearer ".Length..].Trim();
    var parts = token.Split('.');
    if (parts.Length != 2) return null;

    using var hmac = new HMACSHA256(tokenSecret);
    var expectedSig = Base64UrlEncode(hmac.ComputeHash(Encoding.UTF8.GetBytes(parts[0])));
    if (!CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(expectedSig), Encoding.UTF8.GetBytes(parts[1])))
        return null;

    try
    {
        var payload = JsonSerializer.Deserialize<TokenPayload>(Base64UrlDecode(parts[0]));
        if (payload is null || payload.Exp < DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            return null;
        return new AuthUser(payload.Id, payload.Username, payload.FullName, payload.Role);
    }
    catch
    {
        return null;
    }
}

(AuthUser? user, IResult? error) RequireRole(HttpContext ctx, params string[] allowedRoles)
{
    var user = GetCurrentUser(ctx);
    if (user is null)
        return (null, Results.Json(new { error = "Vui lòng đăng nhập để thực hiện thao tác này." }, statusCode: 401));
    if (allowedRoles.Length > 0 && !allowedRoles.Contains(user.Role))
        return (null, Results.Json(new { error = "Bạn không có quyền thực hiện thao tác này." }, statusCode: 403));
    return (user, null);
}

void PublishEvent(object payload)
{
    var factory = new ConnectionFactory { HostName = rabbitHost };
    using var conn = factory.CreateConnection();
    using var ch = conn.CreateModel();
    ch.ExchangeDeclare("auction_events", ExchangeType.Fanout, durable: true);
    var body = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload));
    ch.BasicPublish("auction_events", "", null, body);
}

// --- Auth APIs ---
app.MapPost("/auth/login", async (LoginDto req) =>
{
    if (string.IsNullOrWhiteSpace(req.Username) || string.IsNullOrWhiteSpace(req.Password))
        return Results.BadRequest(new { error = "Vui lòng nhập đầy đủ tên đăng nhập và mật khẩu." });

    await using var db = new MySqlConnection(connStr);
    var userRow = await db.QueryFirstOrDefaultAsync<UserDbRow>(
        "SELECT id, username, password_hash, full_name, role, is_active FROM users WHERE username = @Username",
        new { Username = req.Username.Trim() });

    if (userRow is null || userRow.password_hash != HashPassword(req.Password))
        return Results.Json(new { error = "Sai tên đăng nhập hoặc mật khẩu." }, statusCode: 401);

    if (!userRow.is_active)
        return Results.Json(new { error = "Tài khoản đã bị khóa. Vui lòng liên hệ Admin." }, statusCode: 403);

    var user = new AuthUser(userRow.id, userRow.username, userRow.full_name, userRow.role);
    return Results.Ok(new { token = CreateToken(user), user });
});

app.MapPost("/auth/register", async (RegisterDto req) =>
{
    var username = req.Username?.Trim() ?? "";
    var fullName = req.FullName?.Trim() ?? "";
    var password = req.Password ?? "";

    if (username.Length < 3 || password.Length < 4 || string.IsNullOrWhiteSpace(fullName))
        return Results.BadRequest(new { error = "Tên đăng nhập (>=3 ký tự), mật khẩu (>=4 ký tự) và họ tên không được để trống." });

    await using var db = new MySqlConnection(connStr);
    var exists = await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM users WHERE username = @username", new { username });
    if (exists > 0)
        return Results.BadRequest(new { error = "Tên đăng nhập đã tồn tại." });

    var id = await db.ExecuteScalarAsync<int>(@"
        INSERT INTO users (username, password_hash, full_name, role)
        VALUES (@username, @hash, @fullName, 'CUSTOMER');
        SELECT LAST_INSERT_ID();",
        new { username, hash = HashPassword(password), fullName });

    var user = new AuthUser(id, username, fullName, "CUSTOMER");
    return Results.Created($"/admin/users/{id}", new { token = CreateToken(user), user });
});

app.MapGet("/auth/me", (HttpContext ctx) =>
{
    var user = GetCurrentUser(ctx);
    return user is null ? Results.Unauthorized() : Results.Ok(user);
});

// --- Admin User Management APIs ---
app.MapGet("/admin/users", async (HttpContext ctx) =>
{
    var (_, err) = RequireRole(ctx, "ADMIN");
    if (err is not null) return err;

    await using var db = new MySqlConnection(connStr);
    var users = await db.QueryAsync(
        "SELECT id, username, full_name, role, is_active, created_at FROM users ORDER BY id ASC");
    return Results.Ok(users);
});

app.MapPost("/admin/users", async (HttpContext ctx, AdminCreateUserDto req) =>
{
    var (_, err) = RequireRole(ctx, "ADMIN");
    if (err is not null) return err;

    var username = req.Username?.Trim() ?? "";
    var fullName = req.FullName?.Trim() ?? "";
    var password = req.Password ?? "";
    var role = (req.Role ?? "CUSTOMER").ToUpperInvariant();

    if (username.Length < 3 || password.Length < 4 || string.IsNullOrWhiteSpace(fullName))
        return Results.BadRequest(new { error = "Thông tin tài khoản không hợp lệ." });

    if (role is not ("ADMIN" or "MANAGER" or "CUSTOMER"))
        return Results.BadRequest(new { error = "Vai trò phải là ADMIN, MANAGER hoặc CUSTOMER." });

    await using var db = new MySqlConnection(connStr);
    var exists = await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM users WHERE username = @username", new { username });
    if (exists > 0)
        return Results.BadRequest(new { error = "Tên đăng nhập đã tồn tại." });

    var id = await db.ExecuteScalarAsync<int>(@"
        INSERT INTO users (username, password_hash, full_name, role)
        VALUES (@username, @hash, @fullName, @role);
        SELECT LAST_INSERT_ID();",
        new { username, hash = HashPassword(password), fullName, role });

    return Results.Created($"/admin/users/{id}", new { id, username, fullName, role, isActive = true });
});

app.MapPatch("/admin/users/{id:int}/toggle", async (HttpContext ctx, int id) =>
{
    var (current, err) = RequireRole(ctx, "ADMIN");
    if (err is not null) return err;
    if (current!.Id == id)
        return Results.BadRequest(new { error = "Không thể tự khóa tài khoản đang đăng nhập." });

    await using var db = new MySqlConnection(connStr);
    var affected = await db.ExecuteAsync("UPDATE users SET is_active = NOT is_active WHERE id = @id", new { id });
    return affected == 0 ? Results.NotFound() : Results.Ok(new { id });
});

// --- Auction APIs ---
// 1. POST /auctions (ADMIN, MANAGER)
app.MapPost("/auctions", async (HttpContext ctx, CreateAuctionDto req) =>
{
    var (_, err) = RequireRole(ctx, "ADMIN", "MANAGER");
    if (err is not null) return err;

    await using var db = new MySqlConnection(connStr);
    var id = await db.ExecuteScalarAsync<int>(@"
        INSERT INTO auctions (product_name, description, start_price, current_price, min_increment, start_time, end_time, status)
        VALUES (@ProductName, @Description, @StartPrice, @StartPrice, @MinIncrement, @StartTime, @EndTime, 'OPEN');
        SELECT LAST_INSERT_ID();", req);
    return Results.Created($"/auctions/{id}", new { id });
});

// 2. GET /auctions
app.MapGet("/auctions", async () =>
{
    await using var db = new MySqlConnection(connStr);
    var list = await db.QueryAsync("SELECT * FROM auctions ORDER BY id DESC");
    return Results.Ok(list);
});

// 3. GET /auctions/{id}
app.MapGet("/auctions/{id:int}", async (int id) =>
{
    await using var db = new MySqlConnection(connStr);
    var item = await db.QueryFirstOrDefaultAsync("SELECT * FROM auctions WHERE id = @id", new { id });
    return item is null ? Results.NotFound() : Results.Ok(item);
});

// 4. POST /auctions/{id}/bids (CUSTOMER only)
app.MapPost("/auctions/{id:int}/bids", async (HttpContext ctx, int id, PlaceBidDto req, BidValidation.BidValidationClient grpc) =>
{
    var (user, err) = RequireRole(ctx, "CUSTOMER");
    if (err is not null) return err;

    var bidderName = string.IsNullOrWhiteSpace(req.BidderName) ? user!.FullName : req.BidderName.Trim();

    await using var db = new MySqlConnection(connStr);
    var auction = await db.QueryFirstOrDefaultAsync("SELECT * FROM auctions WHERE id = @id", new { id });
    if (auction is null) return Results.NotFound(new { error = "Không tìm thấy phiên đấu giá." });

    var check = await grpc.ValidateBidAsync(new ValidateBidRequest
    {
        AuctionId = id,
        BidderName = bidderName,
        BidAmount = (double)req.Amount,
        CurrentPrice = (double)auction.current_price,
        MinIncrement = (double)auction.min_increment,
        Status = (string)auction.status,
        EndTimeIso = ((DateTime)auction.end_time).ToString("O")
    });

    if (!check.IsValid)
        return Results.BadRequest(new { error = check.Reason });

    await db.ExecuteAsync(@"
        INSERT INTO bids (auction_id, bidder_name, amount) VALUES (@id, @bidderName, @Amount);
        UPDATE auctions SET current_price = @Amount, highest_bidder = @bidderName WHERE id = @id;",
        new { id, bidderName, req.Amount });

    PublishEvent(new
    {
        EventType = "BidAccepted",
        AuctionId = id,
        BidderName = bidderName,
        req.Amount,
        Message = $"{bidderName} đã trả giá {req.Amount:N0} VNĐ",
        EventTime = DateTime.Now
    });

    return Results.Ok(new { message = "Trả giá thành công", currentPrice = req.Amount, highestBidder = bidderName });
});

// 5. GET /auctions/{id}/bids
app.MapGet("/auctions/{id:int}/bids", async (int id) =>
{
    await using var db = new MySqlConnection(connStr);
    var bids = await db.QueryAsync(
        "SELECT * FROM bids WHERE auction_id = @id ORDER BY id DESC", new { id });
    return Results.Ok(bids);
});

// 6. POST /auctions/{id}/end (ADMIN, MANAGER)
app.MapPost("/auctions/{id:int}/end", async (HttpContext ctx, int id) =>
{
    var (_, err) = RequireRole(ctx, "ADMIN", "MANAGER");
    if (err is not null) return err;

    await using var db = new MySqlConnection(connStr);
    var auction = await db.QueryFirstOrDefaultAsync("SELECT * FROM auctions WHERE id = @id", new { id });
    if (auction is null) return Results.NotFound();

    string winner = auction.highest_bidder ?? "Không có người thắng";
    await db.ExecuteAsync(
        "UPDATE auctions SET status = 'ENDED', winner_name = @winner WHERE id = @id",
        new { id, winner });

    PublishEvent(new
    {
        EventType = "AuctionEnded",
        AuctionId = id,
        BidderName = winner,
        Amount = (decimal)auction.current_price,
        Message = $"Phiên đấu giá kết thúc. Người thắng: {winner}",
        EventTime = DateTime.Now
    });

    return Results.Ok(new { auctionId = id, status = "ENDED", winner, finalPrice = auction.current_price });
});

// 7. DELETE /auctions/{id} (ADMIN only)
app.MapDelete("/auctions/{id:int}", async (HttpContext ctx, int id) =>
{
    var (_, err) = RequireRole(ctx, "ADMIN");
    if (err is not null) return err;

    await using var db = new MySqlConnection(connStr);
    var affected = await db.ExecuteAsync("DELETE FROM auctions WHERE id = @id", new { id });
    return affected == 0 ? Results.NotFound() : Results.Ok(new { deletedId = id });
});

// 8. GET /auctions/{id}/audit (ADMIN, MANAGER)
app.MapGet("/auctions/{id:int}/audit", async (HttpContext ctx, int id) =>
{
    var (_, err) = RequireRole(ctx, "ADMIN", "MANAGER");
    if (err is not null) return err;

    await using var db = new MySqlConnection(connStr);
    var logs = await db.QueryAsync(
        "SELECT * FROM audit_logs WHERE auction_id = @id ORDER BY id DESC", new { id });
    return Results.Ok(logs);
});

app.Run();

record AuthUser(int Id, string Username, string FullName, string Role);
record TokenPayload(int Id, string Username, string FullName, string Role, long Exp);
record UserDbRow(int id, string username, string password_hash, string full_name, string role, bool is_active);
record LoginDto(string Username, string Password);
record RegisterDto(string Username, string Password, string FullName);
record AdminCreateUserDto(string Username, string Password, string FullName, string Role);
record CreateAuctionDto(string ProductName, string Description, decimal StartPrice,
                        decimal MinIncrement, DateTime StartTime, DateTime EndTime);
record PlaceBidDto(string? BidderName, decimal Amount);
