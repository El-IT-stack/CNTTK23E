using Microsoft.AspNetCore.DataProtection;
using ChatSupport.Frontend;
using ChatSupport.Frontend.Components;

var builder = WebApplication.CreateBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddConsole();
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(builder.Environment.ContentRootPath, ".keys")));

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();
var backendBaseAddress = new Uri(builder.Configuration["Backend:BaseUrl"] ?? "http://127.0.0.1:5131/");
builder.Services.AddHttpClient("ChatSupportBackend", client => client.BaseAddress = backendBaseAddress)
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        UseProxy = !backendBaseAddress.IsLoopback
    });
builder.Services.AddScoped<AdminSessionState>();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found");
if (!app.Environment.IsDevelopment())
{
    app.UseHttpsRedirection();
}

app.UseAntiforgery();

app.MapStaticAssets();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
