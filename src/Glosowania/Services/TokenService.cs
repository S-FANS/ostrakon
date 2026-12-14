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
    private readonly AuditLog _auditLog;
    private readonly byte[] _hmacKey;

    public TokenService(Db db, ServerSecretStore secretStore, AuditLog auditLog)
    {
        _db = db;
        _auditLog = auditLog;
        _hmacKey = secretStore.GetOrCreate("token-hmac", 32);
    }

    // status: "issued" (zwykła pula, od razu użyteczna) albo "reserve" (kartki zapasowe
    // na wypadek zgubienia/uszkodzenia — czekają na ręczną aktywację, patrz ActivateReserve).
    public List<GeneratedToken> GenerateTokenPool(int liczba, string status = "issued")
    {
        if (status is not ("issued" or "reserve"))
            throw new ArgumentException("Nowo generowana pula może mieć tylko status 'issued' albo 'reserve'.", nameof(status));

        var wygenerowane = new List<GeneratedToken>(liczba);
        using var connection = _db.OpenConnection();
        using var transaction = connection.BeginTransaction();

        for (var i = 0; i < liczba; i++)
        {
            var raw = NewRawToken();
            var id = IdGenerator.NewTokenId();
            connection.Execute(
                "INSERT INTO token (id, token_hash, pin_hash, status) VALUES (@id, @hash, NULL, @status)",
                new { id, hash = ComputeHash(raw), status }, transaction);
            wygenerowane.Add(new GeneratedToken(id, raw));
        }

        transaction.Commit();
        return wygenerowane;
    }

    public enum ActivateReserveResult { Aktywowano, NieZnaleziono, NieJestRezerwowy }

    // Aktywacja tokenu rezerwowego (CLAUDE.md Etap 5) — operator wpisuje surowy token
    // z FIZYCZNEJ zapasowej kartki (tak jak przy logowaniu), nie wybiera z listy: baza
    // i tak nie przechowuje niczego, co pozwoliłoby rozpoznać kartkę inaczej niż po
    // wpisaniu jej treści.
    public ActivateReserveResult ActivateReserve(string rawToken)
    {
        var token = FindByRawToken(rawToken);
        if (token is null)
            return ActivateReserveResult.NieZnaleziono;
        if (token.Status != "reserve")
            return ActivateReserveResult.NieJestRezerwowy;

        using var connection = _db.OpenConnection();
        connection.Execute(
            "UPDATE token SET status = 'issued' WHERE id = @id AND status = 'reserve'",
            new { id = token.Id });

        _auditLog.Zapisz("reserve_activated", new { tokenId = token.Id });
        return ActivateReserveResult.Aktywowano;
    }

    public enum RevokeResult { Anulowano, NieZnaleziono, JuzAnulowany }

    // Anulowanie pojedynczej kartki (np. niewydana kartka z nadwyżki puli, uszkodzona,
    // wydrukowana przez pomyłkę). Tak jak przy aktywacji rezerwy operator wpisuje surowy
    // token z FIZYCZNEJ kartki — baza nie ma nic innego, po czym dałoby się ją wskazać.
    // Token anulowany nie zaloguje się, a CastVote odrzuci głos nawet z wcześniej
    // wydanym ciasteczkiem. Już oddane głosy zostają (są anonimowe — nie da się ich cofnąć).
    // Dozwolone także w trakcie głosowania; eligible_count otwartego głosowania się
    // nie zmienia (snapshot z chwili otwarcia).
    public RevokeResult Revoke(string rawToken)
    {
        var token = FindByRawToken(rawToken);
        if (token is null)
            return RevokeResult.NieZnaleziono;
        if (token.Status == "revoked")
            return RevokeResult.JuzAnulowany;

        using var connection = _db.OpenConnection();
        connection.Execute("UPDATE token SET status = 'revoked' WHERE id = @id", new { id = token.Id });

        _auditLog.Zapisz("token_revoked", new { tokenId = token.Id });
        return RevokeResult.Anulowano;
    }

    public enum RevokeAllResult { Anulowano, TrwaGlosowanie }

    // Anulowanie CAŁEJ puli (np. pomyłka przy generowaniu przed zjazdem). Blokowane,
    // gdy jakiekolwiek głosowanie jest otwarte — to operacja "od nowa", nie na trakcie
    // głosowania. Sprawdzenie i zmiana w jednym poleceniu, żeby nie dało się wcisnąć
    // otwarcia głosowania pomiędzy nimi.
    public (RevokeAllResult Wynik, int Liczba) RevokeAll()
    {
        using var connection = _db.OpenConnection();
        using var transaction = connection.BeginTransaction();

        var trwa = connection.QuerySingle<long>(
            "SELECT COUNT(*) FROM voting WHERE status = 'open'", transaction: transaction) > 0;
        if (trwa)
            return (RevokeAllResult.TrwaGlosowanie, 0);

        var liczba = connection.Execute("UPDATE token SET status = 'revoked' WHERE status <> 'revoked'", transaction: transaction);
        transaction.Commit();

        _auditLog.Zapisz("all_tokens_revoked", new { liczba });
        return (RevokeAllResult.Anulowano, liczba);
    }

    // Liczby tokenów wg statusu — do kontroli puli (np. "wydrukowano 35, a w bazie jest 70
    // wydanych" = pula wygenerowana dwa razy).
    public Dictionary<string, int> CountByStatus()
    {
        using var connection = _db.OpenConnection();
        return connection.Query<(string Status, long Liczba)>("SELECT status, COUNT(*) FROM token GROUP BY status")
            .ToDictionary(r => r.Status, r => (int)r.Liczba);
    }

    public bool CzyMozeGlosowac(string tokenId)
    {
        using var connection = _db.OpenConnection();
        return connection.QuerySingle<long>(
            "SELECT COUNT(*) FROM token WHERE id = @tokenId AND status IN ('issued', 'active')", new { tokenId }) > 0;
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
