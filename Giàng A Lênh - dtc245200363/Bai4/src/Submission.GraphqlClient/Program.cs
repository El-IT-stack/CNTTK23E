using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

var baseUrl = (Environment.GetEnvironmentVariable("EDUSUBMIT_URL") ?? "http://localhost:5000").TrimEnd('/');
using var http = new HttpClient { BaseAddress = new Uri(baseUrl), Timeout = TimeSpan.FromSeconds(10) };

Console.WriteLine($"EduSubmit client -> {baseUrl}");
await ShowGraphqlAsync("Danh sach sinh vien", "query { assignments { id title isOpen } }");
await ShowGraphqlAsync("Bang dieu khien giang vien", "query { assignments { id title dueDate submissionCount maxPoints } }");
await ShowGraphqlAsync("Luot nop (truy van long)", "query { assignments(isOpen: true) { title submissions { studentCode status } } }");
await ShowGraphqlAsync("Loc bang bien", "query ($open: Boolean!) { assignments(isOpen: $open) { id title } }",
    new Dictionary<string, object?> { ["open"] = true });
await ShowGraphqlAsync("Truy van sai de xem errors", "query { assignments { id score } }");
await MeasureAsync();

async Task ShowGraphqlAsync(string label, string query, object? variables = null)
{
    Console.WriteLine($"\n--- {label} ---");
    using var response = await http.PostAsJsonAsync("/graphql", new { query, variables });
    var body = await response.Content.ReadAsStringAsync();
    Console.WriteLine($"HTTP {(int)response.StatusCode} {response.StatusCode}");
    try
    {
        using var document = JsonDocument.Parse(body);
        Console.WriteLine(JsonSerializer.Serialize(document.RootElement, new JsonSerializerOptions { WriteIndented = true }));
    }
    catch (JsonException) { Console.WriteLine(body); }
}

async Task MeasureAsync()
{
    const int iterations = 10;
    const string query = "query { assignments { id title } }";
    var graphqlPayload = JsonSerializer.SerializeToUtf8Bytes(new { query });
    long restBytes = 0, graphqlBytes = 0;
    var restTimer = Stopwatch.StartNew();
    for (var i = 0; i < iterations; i++)
    {
        using var response = await http.GetAsync("/api/assignments");
        response.EnsureSuccessStatusCode();
        var bytes = await response.Content.ReadAsByteArrayAsync();
        restBytes += bytes.Length;
    }
    restTimer.Stop();

    var graphqlTimer = Stopwatch.StartNew();
    for (var i = 0; i < iterations; i++)
    {
        using var content = new ByteArrayContent(graphqlPayload);
        content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
        using var response = await http.PostAsync("/graphql", content);
        response.EnsureSuccessStatusCode();
        var bytes = await response.Content.ReadAsByteArrayAsync();
        graphqlBytes += bytes.Length;
    }
    graphqlTimer.Stop();

    Console.WriteLine($"\n--- Do kich thuoc va thoi gian ({iterations} lan, cung may) ---");
    Console.WriteLine($"REST     GET /api/assignments: {restBytes:N0} response bytes, {restTimer.Elapsed.TotalMilliseconds:F1} ms");
    Console.WriteLine($"GraphQL  POST /graphql:       {graphqlBytes:N0} response bytes, {graphqlTimer.Elapsed.TotalMilliseconds:F1} ms");
    Console.WriteLine("So sanh chi tinh byte phan hoi; chua tinh request body GraphQL.");
}
