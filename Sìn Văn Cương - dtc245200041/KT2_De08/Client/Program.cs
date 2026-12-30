using Grpc.Core;
using Grpc.Net.Client;
using Workshop.Grpc;

if (args.Length < 2 || !int.TryParse(args[1], out var quantity))
{
    Console.WriteLine("Cach dung: dotnet run --project Client -- <ma_mat_hang> <so_luong>");
    Console.WriteLine("Vi du:     dotnet run --project Client -- THEP-01 25");
    return;
}

var itemCode = args[0];
var serverUrl = "http://localhost:5200";

using var channel = GrpcChannel.ForAddress(serverUrl);
var client = new MaterialsService.MaterialsServiceClient(channel);

try
{
    var reply = await client.IssueMaterialsAsync(
        new IssueMaterialsRequest
        {
            ItemCode = itemCode,
            Quantity = quantity
        },
        deadline: DateTime.UtcNow.AddSeconds(3));

    Console.WriteLine($"Lap phieu thanh cong. Ma phieu: {reply.SlipCode}");
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.DeadlineExceeded)
{
    Console.WriteLine($"[LOI HET HAN] Yeu cau vuot qua thoi gian cho (3 giay): {ex.Status.Detail}");
}
catch (RpcException ex) when (ex.StatusCode == StatusCode.InvalidArgument)
{
    Console.WriteLine($"[LOI DU LIEU] Tham so khong hop le: {ex.Status.Detail}");
}
catch (RpcException ex)
{
    Console.WriteLine($"[LOI gRPC] {ex.StatusCode}: {ex.Status.Detail}");
}