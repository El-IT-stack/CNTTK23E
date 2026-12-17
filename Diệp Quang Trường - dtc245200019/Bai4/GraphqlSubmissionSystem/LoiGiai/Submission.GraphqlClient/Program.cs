using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

Console.OutputEncoding = Encoding.UTF8;

var serverUrl = args.Length > 0 ? args[0] : "http://localhost:5000";
using var http = new HttpClient { BaseAddress = new Uri(serverUrl) };

// 1. BT2: Truy van long (assignments + submissions)
var nestedQuery = """
{
  assignments(isOpen: true) {
    id
    title
    maxPoints
    submissions {
      studentCode
      status
    }
  }
}
""";
await SendAsync(http, "BT2 - Truy van long (dang mo, kem submissions va maxPoints)", nestedQuery);

// 2. Variable: truy van 1 bai tap theo $id
var varQuery = """
query ChiTiet($id: ID!) {
  assignment(id: $id) {
    title
    dueDate
    submissions {
      studentCode
      status
    }
  }
}
""";
await SendAsync(http, "Variable - Chi tiet bai tap id = 2", varQuery, new { id = 2 });

// 3. Alias: 2 danh sach (dangMo va daDong) trong cung 1 luot di-ve
var aliasQuery = """
query {
  dangMo: assignments(isOpen: true) { id title }
  daDong: assignments(isOpen: false) { id title }
}
""";
await SendAsync(http, "Alias - Hai danh sach dangMo & daDong trong 1 luot goi", aliasQuery);

// 4. Mutation: SV003 nop vao bai 2 -> 200 OK; nop vao bai 3 (da dong) -> 400
var mutationQuery = """
mutation Nop($a: ID!, $c: String!) {
  submitAssignment(assignmentId: $a, studentCode: $c) {
    studentCode
    status
  }
}
""";
await SendAsync(http, "Mutation - Nop bai 2 cho SV003", mutationQuery, new { a = 2, c = "SV003" });
await SendAsync(http, "Mutation - Nop vao bai 3 da dong (loi nghiep vu 400)", mutationQuery, new { a = 3, c = "SV004" });

// 5. BT3: Do hieu nang 10 lan goi REST GET /api/assignments vs GraphQL POST /graphql
await BenchmarkRestVsGraphqlAsync(http);

static async Task SendAsync(HttpClient http, string title, string query, object? variables = null)
{
    Console.WriteLine(title);
    Console.WriteLine(new string('-', title.Length));

    try
    {
        var payload = variables is null
            ? (object)new { query }
            : new { query, variables };

        var response = await http.PostAsJsonAsync("/graphql", payload);
        var body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();

        if (!response.IsSuccessStatusCode)
        {
            Console.WriteLine($"Loi {(int)response.StatusCode}: {string.Join("; ", body?.Errors ?? [])}");
            Console.WriteLine();
            return;
        }

        Console.WriteLine(JsonSerializer.Serialize(body?.Data, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine();
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Loi ket noi: {ex.Message}");
        Console.WriteLine();
    }
}

static async Task BenchmarkRestVsGraphqlAsync(HttpClient http)
{
    Console.WriteLine("BT3 - Do hieu nang 10 lan goi (id, title): REST vs GraphQL");
    Console.WriteLine("----------------------------------------------------------");

    var compactQuery = """{ assignments { id title } }""";

    try
    {
        // Warm-up 1 luot
        _ = await http.GetStringAsync("/api/assignments");
        _ = await http.PostAsJsonAsync("/graphql", new { query = compactQuery });

        long restTotalBytes = 0;
        var swRest = Stopwatch.StartNew();
        for (int i = 0; i < 10; i++)
        {
            var json = await http.GetStringAsync("/api/assignments");
            restTotalBytes += Encoding.UTF8.GetByteCount(json);
        }
        swRest.Stop();

        long gqlTotalBytes = 0;
        var swGql = Stopwatch.StartNew();
        for (int i = 0; i < 10; i++)
        {
            var res = await http.PostAsJsonAsync("/graphql", new { query = compactQuery });
            var json = await res.Content.ReadAsStringAsync();
            gqlTotalBytes += Encoding.UTF8.GetByteCount(json);
        }
        swGql.Stop();

        Console.WriteLine($"REST    GET  /api/assignments (10 lan): {restTotalBytes,6} byte | {swRest.Elapsed.TotalMilliseconds:F2} ms");
        Console.WriteLine($"GraphQL POST /graphql         (10 lan): {gqlTotalBytes,6} byte | {swGql.Elapsed.TotalMilliseconds:F2} ms");
        var ratio = gqlTotalBytes > 0 ? (double)restTotalBytes / gqlTotalBytes : 0;
        Console.WriteLine($"Ty le nho hon (GraphQL vs REST)       : nho hon ~{ratio:F1} lan");
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"Khong the do do loi ket noi: {ex.Message}");
    }
}

record GraphqlResponse(JsonElement? Data, string[]? Errors);
