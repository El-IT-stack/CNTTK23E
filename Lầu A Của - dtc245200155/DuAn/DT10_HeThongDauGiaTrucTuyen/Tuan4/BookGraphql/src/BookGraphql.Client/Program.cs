using System.Net.Http.Json;
using System.Text.Json;

var baseUrl = args.FirstOrDefault() ?? "http://localhost:5200";

using var http = new HttpClient
{
    BaseAddress = new Uri(baseUrl),
    Timeout = TimeSpan.FromSeconds(5)
};

var jsonOptions = new JsonSerializerOptions { WriteIndented = true };

// 1. Truy van rut gon (chi lay id va title)
var compactQuery = """
query {
  books {
    id
    title
  }
}
""";

// 2. Truy van day du (lay ca 5 truong)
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

// 3. Truy van loi (chua truong "price" khong ton tai trong luoc do)
var invalidQuery = """
query {
  books {
    id
    price
  }
}
""";

var ok = await SendQueryAsync(http, "1. Truy van rut gon (compactQuery)", compactQuery, jsonOptions);
if (ok)
{
    await SendQueryAsync(http, "2. Truy van day du (fullQuery)", fullQuery, jsonOptions);
    await SendQueryAsync(http, "3. Truy van loi (invalidQuery)", invalidQuery, jsonOptions);
}

static async Task<bool> SendQueryAsync(
    HttpClient http,
    string title,
    string query,
    JsonSerializerOptions jsonOptions)
{
    Console.WriteLine($"=== {title} ===");

    try
    {
        using var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
        var body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();

        if (!response.IsSuccessStatusCode)
        {
            var errorMsg = body?.Errors is { Length: > 0 }
                ? string.Join("; ", body.Errors)
                : "Loi khong xac dinh";
            Console.WriteLine($"Loi {(int)response.StatusCode}: {errorMsg}\n");
            return true;
        }

        var prettyJson = JsonSerializer.Serialize(body?.Data, jsonOptions);
        Console.WriteLine(prettyJson + "\n");
        return true;
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"HttpRequestException: {ex.Message}\n");
        return false;
    }
}

record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, string[]? Errors);
