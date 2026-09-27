using Glosowania.Domain;
using Xunit;

namespace Glosowania.Tests;

public sealed class ConfirmationCodeColorTests
{
    [Fact]
    public void TenSamKodZawszeMaTenSamKolor()
    {
        var kod = IdGenerator.NewConfirmationCode();
        Assert.Equal(ConfirmationCodeColor.Dla(kod), ConfirmationCodeColor.Dla(kod));
    }

    [Fact]
    public void KlasyCssMajaTeSamaDlugosc()
    {
        Assert.Single(ConfirmationCodeColor.Paleta.Select(k => k.KlasaCss.Length).Distinct());
    }

    [Fact]
    public void LosoweKodyTrafiajaWKazdyKolor()
    {
        var uzyte = Enumerable.Range(0, 500)
            .Select(_ => ConfirmationCodeColor.Dla(IdGenerator.NewConfirmationCode()).Indeks)
            .ToHashSet();
        Assert.Equal(ConfirmationCodeColor.Paleta.Count, uzyte.Count);
    }
}
