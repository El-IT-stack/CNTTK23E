using System.Text;
using Booking.Api.Auth;
using Booking.Api.Background;
using Booking.Api.Data;
using Booking.Api.Endpoints;
using Booking.Api.GraphQL;
using Booking.Contracts;
using Booking.Contracts.Database;
using Booking.Contracts.Grpc;
using Booking.Contracts.Messaging;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// Cấu hình dịch vụ
builder.Services.Configure<RabbitMqOptions>(builder.Configuration.GetSection(RabbitMqOptions.SectionName));
builder.Services.AddSingleton<ClinicRepository>();
builder.Services.AddSingleton<JwtService>();
builder.Services.AddSingleton<OutboxState>();
builder.Services.AddHostedService<OutboxDispatcher>();

// Chương 5: Đăng ký gRPC Client tới Schedule.Grpc (HTTP/2)
var grpcUrl = builder.Configuration["Services:ScheduleGrpcUrl"] ?? "http://127.0.0.1:5201";
builder.Services.AddGrpcClient<ClinicScheduleService.ClinicScheduleServiceClient>(o =>
{
    o.Address = new Uri(grpcUrl);
});

// JWT Auth
var jwtSecret = builder.Configuration["Jwt:Secret"] ?? "AnTamCare_Dev_Jwt_Secret_Key_At_Least_32_Chars_2026!";
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret))
        };
    });
builder.Services.AddAuthorization();

// CORS
builder.Services.AddCors(o => o.AddDefaultPolicy(p =>
    p.SetIsOriginAllowed(_ => true).AllowAnyHeader().AllowAnyMethod().AllowCredentials()));

// Chương 4: GraphQL Server (HotChocolate) kèm DataLoader, Auth & giới hạn độ sâu truy vấn
builder.Services
    .AddGraphQLServer()
    .AddAuthorization()
    .AddQueryType<ClinicQuery>()
    .AddDataLoader<DoctorQueueDataLoader>()
    .AddMaxExecutionDepthRule(6);

// Swagger / OpenAPI (Chương 2)
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "An Tâm Care — Appointment & Queue API",
        Version = "v1",
        Description = "Đề tài 09: RESTful API + GraphQL + gRPC Client + RabbitMQ Outbox (Chương 1–9)"
    });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "Bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Nhập JWT token (không cần gõ chữ Bearer)."
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        [new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = []
    });
});

var app = builder.Build();

// Khởi tạo / migration MySQL 8.4 (Laragon) khi ứng dụng chạy
var connStr = app.Configuration.GetConnectionString("DefaultConnection");
if (!string.IsNullOrWhiteSpace(connStr))
{
    try
    {
        await DatabaseBootstrap.InitializeAsync(connStr, app.Logger);
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex,
            "Chưa kết nối được MySQL (Laragon). Vui lòng bật MySQL cổng 3306 rồi khởi động lại hoặc kiểm tra /health/ready.");
    }
}

// Middleware gắn CorrelationId & xử lý lỗi tập trung (Chương 2 & 8)
app.Use(async (ctx, next) =>
{
    var corrId = ctx.Request.Headers["X-Correlation-Id"].FirstOrDefault();
    if (string.IsNullOrWhiteSpace(corrId)) corrId = Guid.NewGuid().ToString("N");
    ctx.Items["CorrelationId"] = corrId;
    ctx.Response.Headers["X-Correlation-Id"] = corrId;

    try
    {
        await next();
    }
    catch (BusinessException ex)
    {
        ctx.Response.StatusCode = ex.StatusCode;
        await ctx.Response.WriteAsJsonAsync(new ApiError(ex.Code, ex.Message, corrId));
    }
    catch (Exception ex)
    {
        app.Logger.LogError(ex, "Unhandled error correlationId={CorrelationId} path={Path}", corrId, ctx.Request.Path);
        ctx.Response.StatusCode = 500;
        await ctx.Response.WriteAsJsonAsync(new ApiError("INTERNAL_ERROR", "Đã xảy ra lỗi hệ thống. Vui lòng thử lại sau.", corrId));
    }
});

app.UseCors();
app.UseDefaultFiles();
app.UseStaticFiles();
app.UseAuthentication();
app.UseAuthorization();

app.UseSwagger();
app.UseSwaggerUI(c =>
{
    c.SwaggerEndpoint("/swagger/v1/swagger.json", "An Tâm Care API v1");
    c.RoutePrefix = "swagger";
});

app.MapAllEndpoints();
app.MapGraphQL("/graphql");

app.Run();

public partial class Program;
