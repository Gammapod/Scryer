using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;

namespace Scryer;

// Unwired verifier. The caller must obtain jwksJson from OpenAI's trusted JWKS
// endpoint; accepting keys from a token or arbitrary URL would defeat validation.
public static class ChatGptIdentityValidator
{
    public static string Validate(string idToken, string jwksJson, string clientId, string nonce)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(nonce) ||
                string.IsNullOrWhiteSpace(idToken) || idToken.Length > 65536 || jwksJson.Length > 262144)
                throw new InvalidOperationException();
            var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
            var token = handler.ReadJwtToken(idToken);
            if (token.Header.Alg != SecurityAlgorithms.RsaSha256 || string.IsNullOrWhiteSpace(token.Header.Kid))
                throw new InvalidOperationException();
            var keys = new JsonWebKeySet(jwksJson).Keys
                .Where(jwk => jwk.KeyId == token.Header.Kid &&
                    jwk.Kty == "RSA" && (string.IsNullOrEmpty(jwk.Use) || jwk.Use == "sig") &&
                    (string.IsNullOrEmpty(jwk.Alg) || jwk.Alg == SecurityAlgorithms.RsaSha256))
                .ToArray();
            if (keys.Length != 1) throw new InvalidOperationException();
            var principal = handler.ValidateToken(idToken, new TokenValidationParameters
            {
                RequireSignedTokens = true,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = keys[0],
                ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
                ValidateIssuer = true,
                ValidIssuer = "https://auth.openai.com",
                ValidateAudience = true,
                ValidAudience = clientId,
                ValidateLifetime = true,
                RequireExpirationTime = true,
                ClockSkew = TimeSpan.FromSeconds(5)
            }, out _);
            var subject = principal.FindFirst("sub")?.Value;
            var returnedNonce = principal.FindFirst("nonce")?.Value;
            var issuedAt = principal.FindFirst("iat")?.Value;
            if (string.IsNullOrWhiteSpace(subject) || string.IsNullOrEmpty(returnedNonce) ||
                !long.TryParse(issuedAt, out _) ||
                !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(returnedNonce), Encoding.UTF8.GetBytes(nonce)))
                throw new InvalidOperationException();
            return subject;
        }
        catch (Exception e) when (e is SecurityTokenException or ArgumentException or InvalidOperationException or FormatException)
        {
            throw new InvalidOperationException("ChatGPT identity token could not be verified.");
        }
    }
}
