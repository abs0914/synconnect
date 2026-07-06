using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using PhoneLink.Server.Models;

namespace PhoneLink.Server.Services;

public class JwtService(IConfiguration config)
{
    public const string TokenTypeClaim = "token_type";
    public const string DeviceIdClaim = "device_id";

    private SigningCredentials Credentials()
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(config["Jwt:Key"]!));
        return new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
    }

    public string CreateUserToken(User user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Name, user.FullName),
            new(ClaimTypes.Role, user.Role),
            new(TokenTypeClaim, "user"),
        };
        return WriteToken(claims, TimeSpan.FromHours(12));
    }

    public string CreateDeviceToken(Device device)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, device.UserId.ToString()),
            new(DeviceIdClaim, device.Id.ToString()),
            new(ClaimTypes.Name, device.DeviceName),
            new(TokenTypeClaim, "device"),
        };
        // Long-lived: the device stays paired until unpaired.
        return WriteToken(claims, TimeSpan.FromDays(365));
    }

    private string WriteToken(IEnumerable<Claim> claims, TimeSpan lifetime)
    {
        var token = new JwtSecurityToken(
            issuer: config["Jwt:Issuer"],
            audience: config["Jwt:Audience"],
            claims: claims,
            expires: DateTime.UtcNow.Add(lifetime),
            signingCredentials: Credentials());
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
