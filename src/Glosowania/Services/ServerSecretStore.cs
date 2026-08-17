using System.Security.Cryptography;

namespace Glosowania.Services;

// Trwałe sekrety serwera (np. klucz HMAC do haszowania tokenów) MUSZĄ przetrwać restart —
// inaczej po restarcie serwera żaden wcześniej wydany token nie dałby się już wyszukać
// w bazie (hash liczony nowym kluczem nie pasowałby do zapisanego w kolumnie token_hash).
// Pliki leżą w tym samym katalogu "keys", co klucze Data Protection (Program.cs), więc
// trafiają razem z nim do kopii zapasowych operatora.
public sealed class ServerSecretStore(string contentRootPath)
{
    private readonly string _directory = Path.Combine(contentRootPath, "keys");

    public byte[] GetOrCreate(string name, int lengthBytes)
    {
        Directory.CreateDirectory(_directory);
        var path = Path.Combine(_directory, $"{name}.key");

        if (File.Exists(path))
            return Convert.FromBase64String(File.ReadAllText(path));

        var key = RandomNumberGenerator.GetBytes(lengthBytes);
        File.WriteAllText(path, Convert.ToBase64String(key));
        return key;
    }
}
