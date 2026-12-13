var builder = WebApplication.CreateBuilder(args);

var app = builder.Build();

// Danh sach bai tap
var assignments = new[]
{
    new Assignment(
        1,
        "Bai tap 1",
        "Tao API dau tien"
    ),

    new Assignment(
        2,
        "Bai tap 2",
        "Tim hieu he thong phan tan"
    ),
};

// Danh sach luu cac luot nop bai
var submissions = new List<SubmissionResult>();

// GET / : Kiem tra API
app.MapGet("/", () =>
{
    return Results.Ok(new
    {
        service = "Submission.Api",
        status = "running"
    });
});

// GET /api/assignments : Lay danh sach bai tap
app.MapGet("/api/assignments", () =>
{
    return Results.Ok(assignments);
});

// POST /api/submissions : Nop bai
app.MapPost("/api/submissions", (CreateSubmissionRequest request) =>
{
    // Kiem tra du lieu dau vao
    if (request.AssignmentId <= 0 ||
        string.IsNullOrWhiteSpace(request.StudentCode) ||
        string.IsNullOrWhiteSpace(request.RepositoryUrl))
    {
        return Results.BadRequest(new
        {
            message = "Submission data is invalid."
        });
    }

    // Tao ket qua nop bai
    var submission = new SubmissionResult(
        Guid.NewGuid(),
        request.AssignmentId,
        request.StudentCode.Trim(),
        "received",
        DateTimeOffset.UtcNow
    );

    submissions.Add(submission);

    // Tra ve 201 Created
    return Results.Created(
        $"/api/submissions/{submission.Id}",
        submission
    );
});

// GET /api/submissions/{id} : Tim luot nop theo GUID
app.MapGet("/api/submissions/{id:guid}", (Guid id) =>
{
    var submission = submissions.FirstOrDefault(s => s.Id == id);

    IResult response;

    if (submission == null)
    {
        response = Results.NotFound();
    }
    else
    {
        response = Results.Ok(submission);
    }

    return response;
});

app.Run();

// Cac record mo ta du lieu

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