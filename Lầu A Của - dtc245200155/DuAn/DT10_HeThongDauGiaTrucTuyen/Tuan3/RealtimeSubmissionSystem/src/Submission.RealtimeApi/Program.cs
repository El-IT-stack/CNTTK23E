using Microsoft.AspNetCore.SignalR;

var builder = WebApplication.CreateBuilder(args);

// Dang ky SignalR (dat truoc builder.Build())
builder.Services.AddSignalR();

var app = builder.Build();

var assignments = new List<AssignmentDto>
{
    new(1, "Bai tap SignalR", "Giao tiep thoi gian thuc voi SignalR", IsOpen: true),
    new(2, "Bai tap RESTful API", "Xay dung REST Minimal API cho client-server", IsOpen: true),
    new(3, "Bai tap da dong", "Bai tap nay da het han nop de kiem tra nghiep vu", IsOpen: false)
};

var submissions = new List<SubmissionDto>();
var submissionsLock = new object();

// GET / : Thong tin service
app.MapGet("/", () => Results.Ok(new
{
    service = "Submission.RealtimeApi",
    status = "running"
}));

// GET /api/assignments : Danh sach bai tap
app.MapGet("/api/assignments", () => Results.Ok(assignments));

// GET /api/assignments/{assignmentId:int} : Chi tiet bai tap
app.MapGet("/api/assignments/{assignmentId:int}", (int assignmentId) =>
{
    var assignment = assignments.FirstOrDefault(a => a.Id == assignmentId);
    return assignment is null
        ? Results.NotFound(new ApiError("ASSIGNMENT_NOT_FOUND", $"Khong tim thay bai tap #{assignmentId}."))
        : Results.Ok(assignment);
});

// POST /api/assignments/{assignmentId:int}/submissions : Tao luot nop bai
app.MapPost("/api/assignments/{assignmentId:int}/submissions", (
    int assignmentId,
    CreateSubmissionRequest request,
    IHubContext<SubmissionHub> hubContext) =>
{
    // 1. Bai tap co ton tai khong?
    var assignment = assignments.FirstOrDefault(a => a.Id == assignmentId);
    if (assignment is null)
    {
        return Results.NotFound(new ApiError("ASSIGNMENT_NOT_FOUND", $"Khong tim thay bai tap #{assignmentId}."));
    }

    // 2. Bai tap co dang mo khong?
    if (!assignment.IsOpen)
    {
        return Results.BadRequest(new ApiError("ASSIGNMENT_CLOSED", $"Bai tap #{assignmentId} da dong han nop."));
    }

    // 3. Ma sinh vien co hop le khong?
    if (string.IsNullOrWhiteSpace(request.StudentCode))
    {
        return Results.BadRequest(new ApiError("INVALID_SUBMISSION", "StudentCode khong duoc de trong."));
    }

    // 4. Repository URL co hop le khong?
    if (string.IsNullOrWhiteSpace(request.RepositoryUrl) ||
        !Uri.TryCreate(request.RepositoryUrl.Trim(), UriKind.Absolute, out var uri) ||
        (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
    {
        return Results.BadRequest(new ApiError("INVALID_SUBMISSION", "RepositoryUrl phai la URL http/https hop le."));
    }

    var now = DateTimeOffset.UtcNow;
    var submission = new SubmissionDto(
        Guid.NewGuid(),
        assignmentId,
        request.StudentCode.Trim(),
        request.RepositoryUrl.Trim(),
        Status: "received",
        ReceivedAt: now,
        UpdatedAt: now);

    lock (submissionsLock)
    {
        submissions.Add(submission);
    }

    // Buoc 4: Khoi dong cham bai o nen, KHONG await trong POST
    _ = SimulateGradingAsync(submission.Id, submissions, submissionsLock, hubContext);

    return Results.Created($"/api/submissions/{submission.Id}", submission);
});

// GET /api/submissions/{submissionId:guid} : Doc lai luot nop
app.MapGet("/api/submissions/{submissionId:guid}", (Guid submissionId) =>
{
    lock (submissionsLock)
    {
        var submission = submissions.FirstOrDefault(i => i.Id == submissionId);
        return submission is null
            ? Results.NotFound(new ApiError("SUBMISSION_NOT_FOUND", $"Khong tim thay luot nop #{submissionId}."))
            : Results.Ok(submission);
    }
});

// Anh xa SubmissionHub tai /hubs/submissions
app.MapHub<SubmissionHub>("/hubs/submissions");

app.Run();

// Buoc 4: Mo phong cham bai o nen (1s -> processing, 2s tiep -> graded)
static async Task SimulateGradingAsync(
    Guid id,
    List<SubmissionDto> list,
    object gate,
    IHubContext<SubmissionHub> hub)
{
    await Task.Delay(TimeSpan.FromSeconds(1));
    await UpdateStatusAsync(id, "processing", list, gate, hub);

    await Task.Delay(TimeSpan.FromSeconds(2));
    await UpdateStatusAsync(id, "graded", list, gate, hub);
}

static async Task UpdateStatusAsync(
    Guid id,
    string status,
    List<SubmissionDto> list,
    object gate,
    IHubContext<SubmissionHub> hub)
{
    SubmissionDto? updated = null;
    lock (gate) // ① Cap nhat du lieu & UpdatedAt truoc khi gui thong bao
    {
        var i = list.FindIndex(s => s.Id == id);
        if (i >= 0)
        {
            updated = list[i] with
            {
                Status = status,
                UpdatedAt = DateTimeOffset.UtcNow
            };
            list[i] = updated;
        }
    }

    if (updated is null) return;

    // ② Du lieu toi thieu gui kem qua SignalR
    var msg = new SubmissionStatusMessage(updated.Id, updated.Status, updated.UpdatedAt);
    Console.WriteLine($"[Push] {SubmissionGroups.ForSubmission(id)} -> {updated.Status}");

    // ③ Day dung nhom submission:{id} voi ten su kien SubmissionStatusChanged
    await hub.Clients.Group(SubmissionGroups.ForSubmission(id))
        .SendAsync("SubmissionStatusChanged", msg);
}

// Buoc 3: Hub mong chi quan ly nhom theo doi tung luot nop
sealed class SubmissionHub : Hub
{
    public override async Task OnConnectedAsync()
    {
        var shortId = Context.ConnectionId[..Math.Min(8, Context.ConnectionId.Length)];
        Console.WriteLine($"[Hub] + {shortId} ket noi");
        await base.OnConnectedAsync();
    }

    public Task WatchSubmission(string submissionId)
    {
        var groupName = SubmissionGroups.ForSubmission(submissionId);
        var shortId = Context.ConnectionId[..Math.Min(8, Context.ConnectionId.Length)];
        Console.WriteLine($"[Hub] {shortId} theo doi {groupName}");
        return Groups.AddToGroupAsync(Context.ConnectionId, groupName);
    }
}

static class SubmissionGroups
{
    public static string ForSubmission(Guid id) => ForSubmission(id.ToString());
    public static string ForSubmission(string id) => $"submission:{id}";
}

record AssignmentDto(int Id, string Title, string Description, bool IsOpen);
record CreateSubmissionRequest(string StudentCode, string RepositoryUrl);
record SubmissionDto(
    Guid Id,
    int AssignmentId,
    string StudentCode,
    string RepositoryUrl,
    string Status,
    DateTimeOffset ReceivedAt,
    DateTimeOffset UpdatedAt);
record SubmissionStatusMessage(Guid SubmissionId, string Status, DateTimeOffset UpdatedAt);
record ApiError(string Code, string Message);
