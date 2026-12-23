using System.Net.Http.Json;
using System.Text.Json;

var baseUrl = args.Length > 0 ? args[0] : "http://localhost:5200";
using var http = new HttpClient { BaseAddress = new Uri(baseUrl) };

var jsonOptions = new JsonSerializerOptions { WriteIndented = true };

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

await SendQueryAsync(http, "Truy van 1: Danh sach rut gon (id, title)", compactQuery, jsonOptions);
await SendQueryAsync(http, "Truy van 2: Danh sach day du (id, title, author, year, genre)", fullQuery, jsonOptions);
await SendQueryAsync(http, "Truy van 3: Truy van loi (yeu cau truong price)", invalidQuery, jsonOptions);

static async Task SendQueryAsync(
    HttpClient http,
    string label,
    string query,
    JsonSerializerOptions jsonOptions)
{
    Console.WriteLine(label);
    Console.WriteLine(new string('-', label.Length));

    try
    {
        var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
        GraphqlResponse? body = null;

        try
        {
            body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();
        }
        catch (JsonException)
        {
            // Phản hồi không phải JSON hợp lệ
        }

        if (!response.IsSuccessStatusCode)
        {
            var errorText = body?.Errors is { Length: > 0 }
                ? string.Join("; ", body.Errors)
                : response.ReasonPhrase ?? "Khong ro nguyen nhan";

            Console.WriteLine($"Loi {(int)response.StatusCode}: {errorText}");
            Console.WriteLine();
            return;
        }

        if (body?.Errors is { Length: > 0 })
        {
            Console.WriteLine($"Loi GraphQL: {string.Join("; ", body.Errors)}");
            Console.WriteLine();
            return;
        }

        Console.WriteLine(JsonSerializer.Serialize(body?.Data, jsonOptions));
        Console.WriteLine();
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Loi ket noi may chu ({http.BaseAddress}): {ex.Message}");
        Console.WriteLine();
    }
}

record GraphqlRequest(string Query);

record GraphqlResponse(JsonElement? Data, string[]? Errors);
