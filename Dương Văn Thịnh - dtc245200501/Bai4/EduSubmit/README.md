# EduSubmit gRPC assignment

This solution follows the EduSubmit exercise in the gRPC lecture. It contains:

- `Grading.GrpcService`: unary grading, unary history lookup, and server streaming of new grading records.
- `Submission.GrpcApi`: REST `POST /api/submissions`, which calls the grading service with a three-second deadline and publishes a durable grading event to RabbitMQ; if the broker is unavailable, it sends the notification through the API process so local grading still succeeds. It also hosts gRPC notification send/watch methods. Sample REST calls are in `src/Submission.GrpcApi/requests.http`.
- `Submission.GrpcClient`: console commands for submission, history, streaming, notifications, and a REST/gRPC timing comparison (100 calls by default).
- `RabbitMQWorker`: consumes grading events and sends gRPC notifications to the API.

## Run

Open terminals from this directory:

```powershell
dotnet run --project src/Grading.GrpcService
dotnet run --project src/Submission.GrpcApi
dotnet run --project src/Submission.GrpcClient -- submit
```

Start RabbitMQ and its notification worker as well:

```powershell
docker compose up -d
dotnet run --project src/RabbitMQWorker
```

The grading gRPC service uses `http://localhost:5101`. The submission API exposes REST over HTTP/1.1 at `http://localhost:5000` and gRPC notifications over HTTP/2 cleartext at `http://localhost:5002`. The included `requests.http` file calls the REST endpoint on port 5000.

Other client examples:

```powershell
dotnet run --project src/Submission.GrpcClient -- history SV001
dotnet run --project src/Submission.GrpcClient -- watch SV001
dotnet run --project src/Submission.GrpcClient -- notify SV001 "Bai nop da duoc cham"
dotnet run --project src/Submission.GrpcClient -- watch-notifications SV001
dotnet run --project src/Submission.GrpcClient -- benchmark 100
```

Grading history and active streams are held in memory, so restarting the grading service clears them. RabbitMQ uses the durable `edusubmit.graded` queue; the worker acknowledges messages only after the notification API accepts them. If RabbitMQ is offline, the API falls back to in-process notifications; start RabbitMQ and the worker for the queue-based path.


