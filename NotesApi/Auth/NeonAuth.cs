using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using ScottBrady.IdentityModel;

namespace NotesApi.Auth;

public static class NeonAuth
{
    // The "obvious" setup: read the JWKS and use the keys .NET understands.
    // Neon signs with EdDSA (Ed25519), which .NET can't read -> no keys -> 401.
    public static void AddNeonJwtNaive(this IServiceCollection services, string authUrl)
    {
        var origin = new Uri(authUrl).GetLeftPart(UriPartial.Authority);
        var jwksJson = new HttpClient().GetStringAsync($"{authUrl}/.well-known/jwks.json").GetAwaiter().GetResult();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.MapInboundClaims = false;
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = origin,
                    ValidAudience = origin,
                    IssuerSigningKeys = new JsonWebKeySet(jwksJson).GetSigningKeys()
                };
            });
    }

    // The fix: EdDSA keys from JWKS via ScottBrady.IdentityModel.
    public static void AddNeonJwt(this IServiceCollection services, string authUrl)
    {
        var origin = new Uri(authUrl).GetLeftPart(UriPartial.Authority); // issuer + audience = Auth URL origin
        var neonJwks = new NeonJwks($"{authUrl}/.well-known/jwks.json");

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(o =>
            {
                o.MapInboundClaims = false; // keep "sub" as "sub"
                o.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidIssuer = origin,
                    ValidAudience = origin,
                    ValidAlgorithms = ["EdDSA"],
                    IssuerSigningKeyResolver = (_, _, kid, _) => neonJwks.GetEdDsaKeys(kid)
                };
            });
    }
}

// Loads Neon Auth's public keys from <auth-url>/.well-known/jwks.json
// and turns the Ed25519 (OKP) keys into EdDSA keys .NET can validate with.
public class NeonJwks(string jwksUrl)
{
    private static readonly HttpClient Http = new();
    private IReadOnlyList<SecurityKey> _keys = [];
    private DateTime _loadedAt = DateTime.MinValue;

    public IEnumerable<SecurityKey> GetEdDsaKeys(string? kid = null)
    {
        // 1. Refresh every 10 minutes, or right away if we see an unknown key id
        var unknownKid = kid is not null && _keys.All(k => k.KeyId != kid);
        if (DateTime.UtcNow - _loadedAt > TimeSpan.FromMinutes(10) || unknownKid)
            Load();

        return _keys;
    }

    private void Load()
    {
        var json = Http.GetStringAsync(jwksUrl).GetAwaiter().GetResult();
        var keys = new List<SecurityKey>();

        // 2. Convert every OKP / Ed25519 key with ScottBrady.IdentityModel
        foreach (var jwk in new JsonWebKeySet(json).Keys)
        {
            if (ExtendedJsonWebKeyConverter.TryConvertToEdDsaSecurityKey(jwk, out var key))
            {
                key.KeyId = jwk.Kid;
                keys.Add(key);
            }
        }

        _keys = keys;
        _loadedAt = DateTime.UtcNow;
    }
}
