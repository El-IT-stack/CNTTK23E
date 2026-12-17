using System.Net.Http.Json;
using System.Text.Json;

var apiBaseUrl = args.Length > 0 ? args[0].TrimEnd('/') : "http://localhost:5200";
using var http = new HttpClient { BaseAddress = new Uri(apiBaseUrl) };

// 4.2.3 & 4.2.5: Truy van 1 – danh sach sach dang rut gon, chi can id va title
var compactQuery = """
query {
  books {
    id
    title
  }
}
""";

// 4.2.3 & 4.2.5: Truy van 2 – danh sach day du, kem author, year va genre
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

// 4.2.5: Truy van 3 – chua truong khong duoc ho tro de kiem tra xu ly loi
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

// 4.2.5: Gui truy van, doc phan hoi va xu ly loi
static async Task SendQueryAsync(HttpClient http, string title, string query)
{
    Console.WriteLine();
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));
    Console.WriteLine(query);

    try
    {
        var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
        var rawBody = await response.Content.ReadAsStringAsync();

        GraphqlResponse? body = null;
        if (!string.IsNullOrWhiteSpace(rawBody))
        {
            try
            {
                body = JsonSerializer.Deserialize<GraphqlResponse>(
                    rawBody,
                    new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }
            catch (JsonException)
            {
                // Phan hoi khong phai JSON (vi du: 404/500 dang text)
            }
        }

        if (!response.IsSuccessStatusCode)
        {
            var errMsg = body?.Errors is { Length: > 0 }
                ? string.Join(", ", body.Errors)
                : (string.IsNullOrWhiteSpace(rawBody) ? response.ReasonPhrase : rawBody);
            Console.WriteLine($"Loi {(int)response.StatusCode}: {errMsg}");
            return;
        }

        if (body?.Errors is { Length: > 0 })
        {
            Console.WriteLine($"Loi GraphQL: {string.Join(", ", body.Errors)}");
        }

        var json = JsonSerializer.Serialize(
            body?.Data,
            new JsonSerializerOptions { WriteIndented = true });
        Console.WriteLine(json);
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Loi mang (khong ket noi duoc toi {http.BaseAddress}): {ex.Message}");
    }
}

record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, string[]? Errors);
