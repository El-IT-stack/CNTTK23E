namespace Tracking.Api.Models;

public static class ShipmentStatuses
{
    public const string Created = "Created";
    public const string InTransit = "InTransit";
    public const string AtHub = "AtHub";
    public const string Delivered = "Delivered";
    public const string Failed = "Failed";

    public static readonly string[] All = [Created, InTransit, AtHub, Delivered, Failed];
}
