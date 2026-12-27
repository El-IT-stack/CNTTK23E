using System.Security.Claims;
using Tracking.Api.Models;

namespace Tracking.Api.Api;

public static class AuthIdentity
{
    public const string CsrfClaim = "csrf";

    public static int? GetUserId(ClaimsPrincipal principal) =>
        int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    public static bool CanViewShipment(Shipment shipment, ClaimsPrincipal principal)
    {
        if (principal.IsInRole(UserRoles.Admin) || principal.IsInRole(UserRoles.Manager))
        {
            return true;
        }

        var userId = GetUserId(principal);
        return userId is not null
            && (shipment.SenderUserId == userId || shipment.RecipientUserId == userId);
    }
}
