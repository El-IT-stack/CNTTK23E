using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

var baseUrl = args.Length > 0 ? args[0] : "http://localhost:5000";
using var http = new HttpClient { BaseAddress = new Uri(baseUrl) };

// 1. Truy vấn gọn cho màn hình danh sách sinh viên
var compactQuery = """
query {
  assignments {
    id
    title
    isOpen
  }
}
""";

// 2. Truy vấn cho bảng điều khiển giảng viên (kèm trường tính ra submissionCount và maxPoints)
var dashboardQuery = """
query {
  assignments {
    id
    title
    dueDate
    maxPoints
    submissionCount
  }
}
""";

// 3. Truy vấn lỗi (yêu cầu trường không tồn tại trong lược đồ)
var invalidQuery = """
query {
  assignments {
    id
    score
  }
}
""";

try
{
    await SendGraphqlQueryAsync(http, "1. Truy van gon cho danh sach bai tap (SV)", compactQuery);
    await SendGraphqlQueryAsync(http, "2. Truy van cho bang dieu khien giang vien (GV)", dashboardQuery);
    await SendGraphqlQueryAsync(http, "3. Truy van loi (truong khong ho tro)", invalidQuery);

    // Đo kích thước byte phản hồi REST vs GraphQL cho màn hình danh sách
    Console.WriteLine("=== SO SANH KICH THUOC PHAN HOI (BYTE) ===");
    var restBytes = await http.GetByteArrayAsync("/api/assignments");

    var gqlHttpRes = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(compactQuery));
    var gqlBytes = await gqlHttpRes.Content.ReadAsByteArrayAsync();

    var savedPercent = (1.0 - (double)gqlBytes.Length / restBytes.Length) * 100;
    Console.WriteLine($"REST GET /api/assignments : {restBytes.Length} byte (du moi truong)");
    Console.WriteLine($"GraphQL POST /graphql     : {gqlBytes.Length} byte (id, title, isOpen)");
    Console.WriteLine($"-> GraphQL nhe hon REST   : {savedPercent:F1}%");
}
catch (HttpRequestException ex)
{
    Console.WriteLine($"Loi ket noi may chu ({baseUrl}): {ex.Message}");
}

static async Task SendGraphqlQueryAsync(HttpClient http, string label, string query)
{
    Console.WriteLine($"=== {label} ===");
    var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
    var body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();

    if (!response.IsSuccessStatusCode)
    {
        var errorText = body?.Errors is { Length: > 0 }
            ? string.Join("; ", body.Errors)
            : response.ReasonPhrase;
        Console.WriteLine($"Loi {(int)response.StatusCode}: {errorText}\n");
        return;
    }

    var formattedJson = JsonSerializer.Serialize(
        body?.Data,
        new JsonSerializerOptions { WriteIndented = true });
    Console.WriteLine($"{formattedJson}\n");
}

record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, string[]? Errors);