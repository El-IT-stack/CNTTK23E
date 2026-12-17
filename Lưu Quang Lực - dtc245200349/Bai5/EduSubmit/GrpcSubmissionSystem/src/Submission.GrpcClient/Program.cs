using EduSubmit.Grpc;
using Grpc.Core;
using Grpc.Net.Client;
using Google.Protobuf;
using System.Text.Json;
using System.Text;
using var channel=GrpcChannel.ForAddress(args.FirstOrDefault()??"http://localhost:5101");
var client=new GradingService.GradingServiceClient(channel);
try{
 var student="TEST-"+Guid.NewGuid().ToString("N");
 foreach(var pair in new[]{(0,3),(12,6),(40,8),(80,10)}){
  var req=new GradeSubmissionRequest{SubmissionId=2000+pair.Item1,AssignmentId=1,StudentId=student,AnswerText=new string('a',pair.Item1)};
  var reply=await client.GradeSubmissionAsync(req,deadline:DateTime.UtcNow.AddSeconds(3));
  if(reply.Score!=pair.Item2||reply.Grader!="Grading.GrpcService")throw new Exception("Wrong score");
  Console.WriteLine($"PASS length {pair.Item1}: score {reply.Score}; {reply.Grader}");
  var opts=new JsonSerializerOptions{PropertyNamingPolicy=JsonNamingPolicy.CamelCase};
  Console.WriteLine($"Request JSON {Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(new{req.SubmissionId,req.AssignmentId,req.StudentId,req.AnswerText},opts))} bytes; Protobuf+5 {req.CalculateSize()+5} bytes");
  Console.WriteLine($"Reply JSON {Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(new{reply.SubmissionId,reply.Score,reply.Feedback,reply.Grader},opts))} bytes; Protobuf+5 {reply.CalculateSize()+5} bytes");
 }
 var history=await client.GetSubmissionHistoryAsync(new(){StudentId=student},deadline:DateTime.UtcNow.AddSeconds(3));
 if(history.Records.Count!=4||history.Records.Any(r=>r.StudentId!=student||string.IsNullOrWhiteSpace(r.GradedAt)))throw new Exception("Bad history");
 Console.WriteLine("PASS GetSubmissionHistory: 4 records, correct student, timestamps");
 var other=await client.GetSubmissionHistoryAsync(new(){StudentId="NONE-"+student});if(other.Records.Count!=0)throw new Exception("History leaks students");
 Console.WriteLine("PASS history isolation");
 try{await client.GetSubmissionHistoryAsync(new(){StudentId=""});throw new Exception("Expected InvalidArgument");}catch(RpcException ex)when(ex.StatusCode==StatusCode.InvalidArgument){Console.WriteLine("PASS empty student: InvalidArgument");}
 Console.WriteLine("ALL EDU CHECKS PASSED");return 0;
}catch(RpcException ex){Console.Error.WriteLine($"RPC {ex.StatusCode}: {ex.Status.Detail}");return 1;}
