using System.Diagnostics;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using EduSubmit.Grpc;
using Google.Protobuf;
using Grpc.Net.Client;

namespace Submission.GrpcClient;

public static class Benchmark
{
    public static async Task Run(string grpcUrl, string restUrl)
    {
        var request = new GradeSubmissionRequest
        {
            SubmissionId = 1001, AssignmentId = 1, StudentId = "BENCH",
            AnswerText = "gRPC dung hop dong .proto de tao client stub va server stub."
        };
        var body = new
        {
            submissionId = request.SubmissionId, assignmentId = request.AssignmentId,
            studentId = request.StudentId, answerText = request.AnswerText
        };
        var restCounter = new WireCounter();
        var grpcCounter = new WireCounter();
        using var restHttp = restCounter.CreateClient();
        using var grpcHttp = grpcCounter.CreateClient();
        using var channel = GrpcChannel.ForAddress(grpcUrl, new GrpcChannelOptions { HttpClient = grpcHttp });
        var grpc = new GradingService.GradingServiceClient(channel);
        async Task<GradeSubmissionReply> GrpcCall() =>
            await grpc.GradeSubmissionAsync(request, deadline: DateTime.UtcNow.AddSeconds(3));
        async Task<byte[]> RestCall()
        {
            using var response = await restHttp.PostAsJsonAsync($"{restUrl.TrimEnd('/')}/api/grading", body);
            response.EnsureSuccessStatusCode();
            var bytes = await response.Content.ReadAsByteArrayAsync();
            using var document = JsonDocument.Parse(bytes);
            if (document.RootElement.GetProperty("score").GetInt32() != 8)
                throw new InvalidOperationException("REST benchmark tra sai diem.");
            return bytes;
        }

        var sample = await GrpcCall();
        if (sample.Score != 8) throw new InvalidOperationException("gRPC benchmark tra sai diem.");
        var responseBytes = await RestCall();
        var requestBytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(body));
        var payload = new
        {
            jsonRequest = requestBytes.Length, protobufRequest = request.CalculateSize(),
            grpcRequestWithFrame = request.CalculateSize() + 5,
            jsonReply = responseBytes.Length, protobufReply = sample.CalculateSize(),
            grpcReplyWithFrame = sample.CalculateSize() + 5
        };
        Console.WriteLine($"PAYLOAD_JSON {JsonSerializer.Serialize(payload)}");
        Console.WriteLine($"Protobuf request hex: {Convert.ToHexString(request.ToByteArray())}");

        // One warm-up per path is excluded; reuse each connection for 100 sequential calls.
        restCounter.Reset();
        var watch = Stopwatch.StartNew();
        for (var i = 0; i < 100; i++) await RestCall();
        watch.Stop();
        var rest = new { calls = 100, sent = restCounter.Sent, received = restCounter.Received, milliseconds = watch.Elapsed.TotalMilliseconds };
        grpcCounter.Reset();
        watch.Restart();
        for (var i = 0; i < 100; i++)
            if ((await GrpcCall()).Score != 8) throw new InvalidOperationException("gRPC tra sai diem.");
        watch.Stop();
        var grpcResult = new { calls = 100, sent = grpcCounter.Sent, received = grpcCounter.Received, milliseconds = watch.Elapsed.TotalMilliseconds };
        Console.WriteLine($"BENCHMARK_JSON {JsonSerializer.Serialize(new { rest, grpc = grpcResult })}");
    }
}
