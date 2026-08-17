using System.Security.Cryptography;

namespace Glosowania.Domain;

// Generowanie identyfikatorów WYŁĄCZNIE przez RandomNumberGenerator (CSPRNG) —
// nigdy System.Random (CLAUDE.md sekcja 8, pułapki .NET).
//
// option_id ma stałą długość dla WSZYSTKICH opcji w systemie (nie tylko w obrębie
// jednego głosowania) — to jest warunek obrony przed analizą ruchu (sekcja 10, I9):
// pakiet z żądaniem głosu musi mieć tę samą długość niezależnie od tego, na którą
// opcję ktoś głosuje. Nie skracaj/wydłużaj tej wartości "dla czytelności" w URL-ach.
public static class IdGenerator
{
    private const string Alfabet32 = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ"; // bez znaków mylących: 0/O, 1/I/L
    public const int DlugoscOptionId = 8;

    public static string NewBallotId() => NewUuidV4();

    public static string NewTokenId() => NewUuidV4();

    public static string NewVotingId() => NewUuidV4();

    public static string NewOptionId() => NewLosowyCiag(DlugoscOptionId);

    // Taka sama długość jak option_id to zbieg okoliczności alfabetu, nie wymóg —
    // confirmation_code nie bierze udziału w obronie przed analizą ruchu (sekcja 10).
    public static string NewConfirmationCode() => NewLosowyCiag(8);

    private static string NewUuidV4()
    {
        Span<byte> bytes = stackalloc byte[16];
        RandomNumberGenerator.Fill(bytes);
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x40); // wersja 4
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80); // wariant RFC 4122
        return new Guid(bytes).ToString();
    }

    private static string NewLosowyCiag(int dlugosc)
    {
        Span<char> wynik = stackalloc char[dlugosc];
        for (var i = 0; i < dlugosc; i++)
        {
            wynik[i] = Alfabet32[RandomNumberGenerator.GetInt32(Alfabet32.Length)];
        }
        return new string(wynik);
    }
}
