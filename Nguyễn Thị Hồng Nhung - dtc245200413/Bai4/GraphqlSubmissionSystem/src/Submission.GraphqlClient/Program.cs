using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

var baseUrl = args.Length > 0 ? args[0] : "http://localhost:5000";
using var http = new HttpClient { BaseAddress = new Uri(baseUrl) };
var jsonOptions = new JsonSerializerOptions { WriteIndented = true };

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

await SendGraphqlQueryAsync(http, "Truy van gon cho danh sach bai tap (SV)", compactQuery, jsonOptions);
await SendGraphqlQueryAsync(http, "Truy van cho bang dieu khien giang vien (GV + maxPoints)", dashboardQuery, jsonOptions);
await SendGraphqlQueryAsync(http, "Truy van loi - truong khong ho tro", invalidQuery, jsonOptions);

var restRaw = await http.GetStringAsync("/api/assignments");
var gqlRes = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(compactQuery));
var gqlRaw = await gqlRes.Content.ReadAsStringAsync();

Console.WriteLine("So sanh kich thuoc phan hoi cho man hinh danh sach");
Console.WriteLine($"REST    GET /api/assignments : {Encoding.UTF8.GetByteCount(restRaw)} byte (du moi truong)");
Console.WriteLine($"GraphQL POST /graphql        : {Encoding.UTF8.GetByteCount(gqlRaw)} byte (id, title, isOpen)");

static async Task SendGraphqlQueryAsync(HttpClient http, string title, string query, JsonSerializerOptions options)
{
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));

    try
    {
        var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
        var body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();

        if (!response.IsSuccessStatusCode)
        {
            var errMsg = body?.Errors != null ? string.Join("; ", body.Errors.Select(e => e.Message)) : "Loi khong xac dinh";
            Console.WriteLine($"Loi {(int)response.StatusCode}: {errMsg}");
            Console.WriteLine();
            return;
        }

        Console.WriteLine(JsonSerializer.Serialize(body?.Data, options));
        Console.WriteLine();
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Loi ket noi may chu: {ex.Message}");
    }
}

record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, GraphqlError[]? Errors);
record GraphqlError(string Message);