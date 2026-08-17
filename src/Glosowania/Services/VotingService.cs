using Dapper;
using Glosowania.Data;
using Glosowania.Domain;

namespace Glosowania.Services;

public sealed record VotingSummary(string Id, string Title, string Type, string Status);

// CRUD konfiguracji głosowań + otwieranie/zamykanie/publikowanie. Zdarzenia
// administracyjne (utworzenie, otwarcie, zamknięcie, publikacja) trafiają do AuditLog —
// nigdy treść ani fakt oddania konkretnego głosu (I10), tylko fakty na poziomie
// całego głosowania.
public sealed class VotingService(Db db, AuditLog auditLog)
{
    public string CreateDraft(
        string title, string? description, VotingType type, int maxSelections, bool allowEmpty,
        Threshold threshold, double? thresholdPercent, ThresholdBase thresholdBase, bool abstainCountsInBase,
        IReadOnlyList<string> optionLabels)
    {
        if (optionLabels.Count < 2)
            throw new ArgumentException("Głosowanie potrzebuje co najmniej dwóch opcji.");

        var votingId = IdGenerator.NewVotingId();

        using var connection = db.OpenConnection();
        using var transaction = connection.BeginTransaction();

        connection.Execute(
            """
            INSERT INTO voting (id, title, description, type, max_selections, allow_empty,
                                 threshold, threshold_percent, threshold_base, abstain_counts_in_base,
                                 status, eligible_count)
            VALUES (@votingId, @title, @description, @type, @maxSelections, @allowEmpty,
                    @threshold, @thresholdPercent, @thresholdBase, @abstainCountsInBase,
                    'draft', NULL)
            """,
            new
            {
                votingId,
                title,
                description,
                type = type.ToDb(),
                maxSelections,
                allowEmpty,
                threshold = threshold.ToDb(),
                thresholdPercent,
                thresholdBase = thresholdBase.ToDb(),
                abstainCountsInBase
            }, transaction);

        var sortOrder = 0;
        foreach (var label in optionLabels)
        {
            connection.Execute(
                "INSERT INTO option (id, voting_id, label, sort_order) VALUES (@id, @votingId, @label, @sortOrder)",
                new { id = IdGenerator.NewOptionId(), votingId, label, sortOrder }, transaction);
            sortOrder++;
        }

        transaction.Commit();
        auditLog.Zapisz("voting_created", new { votingId, title });
        return votingId;
    }

    public List<VotingSummary> ListAll()
    {
        using var connection = db.OpenConnection();
        return connection.Query<VotingSummary>(
            "SELECT id AS Id, title AS Title, type AS Type, status AS Status FROM voting ORDER BY rowid DESC").ToList();
    }

    public (Voting Voting, List<Option> Options)? Get(string votingId)
    {
        using var connection = db.OpenConnection();

        var wiersz = connection.QuerySingleOrDefault<VotingRow>(
            """
            SELECT id AS Id, title AS Title, description AS Description, type AS Type,
                   max_selections AS MaxSelections, allow_empty AS AllowEmpty,
                   threshold AS Threshold, threshold_percent AS ThresholdPercent,
                   threshold_base AS ThresholdBase, abstain_counts_in_base AS AbstainCountsInBase,
                   status AS Status, eligible_count AS EligibleCount
            FROM voting WHERE id = @votingId
            """, new { votingId });
        if (wiersz is null)
            return null;

        var opcje = connection.Query<OptionRow>(
            """
            SELECT id AS Id, voting_id AS VotingId, label AS Label, sort_order AS SortOrder
            FROM option WHERE voting_id = @votingId ORDER BY sort_order
            """, new { votingId }).Select(o => o.ToDomain()).ToList();

        return (wiersz.ToDomain(), opcje);
    }

