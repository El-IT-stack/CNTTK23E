using System.Net.Http.Json;

// Lay dia chi API tu tham so dong lenh
string apiAddress = args.Length > 0
    ? args[0]
    : "http://localhost:5000";

// Tao HttpClient
using var httpClient = new HttpClient
{
    BaseAddress = new Uri(apiAddress)
};

// 1. GET: Lay danh sach bai tap
Console.WriteLine("Dang lay danh sach bai tap...");

var assignments =
    await httpClient.GetFromJsonAsync<List<Assignment>>(
        "/api/assignments"
    );

Console.WriteLine("\nDanh sach bai tap:");

if (assignments == null)
{
    Console.WriteLine("Khong lay duoc danh sach bai tap.");
    return;
}

foreach (var assignment in assignments)
{
    Console.WriteLine(
        $"- {assignment.Id}: {assignment.Title}"
    );
}

// 2. POST: Gui thong tin nop bai
var request = new CreateSubmissionRequest(
    1,
    "SV001",
    "https://github.com/ShirouTuong/EduSubmit-DTC245200211"
);

Console.WriteLine("\nDang nop bai...");

var response = await httpClient.PostAsJsonAsync(
    "/api/submissions",
    request
);

// 3. Kiem tra HTTP status code
response.EnsureSuccessStatusCode();

// 4. Doc ket qua tra ve
var result = await response.Content
    .ReadFromJsonAsync<SubmissionResult>();

if (result == null)
{
    Console.WriteLine("Khong doc duoc ket qua nop bai.");
    return;
}

// Doc lai luot nop vua tao
Console.WriteLine("\nDang truy van lai luot nop...");

var lookupResponse = await httpClient.GetAsync(
    $"/api/submissions/{result.Id}"
);

lookupResponse.EnsureSuccessStatusCode();

var savedSubmission = await lookupResponse.Content
    .ReadFromJsonAsync<SubmissionResult>();

if (savedSubmission == null)
{
    Console.WriteLine("Khong tim thay luot nop.");
    return;
}

Console.WriteLine("\nThong tin luot nop vua doc tu API:");
Console.WriteLine($"Ma luot nop: {savedSubmission.Id}");
Console.WriteLine($"MSSV: {savedSubmission.StudentCode}");
Console.WriteLine($"Trang thai: {savedSubmission.Status}");
Console.WriteLine($"Thoi gian: {savedSubmission.ReceivedAt}");

// 5. In ket qua
Console.WriteLine("\nDa nop bai.");
Console.WriteLine($"Ma luot nop: {result.Id}");
Console.WriteLine($"Trang thai: {result.Status}");

// Cac record phia Client tu khai bao
public record Assignment(
    int Id,
    string Title,
    string Description
);

public record CreateSubmissionRequest(
    int AssignmentId,
    string StudentCode,
    string RepositoryUrl
);

public record SubmissionResult(
    Guid Id,
    int AssignmentId,
    string StudentCode,
    string Status,
    DateTimeOffset ReceivedAt
);
