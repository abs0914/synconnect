using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using PhoneLink.Server.Services;

namespace PhoneLink.Server.Controllers;

[ApiController]
public abstract class ApiControllerBase : ControllerBase
{
    protected Guid UserId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    /// <summary>Device id from a device JWT; throws if called with a user token.</summary>
    protected Guid DeviceId => Guid.Parse(User.FindFirstValue(JwtService.DeviceIdClaim)!);
}
