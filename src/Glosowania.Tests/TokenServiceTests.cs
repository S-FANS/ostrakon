using Dapper;
using Glosowania.Data;
using Glosowania.Services;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Xunit;

namespace Glosowania.Tests;

// TokenService opiera się na dwóch osobnych połączeniach na wywołanie (Db.OpenConnection),
// więc w przeciwieństwie do InvariantTests potrzebuje bazy na pliku, nie ":memory:"
// (współdzielone ":memory:" bez utrzymywanego jednego połączenia znika między wywołaniami).
public sealed class TokenServiceTests : IDisposable
{
    private readonly string _dbPath;
    private readonly string _keysDir;
    private readonly TokenService _tokenService;

    public TokenServiceTests()
    {
        var roboczy = Path.Combine(Path.GetTempPath(), $"glosowania-test-{Guid.NewGuid():N}");
        Directory.CreateDirectory(roboczy);
        _dbPath = Path.Combine(roboczy, "test.db");
        _keysDir = roboczy;

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Glosowania"] = _dbPath
            })
            .Build();

        var db = new Db(config);
        using (var connection = db.OpenConnection())
            MigrationRunner.Run(connection);

        _tokenService = new TokenService(db, new ServerSecretStore(_keysDir));
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(Path.GetDirectoryName(_dbPath)))
            Directory.Delete(Path.GetDirectoryName(_dbPath)!, recursive: true);
    }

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
        var db = new Db(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Glosowania"] = _dbPath })
            .Build());
        using (var connection = db.OpenConnection())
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
}
