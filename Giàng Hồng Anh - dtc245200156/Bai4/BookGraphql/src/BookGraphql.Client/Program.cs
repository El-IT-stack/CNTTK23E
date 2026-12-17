using System.Net.Http.Json;
using System.Text.Json;

var baseUrl = args.FirstOrDefault() ?? "http://localhost:5200";

// Khởi tạo HttpClient trỏ tới địa chỉ của server API
using var http = new HttpClient
{
    BaseAddress = new Uri(baseUrl)
};

// 1. Truy vấn rút gọn (chỉ lấy id và title)
var compactQuery = """
query {
  books {
    id
    title
  }
}
""";

// 2. Truy vấn đầy đủ (lấy tất cả 5 trường)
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

// 3. Truy vấn lỗi (chứa trường "price" không tồn tại trong lược đồ)
var invalidQuery = """
query {
  books {
    id
    price
  }
}
""";

// Gửi lần lượt 3 truy vấn tới server
await SendQueryAsync(http, "1. Truy van rut gon (compactQuery)", compactQuery);
await SendQueryAsync(http, "2. Truy van day du (fullQuery)", fullQuery);
await SendQueryAsync(http, "3. Truy van loi (invalidQuery)", invalidQuery);

// --- HÀM GỬI TRUY VẤN & ĐỌC DỮ LIỆU ---
static async Task SendQueryAsync(HttpClient http, string title, string query)
{
    Console.WriteLine($"=== {title} ===");
    
    try
    {
        var response = await http.PostAsJsonAsync("/graphql", new GraphqlRequest(query));
        var body = await response.Content.ReadFromJsonAsync<GraphqlResponse>();

        // Kiểm tra mã trạng thái HTTP trước (400 thì in Errors và dừng)
        if (!response.IsSuccessStatusCode)
        {
            var errorMsg = body?.Errors != null ? string.Join(", ", body.Errors) : "Loi khong xac dinh";
            Console.WriteLine($"Loi {(int)response.StatusCode}: {errorMsg}\n");
            return;
        }

        // Nếu thành công (200 OK), in dữ liệu JSON đẹp mắt từ JsonElement
        var prettyJson = JsonSerializer.Serialize(body?.Data, new JsonSerializerOptions { WriteIndented = true });
        Console.WriteLine(prettyJson + "\n");
    }
    catch (HttpRequestException ex)
    {
        Console.WriteLine($"HttpRequestException: {ex.Message}\n");
    }
}

// --- CÁC KIỂU DỮ LIỆU RECORD CHO CLIENT ---
record GraphqlRequest(string Query);
record GraphqlResponse(JsonElement? Data, string[]? Errors);