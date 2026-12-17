using System.Diagnostics;
using System.Net.Http.Json;
using System.Text.Json;

var graphqlUrl = args.ElementAtOrDefault(0) ?? "http://localhost:5000/graphql";
var restUrl = args.ElementAtOrDefault(1) ?? "http://localhost:5000/api/assignments";
using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };

var studentQuery = "query { assignments { id title isOpen } }";
var teacherQuery = "query { assignments { id title dueDate submissionCount } }";
var invalidQuery = "query { assignments { id score } }";

await SendGraphqlAsync(studentQuery, "=== Truy vấn 1 - danh sách bài tập ===");
await SendGraphqlAsync(teacherQuery, "=== Truy vấn 2 - thông tin hạn nộp ===");
await SendGraphqlAsync(invalidQuery, "=== Truy vấn 3 - trường không hỗ trợ ===");

    Console.WriteLine("\n=== So sánh kích thước phản hồi ===");
try
{
    var graphqlWatch = Stopwatch.StartNew();
    long graphqlBytes = 0;
    for (var i = 0; i < 10; i++)
    {
        using var response = await http.PostAsJsonAsync(graphqlUrl, new { query = "query { assignments { id title } }" });
        var body = await response.Content.ReadAsByteArrayAsync(); graphqlBytes += body.Length;
        if (!response.IsSuccessStatusCode) throw new HttpRequestException("GraphQL comparison request failed.");
    }
    graphqlWatch.Stop();

    var restWatch = Stopwatch.StartNew();
    long restBytes = 0;
    for (var i = 0; i < 10; i++)
    {
        using var response = await http.GetAsync(restUrl);
        var body = await response.Content.ReadAsByteArrayAsync(); restBytes += body.Length;
        if (!response.IsSuccessStatusCode) throw new HttpRequestException("REST comparison request failed.");
    }
    restWatch.Stop();
    Console.WriteLine($"REST: {restBytes / 10} byte; 3 assignments.");
    Console.WriteLine($"GraphQL: {graphqlBytes / 10} byte; 3 assignments.");
    Console.WriteLine($"Chênh lệch dung lượng: {(1 - (double)graphqlBytes / Math.Max(1, restBytes)) * 100:F1}%.");
    Console.WriteLine($"Thời gian: REST {restWatch.ElapsedMilliseconds} ms; GraphQL {graphqlWatch.ElapsedMilliseconds} ms.");
}
catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
{
    Console.WriteLine($"Khong the do: {exception.Message}");
}

async Task SendGraphqlAsync(string query, string title)
{
    Console.WriteLine($"\n{title}");
    Console.WriteLine(query);
    try
    {
        using var response = await http.PostAsJsonAsync(graphqlUrl, new { query });
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        if (!response.IsSuccessStatusCode)
        {
            var errors = json.TryGetProperty("errors", out var errorValues) ? errorValues.ToString() : "Khong co errors.";
            Console.WriteLine($"HTTP {(int)response.StatusCode} {response.StatusCode}");
            Console.WriteLine($"Errors: {errors}");
            return;
        }
        Console.WriteLine($"HTTP {(int)response.StatusCode} {response.StatusCode}");
        Console.WriteLine($"Data: {JsonSerializer.Serialize(json.GetProperty("data"))}");
    }
    catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or JsonException)
    {
        Console.WriteLine($"Khong ket noi duoc den {graphqlUrl}: {exception.Message}");
    }
}
