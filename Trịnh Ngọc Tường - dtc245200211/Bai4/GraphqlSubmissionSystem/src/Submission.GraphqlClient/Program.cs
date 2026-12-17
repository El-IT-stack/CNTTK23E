using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

var baseUrl = args.Length > 0 ? args[0].TrimEnd('/') : "http://localhost:5000";

using var http = new HttpClient
{
    BaseAddress = new Uri(baseUrl)
};

// Bước 6: Hai truy vấn cho 2 màn hình + 1 truy vấn lỗi (đọc errors đúng cách)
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
    maxPoints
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

// Bước 7: Đo và so sánh số byte phản hồi giữa REST và GraphQL cho màn hình danh sách
await CompareResponseBytesAsync(http, compactQuery);

static async Task SendGraphqlQueryAsync(HttpClient http, string title, string query)
{
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));

    try
    {
        var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
        var body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();

        // Kiểm tra mã trạng thái và Errors trước khi dùng Data
        if (!response.IsSuccessStatusCode)
        {
            var errMsg = body?.Errors is { Length: > 0 }
                ? string.Join("; ", body.Errors)
                : response.ReasonPhrase;
            Console.WriteLine($"Loi {(int)response.StatusCode}: {errMsg}");
            Console.WriteLine();
            return;
        }

        if (body?.Errors is { Length: > 0 })
        {
            Console.WriteLine($"Errors: {string.Join("; ", body.Errors)}");
            Console.WriteLine();
            return;
        }

        var formatted = JsonSerializer.Serialize(
            body?.Data,
            new JsonSerializerOptions { WriteIndented = true });
        Console.WriteLine(formatted);
        Console.WriteLine();
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"HttpRequestException: {ex.Message}");
        Console.WriteLine();
    }
}

static async Task CompareResponseBytesAsync(HttpClient http, string compactQuery)
{
    Console.WriteLine("So sanh kich thuoc phan hoi cho man hinh danh sach");
    Console.WriteLine("-------------------------------------------------");

    try
    {
        var restJson = await http.GetStringAsync("/api/assignments");
        var restBytes = Encoding.UTF8.GetByteCount(restJson);

        var graphqlResp = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(compactQuery));
        var graphqlJson = await graphqlResp.Content.ReadAsStringAsync();
        var graphqlBytes = Encoding.UTF8.GetByteCount(graphqlJson);

        var savedPercent = restBytes > 0
            ? (1.0 - (double)graphqlBytes / restBytes) * 100
            : 0;

        Console.WriteLine($"REST    GET  /api/assignments : {restBytes} byte (du moi truong)");
        Console.WriteLine($"GraphQL POST /graphql         : {graphqlBytes} byte (id, title, isOpen)");
        Console.WriteLine($"Nhe hon                       : {savedPercent:F1}%");
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Khong the do byte do loi ket noi: {ex.Message}");
    }
}

record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, string[]? Errors);
