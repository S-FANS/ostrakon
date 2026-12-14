using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dapper;
using Glosowania.Data;

namespace Glosowania.Services;

public sealed record IntegrityCheckResult(bool Nienaruszony, long? PierwszyNaruszonyWpisId, string? Powod, int LiczbaWpisow)
{
    public static IntegrityCheckResult Ok(int liczbaWpisow) => new(true, null, null, liczbaWpisow);
    public static IntegrityCheckResult Blad(long id, string powod) => new(false, id, powod, 0);
}

// Łańcuch hashy (CLAUDE.md sekcja 6/11): każdy wpis zawiera SHA-256 poprzedniego wpisu,
// więc ręczna zmiana JAKIEGOKOLWIEK wcześniejszego wpisu psuje weryfikację wszystkich
// kolejnych. To zwykły (niekluczowany) SHA-256, nie HMAC — sekcja 13 jest jasna, że to
// mechanizm WYKRYWALNOŚCI ingerencji, nie kryptograficzny dowód nie do obalenia przez
// kogoś z pełnym dostępem administracyjnym do bazy (taka osoba mogłaby przeliczyć cały
// łańcuch na nowo — to już poza tym, co system może technicznie uniemożliwić).
//
// NIGDY nie rejestruje faktu oddania konkretnego głosu (I10) — DozwoloneTypyZdarzen jest
// zamkniętą listą z DDL (sekcja 6). Nie dopisuj tu "vote_cast" ani podobnych.
public sealed class AuditLog(Db db)
{
    private static readonly string[] DozwoloneTypyZdarzen =
        ["voting_created", "opened", "closed", "published", "reserve_activated", "token_revoked", "all_tokens_revoked"];

    public void Zapisz(string eventType, object payload)
    {
        if (!DozwoloneTypyZdarzen.Contains(eventType))
        {
            throw new ArgumentException(
                $"Nieznany typ zdarzenia audytowego: '{eventType}'. Log audytowy nigdy nie rejestruje " +
                "faktu oddania głosu (I10) — jeśli to nowe zdarzenie administracyjne, dopisz je do " +
                "DozwoloneTypyZdarzen; nie omijaj tej listy przekazując dowolny string.",
                nameof(eventType));
        }

        var payloadJson = JsonSerializer.Serialize(payload);
        var occurredAt = DateTimeOffset.UtcNow.ToString("O");

        using var connection = db.OpenConnection();
        using var transaction = connection.BeginTransaction();

        var poprzedniHash = connection.QuerySingleOrDefault<string>(
            "SELECT hash FROM audit_log ORDER BY id DESC LIMIT 1", transaction: transaction) ?? "";

        var hash = ObliczHash(poprzedniHash, eventType, payloadJson, occurredAt);

        connection.Execute(
            """
            INSERT INTO audit_log (event_type, payload, occurred_at, prev_hash, hash)
            VALUES (@eventType, @payloadJson, @occurredAt, @poprzedniHash, @hash)
            """,
            new { eventType, payloadJson, occurredAt, poprzedniHash, hash }, transaction);

        transaction.Commit();
    }

    public IntegrityCheckResult SprawdzIntegralnosc()
    {
        using var connection = db.OpenConnection();
        var wpisy = connection.Query<AuditLogRow>(
            """
            SELECT id AS Id, event_type AS EventType, payload AS Payload,
                   occurred_at AS OccurredAt, prev_hash AS PrevHash, hash AS Hash
            FROM audit_log ORDER BY id ASC
            """).ToList();

        var oczekiwanyPoprzedniHash = "";
        foreach (var wpis in wpisy)
        {
            if (wpis.PrevHash != oczekiwanyPoprzedniHash)
                return IntegrityCheckResult.Blad(wpis.Id, "prev_hash nie zgadza się z hashem poprzedniego wpisu");

            var oczekiwanyHash = ObliczHash(wpis.PrevHash, wpis.EventType, wpis.Payload, wpis.OccurredAt);
            if (wpis.Hash != oczekiwanyHash)
                return IntegrityCheckResult.Blad(wpis.Id, "hash nie zgadza się z zawartością wpisu");

            oczekiwanyPoprzedniHash = wpis.Hash;
        }

        return IntegrityCheckResult.Ok(wpisy.Count);
    }

    private static string ObliczHash(string prevHash, string eventType, string payloadJson, string occurredAt)
    {
        var dane = $"{prevHash}|{eventType}|{payloadJson}|{occurredAt}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(dane)));
    }

    private sealed record AuditLogRow(long Id, string EventType, string Payload, string OccurredAt, string PrevHash, string Hash);
}
