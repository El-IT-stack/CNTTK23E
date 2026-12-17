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
    title
    price
  }
}
""";

try
{
    await SendQueryAsync(http, "Truy van rut gon - chi can id va title", compactQuery, jsonOptions);
    await SendQueryAsync(http, "Truy van day du - tat ca cac truong", fullQuery, jsonOptions);
    await SendQueryAsync(http, "Truy van loi - yeu cau truong khong ho tro", invalidQuery, jsonOptions);
}
catch (HttpRequestException ex)
{
    Console.WriteLine($"Khong the ket noi den may chu tai {baseUrl}. Hay kiem tra BookGraphql.Api da chay chua.");
    Console.WriteLine($"Chi tiet: {ex.Message}");
}

static async Task SendQueryAsync(
    HttpClient http,
    string title,
    string query,
    JsonSerializerOptions jsonOptions)
{
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));

    var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
    GraphqlResponse? body = null;
    try
    {
        body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();
    }
    catch
    {
        // Phản hồi không phải JSON hợp lệ
    }

    if (!response.IsSuccessStatusCode)
    {
        var errorText = body?.Errors is { Length: > 0 }
            ? string.Join("; ", body.Errors)
            : await response.Content.ReadAsStringAsync();
        Console.WriteLine($"Loi {(int)response.StatusCode}: {errorText}");
        Console.WriteLine();
        return;
    }

    if (body?.Errors is { Length: > 0 })
    {
        Console.WriteLine($"Co loi trong phan hoi: {string.Join("; ", body.Errors)}");
    }

    Console.WriteLine(JsonSerializer.Serialize(body?.Data, jsonOptions));
    Console.WriteLine();
}

record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, string[]? Errors);
