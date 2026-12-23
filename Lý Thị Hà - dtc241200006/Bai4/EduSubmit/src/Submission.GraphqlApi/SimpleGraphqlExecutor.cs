using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

sealed class SimpleGraphqlExecutor
{
    // Danh sach truong duoc phep truy van tren kieu Assignment (bao gom maxPoints - BT1 va submissions - BT2)
    private static readonly string[] SupportedAssignmentFields =
    [
        "id",
        "title",
        "description",
        "dueDate",
        "isOpen",
        "submissionCount",
        "maxPoints",
        "submissions"
    ];

    // Danh sach truong con duoc phep truy van ben trong submissions (BT2)
    private static readonly string[] SupportedSubmissionFields =
    [
        "studentCode",
        "status"
    ];

    private readonly IReadOnlyList<Assignment> assignments;

    public SimpleGraphqlExecutor(IReadOnlyList<Assignment> assignments)
    {
        this.assignments = assignments;
    }

    public GraphqlResponse Execute(string? query)
    {
        // Nac 1: Kiem tra truy van rong
        if (string.IsNullOrWhiteSpace(query))
        {
            return GraphqlResponse.FromError("Truy van GraphQL khong duoc rong.");
        }

        // Kiem tra can bang ngoac nhon o toan bo truy van (bat loi thieu '{' hoac '}')
        var openBraces = query.Count(c => c == '{');
        var closeBraces = query.Count(c => c == '}');
        if (openBraces != closeBraces)
        {
            return GraphqlResponse.FromError("Loi cu phap: Truy van ket thuc dot ngot (dau '{' va '}' khong khop).");
        }

        // Nac 2: Phan tich cu phap (ho tro ca tap truong phang va truy van long submissions { ... })
        var (requestedFields, parseError) = ParseAssignmentFields(query);
        if (parseError is not null)
        {
            return GraphqlResponse.FromError(parseError);
        }

        if (requestedFields.Count == 0)
        {
            return GraphqlResponse.FromError(
                "Truy van can co dang: query { assignments { id title } }.");
        }

        // Nac 3: Doi chieu voi "luoc do" thu nho (phan biet hoa thuong Ordinal)
        var unsupportedFields = requestedFields
            .Select(f => f.Name)
            .Except(SupportedAssignmentFields, StringComparer.Ordinal)
            .ToArray();

        if (unsupportedFields.Length > 0)
        {
            return GraphqlResponse.FromError(
                $"Truong khong ho tro: {string.Join(", ", unsupportedFields)}.");
        }

        // Kiem tra quy tac cho tung truong (truong long submissions vs truong vo huong)
        foreach (var field in requestedFields)
        {
            if (field.Name == "submissions")
            {
                if (field.SubFields is null || field.SubFields.Count == 0)
                {
                    return GraphqlResponse.FromError(
                        "Truong 'submissions' can chon truong con, vi du: submissions { studentCode status }.");
                }

                var unsupportedSubFields = field.SubFields
                    .Select(sf => sf.Name)
                    .Except(SupportedSubmissionFields, StringComparer.Ordinal)
                    .ToArray();

                if (unsupportedSubFields.Length > 0)
                {
                    return GraphqlResponse.FromError(
                        $"Truong khong ho tro trong submissions: {string.Join(", ", unsupportedSubFields)}.");
                }

                if (field.SubFields.Any(sf => sf.SubFields is not null))
                {
                    return GraphqlResponse.FromError(
                        "Cac truong trong submissions la kieu vo huong, khong co truong con.");
                }
            }
            else if (field.SubFields is not null)
            {
                return GraphqlResponse.FromError(
                    $"Truong '{field.Name}' la kieu vo huong, khong ho tro chon truong con.");
            }
        }

        // Nac 4: Thuc thi bo phan giai (resolver) va dinh hinh JSON dung theo yeu cau
        var result = assignments
            .Select(assignment => ShapeAssignment(assignment, requestedFields))
            .ToArray();

        return GraphqlResponse.FromData(new Dictionary<string, object?>
        {
            ["assignments"] = result
        });
    }

