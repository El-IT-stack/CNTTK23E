using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

var baseUrl = args.Length > 0 ? args[0] : "http://localhost:5000";
using var http = new HttpClient { BaseAddress = new Uri(baseUrl) };

// Man hinh 1: Danh sach cho sinh vien
var compactQuery = """
query {
  assignments {
    id
    title
    isOpen
  }
}
""";

// Man hinh 2: Bang dieu khien giang vien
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

// Man hinh 3: Truy van loi (truong khong ho tro)
var invalidQuery = """
query {
  assignments {
    id
    score
  }
}
""";

await SendGraphqlQueryAsync(http, "Man hinh 1 - Danh sach cho sinh vien (id, title, isOpen)", compactQuery);
await SendGraphqlQueryAsync(http, "Man hinh 2 - Bang dieu khien giang vien (id, title, dueDate, submissionCount)", dashboardQuery);
await SendGraphqlQueryAsync(http, "Man hinh 3 - Truy van loi (truong khong ho tro: score)", invalidQuery);
await CompareResponseSizesAsync(http, compactQuery);

static async Task SendGraphqlQueryAsync(HttpClient http, string title, string query)
{
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));

    try
    {
        var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
        var rawJson = await response.Content.ReadAsStringAsync();

        using var doc = JsonDocument.Parse(rawJson);
        var root = doc.RootElement;

        // Kiem tra errors truoc khi doc data
        if (root.TryGetProperty("errors", out var errorsElement)
            && errorsElement.ValueKind == JsonValueKind.Array
            && errorsElement.GetArrayLength() > 0)
        {
            var messages = errorsElement
                .EnumerateArray()
                .Select(e => e.GetString())
                .Where(m => !string.IsNullOrWhiteSpace(m));
            Console.WriteLine($"Loi {(int)response.StatusCode}: {string.Join("; ", messages)}");
            Console.WriteLine();
            return;
        }

        if (!response.IsSuccessStatusCode)
        {
            Console.WriteLine($"Loi {(int)response.StatusCode}: {response.ReasonPhrase}");
            Console.WriteLine();
            return;
        }

        if (root.TryGetProperty("data", out var dataElement))
        {
            var prettyJson = JsonSerializer.Serialize(
                dataElement,
                new JsonSerializerOptions { WriteIndented = true });
            Console.WriteLine(prettyJson);
        }
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Loi ket noi: {ex.Message}");
    }
    catch (JsonException ex)
    {
        Console.WriteLine($"Loi phan tich JSON: {ex.Message}");
    }

    Console.WriteLine();
}

static async Task CompareResponseSizesAsync(HttpClient http, string compactQuery)
{
    const string header = "So sanh kich thuoc phan hoi cho man hinh danh sach (UTF-8 byte)";
    Console.WriteLine(header);
    Console.WriteLine(new string('-', header.Length));

    try
    {
        var restResponse = await http.GetAsync("/api/assignments");
        restResponse.EnsureSuccessStatusCode();
        var restJson = await restResponse.Content.ReadAsStringAsync();
        var restBytes = Encoding.UTF8.GetByteCount(restJson);

        var graphqlResponse = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(compactQuery));
        graphqlResponse.EnsureSuccessStatusCode();
        var graphqlJson = await graphqlResponse.Content.ReadAsStringAsync();
        var graphqlBytes = Encoding.UTF8.GetByteCount(graphqlJson);

        var savedPercent = restBytes > 0
            ? (1.0 - (double)graphqlBytes / restBytes) * 100.0
            : 0.0;

        Console.WriteLine($"REST    GET  /api/assignments : {restBytes} byte (du moi truong)");
        Console.WriteLine($"GraphQL POST /graphql         : {graphqlBytes} byte (id, title, isOpen)");
        Console.WriteLine($"Tiet kiem                     : {restBytes - graphqlBytes} byte ({savedPercent:F1}%)");
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Loi ket noi khi do kich thuoc: {ex.Message}");
    }

    Console.WriteLine();
}

record GraphqlRequest(string Query);
