using Dapper;
using Glosowania.Services;
using Xunit;

namespace Glosowania.Tests;

public sealed class TokenServiceTests : IDisposable
{
    private readonly TestDb _testDb = new();
    private readonly TokenService _tokenService;

    public TokenServiceTests()
    {
        _tokenService = new TokenService(_testDb.Db, new ServerSecretStore(_testDb.KeysDir), _testDb.AuditLog);
    }

    public void Dispose() => _testDb.Dispose();

    [Fact]
    public void WygenerowanyTokenDajeSieOdnalezcPoSurowejWartosci()
    {
        var pula = _tokenService.GenerateTokenPool(1);
        var token = Assert.Single(pula);

        var znaleziony = _tokenService.FindByRawToken(token.RawToken);

        Assert.NotNull(znaleziony);
        Assert.Equal(token.Id, znaleziony!.Id);
        Assert.Equal("issued", znaleziony.Status);
        Assert.Null(znaleziony.PinHash);
    }

    [Fact]
    public void SzukanieIgnorujeWielkoscLiterIMylniki()
    {
        var token = Assert.Single(_tokenService.GenerateTokenPool(1));

        var wariant = token.RawToken.ToLowerInvariant().Replace("-", " ");
        var znaleziony = _tokenService.FindByRawToken(wariant);

        Assert.NotNull(znaleziony);
        Assert.Equal(token.Id, znaleziony!.Id);
    }

    [Fact]
    public void NieistniejacyTokenNieJestZnajdowany()
    {
        _tokenService.GenerateTokenPool(1);
        Assert.Null(_tokenService.FindByRawToken("0000-0000-0000"));
    }

    [Fact]
    public void PoUstawieniuPinuStatusZmieniaSieZIssuedNaActive()
    {
        var token = Assert.Single(_tokenService.GenerateTokenPool(1));

        _tokenService.SetPin(token.Id, "1234");
        var znaleziony = _tokenService.FindByRawToken(token.RawToken)!;

        Assert.Equal("active", znaleziony.Status);
        Assert.NotNull(znaleziony.PinHash);
    }

    [Fact]
    public void PoprawnyPinPrzechodziWeryfikacje()
    {
        var token = Assert.Single(_tokenService.GenerateTokenPool(1));
        _tokenService.SetPin(token.Id, "1234");
        var znaleziony = _tokenService.FindByRawToken(token.RawToken)!;

        Assert.True(_tokenService.VerifyPin(znaleziony, "1234"));
    }

    [Fact]
    public void NiepoprawnyPinNiePrzechodziWeryfikacji()
    {
        var token = Assert.Single(_tokenService.GenerateTokenPool(1));
        _tokenService.SetPin(token.Id, "1234");
        var znaleziony = _tokenService.FindByRawToken(token.RawToken)!;

        Assert.False(_tokenService.VerifyPin(znaleziony, "9999"));
    }

    [Fact] // Argon2id AssociatedData = token_id: ten sam PIN na dwóch tokenach nie krzyżuje się
    public void TenSamPinNaDwochTokenachDajeInnyHash()
    {
        var tokeny = _tokenService.GenerateTokenPool(2);
        _tokenService.SetPin(tokeny[0].Id, "1234");
        _tokenService.SetPin(tokeny[1].Id, "1234");

        var pierwszy = _tokenService.FindByRawToken(tokeny[0].RawToken)!;
        var drugi = _tokenService.FindByRawToken(tokeny[1].RawToken)!;

        Assert.NotEqual(pierwszy.PinHash, drugi.PinHash);
        // ...i mimo to każdy weryfikuje się tylko przy swoim własnym token_id.
        Assert.True(_tokenService.VerifyPin(pierwszy, "1234"));
        Assert.True(_tokenService.VerifyPin(drugi, "1234"));
    }