    // Phan tich cu phap de quy cho tap chon (selection set) ben trong assignments { ... }
    private static (IReadOnlyList<SelectedField> Fields, string? Error) ParseAssignmentFields(string query)
    {
        var rootMatch = Regex.Match(query, @"\bassignments\s*\{", RegexOptions.IgnoreCase);
        if (!rootMatch.Success)
        {
            return ([], null);
        }

        var index = rootMatch.Index + rootMatch.Length - 1; // Vi tri dau '{' mo cua assignments
        var (fields, error) = ParseSelectionSet(query, ref index);
        return (fields, error);
    }

    private static (List<SelectedField> Fields, string? Error) ParseSelectionSet(string text, ref int index)
    {
        var fields = new List<SelectedField>();
        var seen = new HashSet<string>(StringComparer.Ordinal);

        if (index >= text.Length || text[index] != '{')
        {
            return ([], "Loi cu phap: mong doi dau '{'.");
        }

        index++; // Bo qua '{'

        while (true)
        {
            SkipWhitespace(text, ref index);

            if (index >= text.Length)
            {
                return ([], "Loi cu phap: Truy van ket thuc dot ngot (thieu dau '}').");
            }

            if (text[index] == '}')
            {
                index++; // Bo qua '}'
                return (fields, null);
            }

            var name = ReadIdentifier(text, ref index);
            if (string.IsNullOrEmpty(name))
            {
                return ([], $"Loi cu phap: ky tu khong hop le '{text[index]}'.");
            }

            SkipWhitespace(text, ref index);

            List<SelectedField>? subFields = null;
            if (index < text.Length && text[index] == '{')
            {
                var (parsedSubFields, subError) = ParseSelectionSet(text, ref index);
                if (subError is not null)
                {
                    return ([], subError);
                }

                subFields = parsedSubFields;
            }

            // Loai bo truong trung lap (tuong tu Distinct)
            if (seen.Add(name))
            {
                fields.Add(new SelectedField(name, subFields));
            }
        }
    }

    private static void SkipWhitespace(string text, ref int index)
    {
        while (index < text.Length && char.IsWhiteSpace(text[index]))
        {
            index++;
        }
    }

    private static string ReadIdentifier(string text, ref int index)
    {
        var start = index;
        while (index < text.Length && (char.IsLetterOrDigit(text[index]) || text[index] == '_'))
        {
            index++;
        }

        return text[start..index];
    }

    // Bo phan giai cho kieu Assignment
    private static Dictionary<string, object?> ShapeAssignment(
        Assignment assignment,
        IReadOnlyList<SelectedField> requestedFields)
    {
        var shaped = new Dictionary<string, object?>();
        foreach (var field in requestedFields)
        {
            shaped[field.Name] = field.Name switch
            {
                "id" => assignment.Id,
                "title" => assignment.Title,
                "description" => assignment.Description,
                "dueDate" => assignment.DueDate.ToString("yyyy-MM-dd"),
                "isOpen" => assignment.IsOpen,
                "submissionCount" => assignment.Submissions.Count,
                "maxPoints" => assignment.MaxPoints,
                "submissions" => assignment.Submissions
                    .Select(s => ShapeSubmission(s, field.SubFields!))
                    .ToArray(),
                _ => null
            };
        }

        return shaped;
    }

    // Bo phan giai cho kieu con Submission (BT2)
    private static Dictionary<string, object?> ShapeSubmission(
        Submission submission,
        IReadOnlyList<SelectedField> requestedFields)
    {
        var shaped = new Dictionary<string, object?>();
        foreach (var field in requestedFields)
        {
            shaped[field.Name] = field.Name switch
            {
                "studentCode" => submission.StudentCode,
                "status" => submission.Status,
                _ => null
            };
        }

        return shaped;
    }

    private sealed record SelectedField(string Name, List<SelectedField>? SubFields);
}

sealed record GraphqlResponse(
    Dictionary<string, object?>? Data,
    string[]? Errors)
{
    [JsonIgnore]
    public bool HasErrors => Errors is { Length: > 0 };

    public static GraphqlResponse FromData(Dictionary<string, object?> data)
    {
        return new GraphqlResponse(data, null);
    }

    public static GraphqlResponse FromError(string message)
    {
        return new GraphqlResponse(null, [message]);
    }
}
