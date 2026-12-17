using EduSubmit.Grpc;
using Grpc.Core;
using System.Collections.Concurrent;
public sealed class Grader : GradingService.GradingServiceBase {
 private readonly ConcurrentDictionary<string,ConcurrentQueue<GradeRecord>> history=new(StringComparer.Ordinal);
 public override Task<GradeSubmissionReply> GradeSubmission(GradeSubmissionRequest r,ServerCallContext c){
  if(string.IsNullOrWhiteSpace(r.StudentId)||r.AssignmentId<=0)throw new RpcException(new Status(StatusCode.InvalidArgument,"Thieu student_id hoac assignment_id sai."));
  var score=r.AnswerText.Trim().Length switch {>=80=>10,>=40=>8,>=12=>6,_=>3};
  var feedback=score>=8?"Bai nop co cau tra loi ro rang, du thong tin chinh.":"Bai nop can bo sung lap luan va vi du cu the hon.";
  history.GetOrAdd(r.StudentId,_=>new()).Enqueue(new GradeRecord{SubmissionId=r.SubmissionId,AssignmentId=r.AssignmentId,StudentId=r.StudentId,Score=score,Feedback=feedback,GradedAt=DateTimeOffset.UtcNow.ToString("O")});
  Console.WriteLine($"[Grading] cham bai {r.SubmissionId} cua {r.StudentId}: {score} diem");
  return Task.FromResult(new GradeSubmissionReply{SubmissionId=r.SubmissionId,Score=score,Feedback=feedback,Grader="Grading.GrpcService"});
 }
 public override Task<HistoryReply> GetSubmissionHistory(HistoryRequest r,ServerCallContext c){
  if(string.IsNullOrWhiteSpace(r.StudentId))throw new RpcException(new Status(StatusCode.InvalidArgument,"Thieu student_id."));
  var reply=new HistoryReply{StudentId=r.StudentId};if(history.TryGetValue(r.StudentId,out var records))reply.Records.AddRange(records.Select(v=>v.Clone()));return Task.FromResult(reply);
 }
}
