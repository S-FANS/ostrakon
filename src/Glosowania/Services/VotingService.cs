using Dapper;
using Glosowania.Data;
using Glosowania.Domain;

namespace Glosowania.Services;

public sealed record VotingSummary(string Id, string Title, string Type, string Status);

// Grupa: 0 = otwarte, 1 = ostatnio zamknięte, 2 = szkice, 3 = zakończone wcześniej.
public sealed record AdminVotingSummary(string Id, string Title, string Type, string Status, long Grupa);

// CRUD konfiguracji głosowań + otwieranie/zamykanie/publikowanie. Zdarzenia
// administracyjne (utworzenie, otwarcie, zamknięcie, publikacja) trafiają do AuditLog —
// nigdy treść ani fakt oddania konkretnego głosu (I10), tylko fakty na poziomie
// całego głosowania.
public sealed class VotingService(Db db, AuditLog auditLog)
{
    // Tworzy draft i GENERUJE jego opcje z rolami (option.kind) — to jedyne miejsce,
    // które wie, jak z typu głosowania powstaje karta:
    //   Resolution   — zawsze Za / Przeciw / Wstrzymuję się; 'wpisy' są ignorowane,
    //   PersonList   — 'wpisy' to osoby; dla każdej Za / Przeciw / Wstrzymuję się,
    //   SeatElection — jak PersonList; maxSelections = liczba mandatów = limit "Za" na karcie,
    //   Single/Multi — 'wpisy' to opcje wyboru; opcjonalnie dodatkowe "Wstrzymuję się".
    // Konfiguracja jest sprawdzana TUTAJ, a nie dopiero przy liczeniu: błąd ma wyjść
    // przy tworzeniu głosowania, a nie jako wyjątek na ekranie wyników po zjeździe.
    public string CreateDraft(
        string title, string? description, VotingType type, int maxSelections,
        Threshold threshold, double? thresholdPercent, ThresholdBase thresholdBase,
        IReadOnlyList<string> wpisy, bool zOpcjaWstrzymujeSie = false)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("Podaj tytuł głosowania.");

        var opcje = GenerujOpcje(type, wpisy, zOpcjaWstrzymujeSie);
        var liczbaWyborow = opcje.Count(o => o.Kind == OptionKind.Choice);

        maxSelections = type switch
        {
            VotingType.MultiChoice when maxSelections < 1 || maxSelections > liczbaWyborow =>
                throw new ArgumentException($"Liczba wyborów na karcie musi być od 1 do {liczbaWyborow} (liczby opcji)."),
            VotingType.MultiChoice => maxSelections,
            VotingType.PersonList => wpisy.Count, // tyle zaznaczeń ma kompletna karta (informacyjnie)
            VotingType.SeatElection when maxSelections < 1 =>
                throw new ArgumentException("Podaj liczbę mandatów (co najmniej 1)."),
            VotingType.SeatElection => maxSelections,
            _ => 1
        };

        // Wybory do organu: Ordynacja FANS — "wybierani zwykłą większością głosów".
        // Zwykła większość jest filtrem przed rankingiem (VoteCounter.Ranking), więc próg
        // z formularza jest nadpisywany — nie da się go tu pomyłkowo zmienić.
        if (type == VotingType.SeatElection)
            (threshold, thresholdPercent, thresholdBase) = (Threshold.Simple, null, ThresholdBase.ValidVotes);

        if (threshold == Threshold.Custom)
        {
            if (thresholdPercent is not { } procent)
                throw new ArgumentException("Dla progu „własny procent” podaj procent.");
            // Większość kwalifikowana to z definicji statutu "wyższa niż bezwzględna" (> 50%).
            // 100% jest nieosiągalne przy ścisłej nierówności (VoteCounter.Przeszlo).
            if (procent is <= 50 or >= 100)
                throw new ArgumentException("Własny procent musi być większy niż 50 i mniejszy niż 100.");
        }
        else
        {
            thresholdPercent = null;
        }

        if (threshold == Threshold.Simple && thresholdBase != ThresholdBase.ValidVotes)
            throw new ArgumentException(
                "Zwykła większość porównuje głosy „za” z „przeciw” — liczy się zawsze od głosów ważnych. " +
                "Dla podstawy „liczba uprawnionych” lub „wszystkie oddane” wybierz większość bezwzględną lub kwalifikowaną.");

        var votingId = IdGenerator.NewVotingId();

        using var connection = db.OpenConnection();
        using var transaction = connection.BeginTransaction();

