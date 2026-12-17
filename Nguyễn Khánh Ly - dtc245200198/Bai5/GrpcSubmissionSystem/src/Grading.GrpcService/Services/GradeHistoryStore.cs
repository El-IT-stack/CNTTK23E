using System.Collections.Concurrent;
using EduSubmit.Grpc;

namespace Grading.GrpcService.Services;

/// <summary>
/// Thread-safe in-memory store for graded submission records (BT1).
/// </summary>
public sealed class GradeHistoryStore
{
    private readonly object _lock = new();
    private readonly List<GradeRecord> _records = [];
    private readonly HashSet<int> _usedIds = [];
    private int _nextId = 1000;

    /// <summary>
    /// Allocates a unique submission ID if requested ID is non-positive or already used,
    /// then stores the graded record.
    /// </summary>
    public int SaveRecord(int requestedSubmissionId, int assignmentId, string studentId, int score, string feedback)
    {
        lock (_lock)
        {
            int submissionId;
            if (requestedSubmissionId > 0 && !_usedIds.Contains(requestedSubmissionId))
            {
                submissionId = requestedSubmissionId;
                if (requestedSubmissionId > _nextId)
                {
                    _nextId = requestedSubmissionId;
                }
            }
            else
            {
                do
                {
                    _nextId++;
                } while (_usedIds.Contains(_nextId));
                submissionId = _nextId;
            }

            _usedIds.Add(submissionId);
            _records.Add(new GradeRecord
            {
                SubmissionId = submissionId,
                AssignmentId = assignmentId,
                StudentId = studentId,
                Score = score,
                Feedback = feedback,
                GradedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
            });

            return submissionId;
        }
    }

    public IReadOnlyList<GradeRecord> History(string studentId)
    {
        lock (_lock)
        {
            return _records
                .Where(r => string.Equals(r.StudentId, studentId, StringComparison.Ordinal))
                .ToList();
        }
    }
}
