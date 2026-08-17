using System.Security.Cryptography;
using System.Text;
using Konscious.Security.Cryptography;

namespace Glosowania.Services;

// Jedno wspólne hasło operatora (nie konta per-osoba) — panelem admina posługuje się
// jedna osoba z fizycznym dostępem do serwera na sali. Hash argon2id trzymamy w pliku
// obok kluczy (jak ServerSecretStore), NIE w bazie: sekcja 6 CLAUDE.md zastrzega schemat
// bazy jako stały bez pytania, a dodanie tu tabeli konta admina byłoby taką zmianą.
public sealed class AdminAuthService
{
    // Osobny schemat cookie od logowania tokenem (CookieAuthenticationDefaults) — token
    // wyborcy i hasło administratora to dwa niezależne konteksty; jeden nie powinien
    // dawać uprawnień drugiego.
    public const string SchemeName = "Admin";

    private const int Argon2Iteracje = 3;
    private const int Argon2PamiecKb = 19 * 1024; // jak w TokenService — spójna polityka argon2 w projekcie
    private const int Argon2Rownoleglosc = 2;
    private static readonly byte[] KontekstAdmin = "admin-password"u8.ToArray();

    private readonly string _path;

    public AdminAuthService(string contentRootPath)
    {
        _path = Path.Combine(contentRootPath, "keys", "admin-password.hash");
    }

    public bool HasloJestUstawione => File.Exists(_path);

    public void UstawHaslo(string haslo)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        File.WriteAllText(_path, HashHasla(haslo));
    }

    public bool WeryfikujHaslo(string haslo)
    {
        if (!HasloJestUstawione)
            return false;

        var czesci = File.ReadAllText(_path).Split(':');
        var sol = Convert.FromBase64String(czesci[0]);
        var oczekiwany = Convert.FromBase64String(czesci[1]);
        var obliczony = ObliczArgon2(haslo, sol);
        return CryptographicOperations.FixedTimeEquals(obliczony, oczekiwany);
    }

    private static string HashHasla(string haslo)
    {
        var sol = RandomNumberGenerator.GetBytes(16);
        var hash = ObliczArgon2(haslo, sol);
        return $"{Convert.ToBase64String(sol)}:{Convert.ToBase64String(hash)}";
    }

    private static byte[] ObliczArgon2(string haslo, byte[] sol)
    {
        using var argon2 = new Argon2id(Encoding.UTF8.GetBytes(haslo))
        {
            Salt = sol,
            AssociatedData = KontekstAdmin,
            DegreeOfParallelism = Argon2Rownoleglosc,
            Iterations = Argon2Iteracje,
            MemorySize = Argon2PamiecKb
        };
        return argon2.GetBytes(32);
    }
}
