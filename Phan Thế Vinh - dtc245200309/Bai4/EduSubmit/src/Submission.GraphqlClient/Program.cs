using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

Console.OutputEncoding = Encoding.UTF8;

using var client = new HttpClient
{
    BaseAddress = new Uri("http://localhost:5000")
};

Console.WriteLine("=== EduSubmit GraphQL Client ===");
Console.WriteLine($"Target API: {client.BaseAddress}");
Console.WriteLine();

// 1. Màn hình danh sách SV: id, title, isOpen
const string studentQuery = "{ assignments { id title isOpen } }";
var studentResult = await ExecuteGraphqlAsync(client, "1. Màn hình danh sách SV", studentQuery);
PrintAssignments(studentResult.Json);

// 2. Bảng điều khiển GV: id, title, dueDate, submissionCount, maxPoints
const string lecturerQuery = "{ assignments { id title dueDate submissionCount maxPoints } }";
var lecturerResult = await ExecuteGraphqlAsync(client, "2. Bảng điều khiển GV", lecturerQuery);
PrintAssignments(lecturerResult.Json);

// 3. Truy vấn lỗi: trường 'score' không được hỗ trợ -> bắt HTTP 400, không sập chương trình
const string invalidQuery = "{ assignments { id title score } }";
var errorResult = await ExecuteGraphqlAsync(client, "3. Truy vấn lỗi (trường 'score')", invalidQuery);
PrintErrors(errorResult.StatusCode, errorResult.Json);

// 4. Đo hiệu năng / dung lượng: REST GET /api/assignments vs GraphQL màn hình SV
Console.WriteLine("=== So sánh dung lượng phản hồi (REST vs GraphQL) ===");
var restResponse = await client.GetAsync("/api/assignments");
restResponse.EnsureSuccessStatusCode();
var restJson = await restResponse.Content.ReadAsStringAsync();

var restBytes = Encoding.UTF8.GetByteCount(restJson);
var graphqlBytes = Encoding.UTF8.GetByteCount(studentResult.RawJson);
var savedBytes = restBytes - graphqlBytes;
var reductionPercent = restBytes > 0 ? (double)savedBytes / restBytes * 100.0 : 0.0;

Console.WriteLine($"REST    (GET /api/assignments)      : {restBytes,5} bytes");
Console.WriteLine($"GraphQL (Màn hình danh sách SV)     : {graphqlBytes,5} bytes");
Console.WriteLine($"Tiết kiệm                           : {savedBytes,5} bytes ({reductionPercent:F2}%)");

static async Task<(HttpStatusCode StatusCode, string RawJson, JsonElement Json)> ExecuteGraphqlAsync(
    HttpClient client,
    string label,
    string query)
{
    Console.WriteLine($"--- {label} ---");
    Console.WriteLine($"Query: {query}");

    using var response = await client.PostAsJsonAsync("/graphql", new { query });
    var rawJson = await response.Content.ReadAsStringAsync();
    using var document = JsonDocument.Parse(rawJson);

    Console.WriteLine($"HTTP Status: {(int)response.StatusCode} {response.StatusCode}");
    return (response.StatusCode, rawJson, document.RootElement.Clone());
}

static void PrintAssignments(JsonElement root)
{
    if (!root.TryGetProperty("data", out var data) ||
        data.ValueKind != JsonValueKind.Object ||
        !data.TryGetProperty("assignments", out var assignments))
    {
        Console.WriteLine("Không tìm thấy dữ liệu assignments.");
        Console.WriteLine();
        return;
    }

    foreach (var item in assignments.EnumerateArray())
    {
        var fields = item.EnumerateObject()
            .Select(prop => $"{prop.Name}={prop.Value}")
            .ToArray();
        Console.WriteLine($"  - {string.Join(" | ", fields)}");
    }

    Console.WriteLine();
}

static void PrintErrors(HttpStatusCode statusCode, JsonElement root)
{
    if (statusCode == HttpStatusCode.BadRequest &&
        root.TryGetProperty("errors", out var errors) &&
        errors.ValueKind == JsonValueKind.Array)
    {
        foreach (var err in errors.EnumerateArray())
        {
            var message = err.TryGetProperty("message", out var msgProp)
                ? msgProp.GetString()
                : err.ToString();
            Console.WriteLine($"  [Lỗi {(int)statusCode}] {message}");
        }
    }
    else
    {
        Console.WriteLine($"  Phản hồi không mong đợi: {root}");
    }

    Console.WriteLine();
}