        connection.Execute(
            """
            INSERT INTO voting (id, title, description, type, max_selections,
                                 threshold, threshold_percent, threshold_base, status, eligible_count)
            VALUES (@votingId, @title, @description, @type, @maxSelections,
                    @threshold, @thresholdPercent, @thresholdBase, 'draft', NULL)
            """,
            new
            {
                votingId,
                title,
                description,
                type = type.ToDb(),
                maxSelections,
                threshold = threshold.ToDb(),
                thresholdPercent,
                thresholdBase = thresholdBase.ToDb()
            }, transaction);

        var sortOrder = 0;
        foreach (var (label, kind) in opcje)
        {
            connection.Execute(
                "INSERT INTO option (id, voting_id, label, sort_order, kind) VALUES (@id, @votingId, @label, @sortOrder, @kind)",
                new { id = IdGenerator.NewOptionId(), votingId, label, sortOrder, kind = kind.ToDb() }, transaction);
            sortOrder++;
        }

        transaction.Commit();
        auditLog.Zapisz("voting_created", new { votingId, title });
        return votingId;
    }

    private static List<(string Label, OptionKind Kind)> GenerujOpcje(
        VotingType type, IReadOnlyList<string> wpisy, bool zOpcjaWstrzymujeSie)
    {
        var czyste = wpisy.Select(w => w.Trim()).Where(w => w.Length > 0).ToList();
        var trojka = PersonListOptions.Captions.Zip(PersonListOptions.Kinds);

        switch (type)
        {
            case VotingType.Resolution:
                return trojka.Select(p => (p.First, p.Second)).ToList();

            case VotingType.PersonList:
            case VotingType.SeatElection:
                if (czyste.Count < 1)
                    throw new ArgumentException("Podaj co najmniej jedną osobę (po jednej na linię).");
                return czyste
                    .SelectMany(osoba => Enumerable.Range(0, PersonListOptions.Captions.Length)
                        .Select(i => (PersonListOptions.BudujEtykiete(osoba, i), PersonListOptions.Kinds[i])))
                    .ToList();

            default:
                if (czyste.Count < 2)
                    throw new ArgumentException("Podaj co najmniej dwie opcje (po jednej na linię).");
                var opcje = czyste.Select(w => (w, OptionKind.Choice)).ToList();
                if (zOpcjaWstrzymujeSie)
                    opcje.Add((PersonListOptions.Captions[2], OptionKind.Abstain));
                return opcje;
        }
    }

    // Lista dla panelu admina, ułożona tak, żeby na zjeździe przy ~20 głosowaniach nie
    // trzeba było przewijać: najpierw otwarte, potem to ostatnio zamknięte (zwykle właśnie
    // wróciliśmy z rzutnika i chcemy wyników), potem szkice do otwarcia, na końcu reszta.
    // Kolejność zamknięć bierzemy z audit_log (id rośnie z czasem, zdarzenie 'closed' jest
    // na poziomie całego głosowania — nic nie mówi o pojedynczych głosach, I10).
    public List<AdminVotingSummary> ListAll()
    {
        using var connection = db.OpenConnection();
        return connection.Query<AdminVotingSummary>(
            """
            WITH zamkniecia AS (
                SELECT json_extract(payload, '$.votingId') AS voting_id, MAX(id) AS kolejnosc
                FROM audit_log WHERE event_type = 'closed'
                GROUP BY json_extract(payload, '$.votingId')
            ),
            z AS (
                SELECT v.id, v.title, v.type, v.status, v.rowid AS r, zam.kolejnosc
                FROM voting v LEFT JOIN zamkniecia zam ON zam.voting_id = v.id
            )
            SELECT id AS Id, title AS Title, type AS Type, status AS Status,
                   CASE
                       WHEN status = 'open' THEN 0
                       WHEN status IN ('closed', 'published')
                            AND kolejnosc = (SELECT MAX(kolejnosc) FROM z) THEN 1
                       WHEN status = 'draft' THEN 2
                       ELSE 3
                   END AS Grupa
            FROM z
            ORDER BY Grupa, kolejnosc DESC, r DESC
            """).ToList();
    }

    public (Voting Voting, List<Option> Options)? Get(string votingId)
    {
        using var connection = db.OpenConnection();

        var wiersz = connection.QuerySingleOrDefault<VotingRow>(
            """
            SELECT id AS Id, title AS Title, description AS Description, type AS Type,
                   max_selections AS MaxSelections,
                   threshold AS Threshold, threshold_percent AS ThresholdPercent,
                   threshold_base AS ThresholdBase,
                   status AS Status, eligible_count AS EligibleCount
            FROM voting WHERE id = @votingId
            """, new { votingId });
        if (wiersz is null)
            return null;

        var opcje = connection.Query<OptionRow>(
            """
            SELECT id AS Id, voting_id AS VotingId, label AS Label, sort_order AS SortOrder, kind AS Kind
            FROM option WHERE voting_id = @votingId ORDER BY sort_order
            """, new { votingId }).Select(o => o.ToDomain()).ToList();

        return (wiersz.ToDomain(), opcje);
    }

    // Zdjęcie liczby uprawnionych robimy DOKŁADNIE w momencie otwarcia (eligible_count na
    // voting to snapshot, sekcja 6 DDL) — kolejne aktywacje/anulowania tokenów celowo nie
    // zmieniają już otwartego/zamkniętego głosowania. Jedno polecenie UPDATE, żeby liczba
    // i zmiana statusu były atomowe (nikt nie anuluje tokenu "pomiędzy").
    public void Open(string votingId)
    {
        using var connection = db.OpenConnection();
        var wiersze = connection.Execute(
            """
            UPDATE voting
            SET status = 'open',
                eligible_count = (SELECT COUNT(*) FROM token WHERE status IN ('issued', 'active'))
            WHERE id = @votingId AND status = 'draft'
            """, new { votingId });

        if (wiersze > 0)
        {
            var eligibleCount = connection.QuerySingle<int>(
                "SELECT eligible_count FROM voting WHERE id = @votingId", new { votingId });
            auditLog.Zapisz("opened", new { votingId, eligibleCount });
        }
    }

    public void Close(string votingId)
    {
        int wiersze;
        using (var connection = db.OpenConnection())
        {
            wiersze = connection.Execute(
                "UPDATE voting SET status = 'closed' WHERE id = @votingId AND status = 'open'", new { votingId });
        }

        if (wiersze > 0)
        {
            auditLog.Zapisz("closed", new { votingId });
            // Przepisanie pliku bazy usuwa fizyczną kolejność wstawiania kart i wpisów
            // token_usage (I11) — patrz Db.PrzebudujPlik. Porażka nie cofa zamknięcia;
            // BackupService ponawia przebudowę co cykl.
            db.PrzebudujPlik();
        }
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

        // Odwrotność GenerujOpcje: z opcji z rolami z powrotem do tego, co wpisał admin.
        var wpisy = voting.Type switch
        {
            VotingType.PersonList or VotingType.SeatElection => options.Where(o => o.Kind == OptionKind.For)
                .Select(o => PersonListOptions.NazwaKandydata(o.Label)).ToList(),
            _ => options.Where(o => o.Kind == OptionKind.Choice).Select(o => o.Label).ToList()
        };

        return CreateDraft(
            voting.Title + " (II tura)", voting.Description, voting.Type, voting.MaxSelections,
            voting.Threshold, voting.ThresholdPercent, voting.ThresholdBase,
            wpisy, zOpcjaWstrzymujeSie: options.Any(o => o.Kind == OptionKind.Abstain));
    }

    public bool CzyTrwaJakiesGlosowanie()
    {
        using var connection = db.OpenConnection();
        return connection.QuerySingle<long>("SELECT COUNT(*) FROM voting WHERE status = 'open'") > 0;
    }

    // Stan "co jest teraz otwarte" dla automatycznego odświeżania telefonów (/sse/glosowania).
    // Celowo GLOBALNY, a nie per token: każdy telefon dostaje ten sam strumień, więc ani treść,
    // ani długość, ani moment wiadomości nie zależą od tego, kto głosował (sekcja 10).
    // Identyfikatory otwartych głosowań nie są tajne — i tak widać je w adresach stron.
    // Sortowanie po id (nie po rowid), żeby ten sam zbiór dawał zawsze ten sam napis.
    public string OtwarteGlosowaniaStan()
    {
        using var connection = db.OpenConnection();
        return string.Join(",", connection.Query<string>(
            "SELECT id FROM voting WHERE status = 'open' ORDER BY id"));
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
    // niejawnego zawężania Int64->Int32. Zawężamy dopiero w ToDomain().
    private sealed record VotingRow(
        string Id, string Title, string? Description, string Type, long MaxSelections,
        string Threshold, double? ThresholdPercent, string ThresholdBase,
        string Status, long? EligibleCount)
    {
        public Voting ToDomain() => new(
            Id, Title, Description, EnumMapping.ParseVotingType(Type), (int)MaxSelections,
            EnumMapping.ParseThreshold(Threshold), ThresholdPercent, EnumMapping.ParseThresholdBase(ThresholdBase),
            Status, (int?)EligibleCount);
    }

    private sealed record OptionRow(string Id, string VotingId, string Label, long SortOrder, string Kind)
    {
        public Option ToDomain() => new(Id, VotingId, Label, (int)SortOrder, EnumMapping.ParseOptionKind(Kind));
    }
}