    // Zdjęcie liczby uprawnionych robimy DOKŁADNIE w momencie otwarcia (eligible_count na
    // voting to snapshot, sekcja 6 DDL) — kolejne aktywacje tokenów rezerwowych (Etap 5)
    // celowo nie zmieniają tego już otwartego/zamkniętego głosowania.
    public void Open(string votingId)
    {
        using var connection = db.OpenConnection();
        var eligibleCount = connection.QuerySingle<int>(
            "SELECT COUNT(*) FROM token WHERE status IN ('issued', 'active')");
        var wiersze = connection.Execute(
            "UPDATE voting SET status = 'open', eligible_count = @eligibleCount WHERE id = @votingId AND status = 'draft'",
            new { eligibleCount, votingId });

        if (wiersze > 0)
            auditLog.Zapisz("opened", new { votingId, eligibleCount });
    }

    public void Close(string votingId)
    {
        using var connection = db.OpenConnection();
        var wiersze = connection.Execute(
            "UPDATE voting SET status = 'closed' WHERE id = @votingId AND status = 'open'", new { votingId });

        if (wiersze > 0)
            auditLog.Zapisz("closed", new { votingId });
    }

    // 'closed' -> 'published' to osobny, celowy krok administratora (nie automatyczny
    // efekt zamknięcia) — wyniki są już liczalne od 'closed' (I6, patrz ResultsService),
    // 'published' oznacza świadome ogłoszenie/zatwierdzenie do protokołu (Etap 5).
    public void Publish(string votingId)
    {
        using var connection = db.OpenConnection();
        var wiersze = connection.Execute(
            "UPDATE voting SET status = 'published' WHERE id = @votingId AND status = 'closed'", new { votingId });

        if (wiersze > 0)
            auditLog.Zapisz("published", new { votingId });
    }

    // Nowy, niezależny draft z tą samą konfiguracją i opcjami — dla głosowań, w których
    // żadna opcja nie osiągnęła progu i trzeba powtórzyć wybór (np. remis albo brak
    // większości). Admin edytuje/otwiera go tak jak każdy inny draft.
    public string CreateSecondRound(string sourceVotingId)
    {
        var dane = Get(sourceVotingId) ?? throw new InvalidOperationException("Nie znaleziono głosowania.");
        var (voting, options) = dane;

        return CreateDraft(
            voting.Title + " (II tura)", voting.Description, voting.Type, voting.MaxSelections, voting.AllowEmpty,
            voting.Threshold, voting.ThresholdPercent, voting.ThresholdBase, voting.AbstainCountsInBase,
            options.Select(o => o.Label).ToList());
    }

    public List<VotingSummary> ListOpenForToken(string tokenId)
    {
        using var connection = db.OpenConnection();
        return connection.Query<VotingSummary>(
            """
            SELECT v.id AS Id, v.title AS Title, v.type AS Type, v.status AS Status
            FROM voting v
            WHERE v.status = 'open'
              AND NOT EXISTS (
                  SELECT 1 FROM token_usage tu WHERE tu.voting_id = v.id AND tu.token_id = @tokenId
              )
            ORDER BY v.rowid
            """, new { tokenId }).ToList();
    }

    // Wszystkie kolumny INTEGER jako long (nie int/bool): SQLite/Microsoft.Data.Sqlite
    // zawsze zwraca INTEGER jako Int64, a Dapper przy materializacji wielokolumnowej przez
    // konstruktor rekordu (nie przez settery) wymaga DOKŁADNEGO dopasowania typu — bez
    // niejawnego zawężania Int64->Int32 ani konwersji Int64->bool. Zawężamy/konwertujemy
    // dopiero w ToDomain().
    private sealed record VotingRow(
        string Id, string Title, string? Description, string Type, long MaxSelections, long AllowEmpty,
        string Threshold, double? ThresholdPercent, string ThresholdBase, long AbstainCountsInBase,
        string Status, long? EligibleCount)
    {
        public Voting ToDomain() => new(
            Id, Title, Description, EnumMapping.ParseVotingType(Type), (int)MaxSelections, AllowEmpty != 0,
            EnumMapping.ParseThreshold(Threshold), ThresholdPercent, EnumMapping.ParseThresholdBase(ThresholdBase),
            AbstainCountsInBase != 0, Status, (int?)EligibleCount);
    }

    private sealed record OptionRow(string Id, string VotingId, string Label, long SortOrder)
    {
        public Option ToDomain() => new(Id, VotingId, Label, (int)SortOrder);
    }
}
