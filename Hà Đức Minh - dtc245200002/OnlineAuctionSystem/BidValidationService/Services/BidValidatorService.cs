using Auction.Grpc;
using Grpc.Core;

public class BidValidatorService : BidValidation.BidValidationBase
{
    public override Task<ValidateBidResponse> ValidateBid(
        ValidateBidRequest request, ServerCallContext context)
    {
        if (request.Status != "OPEN")
            return Task.FromResult(new ValidateBidResponse
            { IsValid = false, Reason = "Phiên đấu giá đã kết thúc." });

        if (DateTime.TryParse(request.EndTimeIso, out var endTime) && DateTime.Now > endTime)
            return Task.FromResult(new ValidateBidResponse
            { IsValid = false, Reason = "Phiên đấu giá đã hết thời gian." });

        if (string.IsNullOrWhiteSpace(request.BidderName))
            return Task.FromResult(new ValidateBidResponse
            { IsValid = false, Reason = "Tên người trả giá không được để trống." });

        double minRequired = request.CurrentPrice + request.MinIncrement;
        if (request.BidAmount < minRequired)
            return Task.FromResult(new ValidateBidResponse
            {
                IsValid = false,
                Reason = $"Giá tối thiểu phải là {minRequired:N0} VNĐ."
            });

        return Task.FromResult(new ValidateBidResponse
        { IsValid = true, Reason = "Hợp lệ" });
    }
}
