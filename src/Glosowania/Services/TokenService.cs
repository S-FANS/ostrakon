using System.Security.Cryptography;
using System.Text;
using Dapper;
using Glosowania.Data;
using Glosowania.Domain;
using Konscious.Security.Cryptography;

namespace Glosowania.Services;

public sealed record GeneratedToken(string Id, string RawToken);

public sealed record TokenRow(string Id, string TokenHash, string? PinHash, string Status)
{
    // 'reserve' i 'revoked' celowo NIE pozwalają się zalogować — reserve czeka na
    // ręczną aktywację komisji (Etap 5), revoked to token unieważniony.
    public bool MozeSieLogowac => Status is "issued" or "active";
}

// Serce wyspy uprawnień (CLAUDE.md sekcja 4/6). Token NIGDY nie jest zapisywany
// w bazie w postaci jawnej — tylko jego HMAC-SHA256 (deterministyczny, więc
// wyszukiwalny po zalogowaniu) i argon2id hash PIN-u związany kryptograficznie
// z konkretnym token_id (AssociatedData), żeby ten sam PIN na dwóch tokenach
// dawał różne hashe.
public sealed class TokenService
{
    private const string AlfabetTokenu = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ"; // bez 0/O, 1/I, spójny z IdGenerator
    private const int BlokiTokenu = 3;
    private const int ZnakiWBloku = 4;

    private const int Argon2Iteracje = 3;
    private const int Argon2PamiecKb = 19 * 1024; // ~19 MB — bezpieczne dla laptopa serwującego pojedyncze logowania
    private const int Argon2Rownoleglosc = 2;

    private readonly Db _db;
    private readonly byte[] _hmacKey;

    public TokenService(Db db, ServerSecretStore secretStore)
    {
        _db = db;
        _hmacKey = secretStore.GetOrCreate("token-hmac", 32);
    }

    public List<GeneratedToken> GenerateTokenPool(int liczba)
    {
        var wygenerowane = new List<GeneratedToken>(liczba);
        using var connection = _db.OpenConnection();
        using var transaction = connection.BeginTransaction();

        for (var i = 0; i < liczba; i++)
        {
            var raw = NewRawToken();
            var id = IdGenerator.NewTokenId();
            connection.Execute(
                "INSERT INTO token (id, token_hash, pin_hash, status) VALUES (@id, @hash, NULL, 'issued')",
                new { id, hash = ComputeHash(raw) }, transaction);
            wygenerowane.Add(new GeneratedToken(id, raw));
        }

        transaction.Commit();
        return wygenerowane;
    }

    public TokenRow? FindByRawToken(string rawToken)
    {
        using var connection = _db.OpenConnection();
        return connection.QuerySingleOrDefault<TokenRow>(
            """
            SELECT id AS Id, token_hash AS TokenHash, pin_hash AS PinHash, status AS Status
            FROM token WHERE token_hash = @hash
            """,
            new { hash = ComputeHash(rawToken) });
    }

    // Pierwsze użycie tokenu: 'issued' -> 'active'. Tokeny rezerwowe ('reserve') ustawiają
    // PIN dopiero po ręcznej aktywacji (Etap 5), więc tu status 'reserve' nigdy nie wejdzie.
    public void SetPin(string tokenId, string pin)
    {
        var hash = HashPin(tokenId, pin);
        using var connection = _db.OpenConnection();
        connection.Execute(
            """
            UPDATE token SET pin_hash = @hash,
                   status = CASE WHEN status = 'issued' THEN 'active' ELSE status END
            WHERE id = @tokenId
            """,
            new { hash, tokenId });
    }

    public bool VerifyPin(TokenRow token, string pin)
    {
        if (token.PinHash is null)
            return false;

        var czesci = token.PinHash.Split(':');
        var sol = Convert.FromBase64String(czesci[0]);
        var oczekiwany = Convert.FromBase64String(czesci[1]);
        var obliczony = ObliczArgon2(pin, token.Id, sol);
        return CryptographicOperations.FixedTimeEquals(obliczony, oczekiwany);
    }

    private static string HashPin(string tokenId, string pin)
    {
        var sol = RandomNumberGenerator.GetBytes(16);
        var hash = ObliczArgon2(pin, tokenId, sol);
        return $"{Convert.ToBase64String(sol)}:{Convert.ToBase64String(hash)}";
    }

    private static byte[] ObliczArgon2(string pin, string tokenId, byte[] sol)
    {
        using var argon2 = new Argon2id(Encoding.UTF8.GetBytes(pin))
        {
            Salt = sol,
            AssociatedData = Encoding.UTF8.GetBytes(tokenId), // "zawsze łączony z tokenem", CLAUDE.md sekcja 4
            DegreeOfParallelism = Argon2Rownoleglosc,
            Iterations = Argon2Iteracje,
            MemorySize = Argon2PamiecKb
        };
        return argon2.GetBytes(32);
    }

    public string ComputeHash(string rawToken)
    {
        var znormalizowany = Normalizuj(rawToken);
        var bajty = HMACSHA256.HashData(_hmacKey, Encoding.UTF8.GetBytes(znormalizowany));
        return Convert.ToHexString(bajty);
    }

    private static string Normalizuj(string rawToken) =>
        rawToken.Trim().ToUpperInvariant().Replace("-", "").Replace(" ", "");

    private static string NewRawToken() =>
        string.Join('-', Enumerable.Range(0, BlokiTokenu).Select(_ => NewBlok()));

    private static string NewBlok()
    {
        Span<char> znaki = stackalloc char[ZnakiWBloku];
        for (var i = 0; i < ZnakiWBloku; i++)
            znaki[i] = AlfabetTokenu[RandomNumberGenerator.GetInt32(AlfabetTokenu.Length)];
        return new string(znaki);
    }
}
