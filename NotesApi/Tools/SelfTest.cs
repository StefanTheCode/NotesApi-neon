using System.Security.Claims;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using ScottBrady.IdentityModel;
using ScottBrady.IdentityModel.Crypto;
using ScottBrady.IdentityModel.Tokens;

namespace NotesApi.Tools;

// `dotnet run -- selftest`
// Offline proof of the EdDSA fix: signs a Neon-shaped token with a local Ed25519 key,
// publishes it as a JWKS document, then validates it the naive way (fails) and the fixed way (works).
public static class SelfTest
{
    public static async Task<int> RunAsync()
    {
        const string issuer = "https://ep-demo.neonauth.example";

        // A local Ed25519 key standing in for Neon's signing key
        var signingKey = new EdDsaSecurityKey(EdDsa.Create(ExtendedSecurityAlgorithms.Curves.Ed25519)) { KeyId = "demo-key" };
        var jwk = ExtendedJsonWebKeyConverter.ConvertFromEdDsaSecurityKey(signingKey);
        jwk.D = null; // public part only, like a real JWKS
        var jwksJson = JsonSerializer.Serialize(new { keys = new[] { jwk } });

        var handler = new JsonWebTokenHandler();
        var token = handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = issuer,
            Subject = new ClaimsIdentity([new Claim("sub", "user-123"), new Claim("email", "stefan@example.com")]),
            Expires = DateTime.UtcNow.AddMinutes(15),
            SigningCredentials = new SigningCredentials(signingKey, ExtendedSecurityAlgorithms.EdDsa)
        });

        // Naive: the keys .NET can read from the JWKS on its own
        var naiveKeys = new JsonWebKeySet(jwksJson).GetSigningKeys();
        var naive = await handler.ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = issuer, ValidAudience = issuer, IssuerSigningKeys = naiveKeys
        });
        Console.WriteLine($"naive: keys={naiveKeys.Count} valid={naive.IsValid} {naive.Exception?.GetType().Name}");

        // Fixed: same conversion NeonJwks does
        var fixedKeys = new JsonWebKeySet(jwksJson).Keys
            .Select(k => ExtendedJsonWebKeyConverter.TryConvertToEdDsaSecurityKey(k, out var key) ? key : null)
            .Where(k => k is not null).Cast<SecurityKey>().ToList();
        var good = await handler.ValidateTokenAsync(token, new TokenValidationParameters
        {
            ValidIssuer = issuer, ValidAudience = issuer, ValidAlgorithms = ["EdDSA"],
            IssuerSigningKeyResolver = (_, _, _, _) => fixedKeys
        });
        Console.WriteLine($"fixed: keys={fixedKeys.Count} valid={good.IsValid} sub={(good.Claims.TryGetValue("sub", out var s) ? s : null)} {good.Exception?.Message}");

        return naive.IsValid == false && good.IsValid ? 0 : 1;
    }
}
