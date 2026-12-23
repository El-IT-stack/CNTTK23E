// Bước 2 (tạm thời): chỉ kiểm tra project Publisher "nhìn thấy" EventContracts
using EventContracts;

Console.WriteLine($"{StudentInfo.Tag} Exchange se dung: {EventNames.Exchange}");
Console.WriteLine($"{StudentInfo.Tag} So routing key: {RoutingKeys.All.Length}");
Console.WriteLine($"{StudentInfo.Tag} Vi du EventId: EVT-{StudentInfo.Last4}-{Guid.NewGuid().ToString("N")[..6]}");
