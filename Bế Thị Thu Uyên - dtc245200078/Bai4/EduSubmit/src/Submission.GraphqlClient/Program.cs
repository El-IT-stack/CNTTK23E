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

// 1. Ba khối kết quả truy vấn (Bước 6)
var compactRawJson = await SendGraphqlQueryAsync(http, "Truy van gon cho danh sach bai tap", compactQuery);
await SendGraphqlQueryAsync(http, "Truy van cho bang dieu khien giang vien", dashboardQuery);
await SendGraphqlQueryAsync(http, "Truy van loi - truong khong ho tro", invalidQuery);

// 2. So sánh kích thước phản hồi REST vs GraphQL (Bước 7)
var restRawJson = await http.GetStringAsync("/api/assignments");

int restBytes = Encoding.UTF8.GetByteCount(restRawJson);
int graphqlBytes = Encoding.UTF8.GetByteCount(compactRawJson);
double savedPercent = (1.0 - (double)graphqlBytes / restBytes) * 100;

Console.WriteLine("=== So sanh kich thuoc phan hoi cho man hinh danh sach ===");
Console.WriteLine($"REST   GET  /api/assignments : {restBytes} byte (du moi truong)");
Console.WriteLine($"GraphQL POST /graphql        : {graphqlBytes} byte (id, title, isOpen)");
Console.WriteLine($"Tiet kiem                    : {savedPercent:F1}%");

static async Task<string> SendGraphqlQueryAsync(HttpClient http, string label, string query)
{
    Console.WriteLine($"=== {label} ===");

    using var response = await http.PostAsJsonAsync("/graphql", new { query });
    var rawJson = await response.Content.ReadAsStringAsync();

    Console.WriteLine($"HTTP {(int)response.StatusCode} {response.StatusCode}");

    using var doc = JsonDocument.Parse(rawJson);
    Console.WriteLine(JsonSerializer.Serialize(doc, new JsonSerializerOptions
    {
        WriteIndented = true
    }));
    Console.WriteLine();

    return rawJson;
}