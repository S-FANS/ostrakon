using Glosowania.Data;
using Microsoft.AspNetCore.DataProtection;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddRazorPages();

// Klucze Data Protection MUSZĄ przetrwać restart serwera. Domyślnie ASP.NET Core
// trzyma je w pamięci/profilu użytkownika i potrafi je zregenerować przy starcie —
// przy realnym zjeździe oznaczałoby to wylogowanie wszystkich 30 osób w środku
// sesji głosowań, gdyby serwer (laptop) się zrestartował. Katalog "keys" leży
// obok bazy i trafia do kopii zapasowych razem z nią.
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(builder.Environment.ContentRootPath, "keys")))
    .SetApplicationName("Glosowania");

builder.Services.AddSingleton<Db>();

var app = builder.Build();

// CELOWO BRAK UseHttpLogging / W3CLogger / Serilog z request-loggingiem (niezmiennik I5).
// Endpoint oddania głosu nie może zostawiać śladu IP ani User-Agent w żadnym logu —
// przy 30 osobach uprawnionych to wystarczyłoby do odtworzenia "kto na kogo głosował".
// Nie dodawaj tu middleware'u logującego żądania, nawet do debugowania — patrz CLAUDE.md sekcja 1 i 4.

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();

app.UseRouting();

app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();

// Migracje uruchamiamy raz przy starcie, na osobnym połączeniu, przed przyjęciem
// pierwszego żądania — offline'owy serwer na sali nie może czekać na leniwą inicjalizację.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<Db>();
    using var connection = db.OpenConnection();
    MigrationRunner.Run(connection);
}

app.Run();

// Umożliwia testom integracyjnym (WebApplicationFactory) odwołanie się do tej klasy.
public partial class Program;
