using System.Net.Http.Json;
using System.Text.Json;

var baseUrl = args.Length > 0 ? args[0].TrimEnd('/') : "http://localhost:5200";

using var http = new HttpClient
{
    BaseAddress = new Uri(baseUrl)
};

// Bước 8: 3 truy vấn minh họa (rút gọn, đầy đủ, và truy vấn lỗi)
var compactQuery = """
query {
  books {
    id
    title
  }
}
""";

var fullQuery = """
query {
  books {
    id
    title
    author
    year
    genre
  }
}
""";

var invalidQuery = """
query {
  books {
    id
    price
  }
}
""";

await SendQueryAsync(http, "Truy van rut gon - chi can id va title", compactQuery);
await SendQueryAsync(http, "Truy van day du - tat ca cac truong", fullQuery);
await SendQueryAsync(http, "Truy van loi - yeu cau truong khong ho tro", invalidQuery);

static async Task SendQueryAsync(HttpClient http, string title, string query)
{
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));

    try
    {
        var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
        var body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();

        // Kiểm tra mã trạng thái và Errors trước khi đọc Data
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

        var json = JsonSerializer.Serialize(
            body?.Data,
            new JsonSerializerOptions { WriteIndented = true });
        Console.WriteLine(json);
        Console.WriteLine();
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"HttpRequestException: {ex.Message}");
        Console.WriteLine();
    }
}

record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, string[]? Errors);
