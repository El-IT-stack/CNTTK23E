
using System.Net.Http.Json;
using System.Text;

var baseUrl = args.Length > 0
    ? args[0]
    : "http://localhost:5000";

using var http = new HttpClient
{
    BaseAddress = new Uri(baseUrl)
};

// Truy van 1: Danh sach rut gon cho sinh vien
var studentQuery = """
query {
    assignments {
        id
        title
        isOpen
    }
}
""";

// Truy van 2: Dashboard day du cho giang vien
var teacherQuery = """
query {
    assignments {
        id
        title
        dueDate
        submissionCount
    }
}
""";

// Truy van 3: Co truong khong duoc ho tro
var invalidQuery = """
query {
    assignments {
        id
        title
        score
    }
}
""";

await SendQueryAsync(
    http,
    "TRUY VAN 1 - Danh sach bai tap cho sinh vien",
    studentQuery
);

await SendQueryAsync(
    http,
    "TRUY VAN 2 - Dashboard cho giang vien",
    teacherQuery
);

await SendQueryAsync(
    http,
    "TRUY VAN 3 - Kiem tra truong khong ho tro",
    invalidQuery
);

static async Task SendQueryAsync(
    HttpClient http,
    string title,
    string query
)
{
    Console.WriteLine();
    Console.WriteLine("========================================");
    Console.WriteLine(title);
    Console.WriteLine("========================================");

    try
    {
        using var response = await http.PostAsJsonAsync(
            "/graphql",
            new GraphqlRequest(query)
        );

        var responseBytes = await response.Content.ReadAsByteArrayAsync();
        var responseText = Encoding.UTF8.GetString(responseBytes);

        Console.WriteLine($"HTTP Status: {(int)response.StatusCode}");
        Console.WriteLine($"Response size: {responseBytes.Length} bytes");
        Console.WriteLine(responseText);
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine("Khong ket noi duoc API: " + ex.Message);
    }
}

record GraphqlRequest(string Query);
