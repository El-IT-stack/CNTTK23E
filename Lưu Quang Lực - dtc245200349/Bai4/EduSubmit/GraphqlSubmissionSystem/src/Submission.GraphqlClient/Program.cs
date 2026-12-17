using System.Net.Http.Json;
using System.Text.Json;

var url = args.FirstOrDefault(a => a.StartsWith("http", StringComparison.OrdinalIgnoreCase)) ?? "http://localhost:5000";
if (!Uri.TryCreate(url, UriKind.Absolute, out var endpoint) || (endpoint.Scheme != "http" && endpoint.Scheme != "https"))
{
    Console.Error.WriteLine("URL may chu khong hop le.");
    return 1;
}
using var http = new HttpClient { BaseAddress = endpoint, Timeout = TimeSpan.FromSeconds(10) };
try
{
    await SendQueryAsync(http, "Danh sach sinh vien", "query { assignments { id title isOpen } }");
    await SendQueryAsync(http, "Bang dieu khien giang vien", "query { assignments { id title dueDate submissionCount } }");
    await SendQueryAsync(http, "Truy van loi", "query { assignments { id score } }");
    await MeasureAsync(http, 1, "id title isOpen");
    if (args.Contains("--benchmark")) await MeasureAsync(http, 10, "id title");
    return 0;
}
catch (HttpRequestException ex)
{
    Console.Error.WriteLine($"Loi ket noi: {ex.Message}");
    return 1;
}
catch (TaskCanceledException)
{
    Console.Error.WriteLine("Qua thoi gian cho may chu.");
    return 1;
}
catch (JsonException ex)
{
    Console.Error.WriteLine($"Phan hoi khong phai JSON hop le: {ex.Message}");
    return 1;
}

static async Task SendQueryAsync(HttpClient http, string title, string query)
{
    Console.WriteLine($"\n=== {title} ===");
    using var response = await http.PostAsJsonAsync("/graphql", new { query });
    Console.WriteLine($"HTTP {(int)response.StatusCode}");
    var body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();
    if (body is null)
    {
        Console.WriteLine("Phan hoi rong.");
        return;
    }
    if (body.Errors is { Length: > 0 })
        Console.WriteLine("errors: " + string.Join("; ", body.Errors));
    if (!response.IsSuccessStatusCode) return;
    if (body.Data is { ValueKind: not JsonValueKind.Null } data)
        Console.WriteLine(JsonSerializer.Serialize(data, new JsonSerializerOptions { WriteIndented = true }));
}
static async Task MeasureAsync(HttpClient http, int count, string fields)
{
    long restBytes = 0, graphqlBytes = 0;
    var restTime = TimeSpan.Zero;
    var graphqlTime = TimeSpan.Zero;
    // Moi phan hoi duoc doc het. Do byte than phan hoi UTF-8, khong tinh header/request.
    for (var i = 0; i < count; i++)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        using var rest = await http.GetAsync("/api/assignments");
        rest.EnsureSuccessStatusCode();
        restBytes += (await rest.Content.ReadAsByteArrayAsync()).Length;
        restTime += timer.Elapsed;
        timer.Restart();
        using var graphql = await http.PostAsJsonAsync("/graphql", new { query = "query { assignments { " + fields + " } }" });
        graphql.EnsureSuccessStatusCode();
        graphqlBytes += (await graphql.Content.ReadAsByteArrayAsync()).Length;
        graphqlTime += timer.Elapsed;
    }
    Console.WriteLine($"\nSo sanh {count} lan, truong: {fields}");
    Console.WriteLine($"REST: {restBytes} byte; {restTime.TotalMilliseconds:F2} ms");
    Console.WriteLine($"GraphQL: {graphqlBytes} byte; {graphqlTime.TotalMilliseconds:F2} ms");
    Console.WriteLine($"Giam {(1 - (double)graphqlBytes / restBytes) * 100:F2}% byte than phan hoi; so do localhost, khong ket luan GraphQL luon nhanh hon.");
}
public sealed record GraphqlResponse(JsonElement? Data, string[]? Errors);
