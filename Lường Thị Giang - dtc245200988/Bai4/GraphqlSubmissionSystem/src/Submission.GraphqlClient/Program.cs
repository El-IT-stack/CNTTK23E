using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

using var http = new HttpClient
{
    BaseAddress = new Uri("http://localhost:5000")
};

var compactQuery = """
query {
  assignments {
    id
    title
    isOpen
  }
}
""";

var dashboardQuery = """
query {
  assignments {
    id
    title
    dueDate
    submissionCount
  }
}
""";

var invalidQuery = """
query {
  assignments {
    id
    score
  }
}
""";

await SendGraphqlQueryAsync(http, "Truy van gon cho danh sach bai tap", compactQuery);
await SendGraphqlQueryAsync(http, "Truy van cho bang dieu khien giang vien", dashboardQuery);
await SendGraphqlQueryAsync(http, "Truy van loi - truong khong ho tro", invalidQuery);

// So sánh kích thước phản hồi giữa REST truyền thống và GraphQL cho màn hình danh sách
var restJson = await http.GetStringAsync("/api/assignments");
var restBytes = Encoding.UTF8.GetByteCount(restJson);

var gqlResponse = await http.PostAsJsonAsync("/graphql", new { query = compactQuery });
var gqlJson = await gqlResponse.Content.ReadAsStringAsync();
var gqlBytes = Encoding.UTF8.GetByteCount(gqlJson);

var savedPercent = (1.0 - (double)gqlBytes / restBytes) * 100;

Console.WriteLine("==================================================");
Console.WriteLine("So sanh kich thuoc phan hoi cho man hinh danh sach");
Console.WriteLine($"REST    GET  /api/assignments : {restBytes} byte (du moi truong)");
Console.WriteLine($"GraphQL POST /graphql         : {gqlBytes} byte (id, title, isOpen)");
Console.WriteLine($"GraphQL tiet kiem duoc        : {savedPercent:F1}% dung luong mang");

static async Task SendGraphqlQueryAsync(HttpClient http, string title, string query)
{
    Console.WriteLine("==================================================");
    Console.WriteLine($"Kich ban: {title}");

    var response = await http.PostAsJsonAsync("/graphql", new { query });
    var rawJson = await response.Content.ReadAsStringAsync();

    Console.WriteLine($"HTTP Status: {(int)response.StatusCode} {response.StatusCode}");

    using var doc = JsonDocument.Parse(rawJson);
    var prettyJson = JsonSerializer.Serialize(doc.RootElement, new JsonSerializerOptions
    {
        WriteIndented = true
    });

    Console.WriteLine(prettyJson);
}