    [Theory]
    [InlineData("revoked")]
    [InlineData("reserve")]
    public void TokenyRevokedIReserveNieMoganSieLogowac(string status)
    {
        var token = Assert.Single(_tokenService.GenerateTokenPool(1));
        using (var connection = _testDb.Db.OpenConnection())
            connection.Execute("UPDATE token SET status = @status WHERE id = @id", new { status, id = token.Id });

        var znaleziony = _tokenService.FindByRawToken(token.RawToken)!;

        Assert.False(znaleziony.MozeSieLogowac);
    }

    [Fact]
    public void TokenBezPinuNiePrzechodziWeryfikacji()
    {
        var token = Assert.Single(_tokenService.GenerateTokenPool(1));
        var znaleziony = _tokenService.FindByRawToken(token.RawToken)!;

        Assert.False(_tokenService.VerifyPin(znaleziony, "1234"));
    }

    [Fact]
    public void AnulowanyTokenNieMozeSieZalogowac()
    {
        var token = Assert.Single(_tokenService.GenerateTokenPool(1));

        Assert.Equal(TokenService.RevokeResult.Anulowano, _tokenService.Revoke(token.RawToken));
        Assert.Equal(TokenService.RevokeResult.JuzAnulowany, _tokenService.Revoke(token.RawToken));

        var wiersz = _tokenService.FindByRawToken(token.RawToken)!;
        Assert.Equal("revoked", wiersz.Status);
        Assert.False(wiersz.MozeSieLogowac);
        Assert.False(_tokenService.CzyMozeGlosowac(token.Id));
    }

    [Fact]
    public void AnulowanieNieistniejacegoTokenuNicNieRobi()
    {
        _tokenService.GenerateTokenPool(2);

        Assert.Equal(TokenService.RevokeResult.NieZnaleziono, _tokenService.Revoke("XXXX-XXXX-XXXX"));
        Assert.Equal(2, _tokenService.CountByStatus()["issued"]);
    }

    [Fact]
    public void AnulowanieWszystkichObejmujeCalaPuleZRezerwowymi()
    {
        _tokenService.GenerateTokenPool(3);
        _tokenService.GenerateTokenPool(2, "reserve");

        var (wynik, liczba) = _tokenService.RevokeAll();

        Assert.Equal(TokenService.RevokeAllResult.Anulowano, wynik);
        Assert.Equal(5, liczba);
        Assert.Equal(new Dictionary<string, int> { ["revoked"] = 5 }, _tokenService.CountByStatus());
    }

    [Fact]
    public void AnulowanieWszystkichZablokowaneGdyTrwaGlosowanie()
    {
        _tokenService.GenerateTokenPool(3);
        var votingService = new VotingService(_testDb.Db, _testDb.AuditLog);
        var votingId = votingService.CreateDraft(
            "Trwa", null, Glosowania.Domain.VotingType.Resolution, 1,
            Glosowania.Domain.Threshold.Simple, null, Glosowania.Domain.ThresholdBase.ValidVotes, []);
        votingService.Open(votingId);

        var (wynik, liczba) = _tokenService.RevokeAll();

        Assert.Equal(TokenService.RevokeAllResult.TrwaGlosowanie, wynik);
        Assert.Equal(0, liczba);
        Assert.Equal(3, _tokenService.CountByStatus()["issued"]);
    }

    [Fact]
    public void AnulowanyTokenNieJestLiczonyDoUprawnionychPrzyOtwarciu()
    {
        var pula = _tokenService.GenerateTokenPool(5);
        _tokenService.Revoke(pula[0].RawToken);
        _tokenService.Revoke(pula[1].RawToken);
        var votingService = new VotingService(_testDb.Db, _testDb.AuditLog);
        var votingId = votingService.CreateDraft(
            "Uprawnieni", null, Glosowania.Domain.VotingType.Resolution, 1,
            Glosowania.Domain.Threshold.Simple, null, Glosowania.Domain.ThresholdBase.ValidVotes, []);

        votingService.Open(votingId);

        Assert.Equal(3, votingService.Get(votingId)!.Value.Voting.EligibleCount);
    }
}
