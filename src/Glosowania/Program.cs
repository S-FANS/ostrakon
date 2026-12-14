using System.Net;
using System.Security.Authentication;
using Dapper;
using Glosowania.Data;
using Glosowania.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;

var builder = WebApplication.CreateBuilder(args);

// Lokalne nadpisania konfiguracji (np. nazwa i hasło WiFi drukowane na kartkach).
// Plik jest w .gitignore — repozytorium jest publiczne, sekrety sali nie trafiają do gita.
builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false);

// TLS 1.3 wymuszony (sekcja 10) — dotyczy KAŻDEGO endpointu HTTPS, jaki powstanie.
// Kestrel słucha bezpośrednio na 80 (przekierowanie + captive portal) i 443 z
// certyfikatem PFX (Etap 7) — bez nginx/reverse proxy (sekcja 4). Dotyczy też
// Development: porty z launchSettings są ignorowane, dev działa tak samo jak sala.
// Brak pliku PFX = aplikacja nie startuje; to celowe (lepiej głośny błąd niż samo HTTP).
// Hasło certyfikatu WYŁĄCZNIE ze zmiennej środowiskowej Certyfikat__Haslo, nigdy w pliku.
builder.WebHost.ConfigureKestrel((context, kestrel) =>
{
    kestrel.ConfigureHttpsDefaults(https => https.SslProtocols = SslProtocols.Tls13);

    var sciezkaPfx = context.Configuration["Certyfikat:Sciezka"] ?? @"C:\certs\glosowanie.fans.org.pl.pfx";
    var hasloPfx = context.Configuration["Certyfikat:Haslo"];

    kestrel.ListenAnyIP(80);
    kestrel.ListenAnyIP(443, l => l.UseHttps(sciezkaPfx, hasloPfx));
});

builder.Services.AddRazorPages(options =>
{
    // Cały folder /Admin (i /Print/Tokens, które generuje surowe tokeny) wymaga
    // zalogowania administratora. Login sam musi być wyjątkiem, inaczej nie dałoby
    // się na niego wejść.
    options.Conventions.AuthorizeFolder("/Admin", "Admin");
    options.Conventions.AllowAnonymousToPage("/Admin/Login");
    options.Conventions.AuthorizePage("/Print/Tokens", "Admin");
    options.Conventions.AuthorizePage("/Print/ElectionProtocol", "Admin");
});

// Cookie auth, claim = token_id (CLAUDE.md sekcja 4). Brak ról ani innych claimów —
// sama obecność ważnego ciasteczka mówi tylko "ten token się zalogował", nic więcej.
// Osobny schemat "Admin" dla panelu — jedno wspólne hasło operatora, niezależne od
// logowania tokenem (AdminAuthService), żeby żaden token wyborcy nie dawał dostępu
// administracyjnego i odwrotnie.
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, options =>
    {
        options.LoginPath = "/Index";
        options.Cookie.Name = "Glosowania.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        // W dev (HTTP na localhost) SameAsRequest, żeby dało się testować bez certyfikatu.
        // Docelowo serwer działa wyłącznie po TLS (sekcja 10), więc na sali to zawsze Always.
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        options.ExpireTimeSpan = TimeSpan.FromHours(12);
        options.SlidingExpiration = true;
    })
    .AddCookie(AdminAuthService.SchemeName, options =>
    {
        options.LoginPath = "/Admin/Login";
        options.Cookie.Name = "Glosowania.Admin";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        options.ExpireTimeSpan = TimeSpan.FromHours(12);
        options.SlidingExpiration = true;
    });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy("Admin", policy => policy
        .AddAuthenticationSchemes(AdminAuthService.SchemeName)
        .RequireAuthenticatedUser());
});

builder.Services.AddSingleton(new ServerSecretStore(builder.Environment.ContentRootPath));
builder.Services.AddSingleton(new AdminAuthService(builder.Environment.ContentRootPath));
builder.Services.AddSingleton<TokenService>();
builder.Services.AddSingleton<LoginRateLimiter>();
builder.Services.AddSingleton<AuditLog>();
builder.Services.AddSingleton<VotingService>();
builder.Services.AddSingleton<BallotService>();
builder.Services.AddSingleton<ResultsService>();
builder.Services.AddSingleton<SettingsService>();
builder.Services.AddSingleton<JednorazoweFormularze>();
builder.Services.AddHostedService<BackupService>();

// Klucze Data Protection MUSZĄ przetrwać restart serwera. Domyślnie ASP.NET Core
// trzyma je w pamięci/profilu użytkownika i potrafi je zregenerować przy starcie —
// przy realnym zjeździe oznaczałoby to wylogowanie wszystkich 30 osób w środku
// sesji głosowań, gdyby serwer (laptop) się zrestartował. Katalog "keys" leży
// obok bazy i trafia do kopii zapasowych razem z nią.
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(builder.Environment.ContentRootPath, "keys")))
    .SetApplicationName("Glosowania");

builder.Services.AddSingleton<Db>();

// Budżet transferu z sekcji 3 (np. htmx.min.js "14 kB") zakłada kompresję w locie —
// surowy plik ma ~51 kB. Wbudowane w ASP.NET Core, nie nowy pakiet NuGet. Kompresja przez
// HTTPS jest znanym wektorem (BREACH) przy AKTYWNYM atakującym wstrzykującym mnóstwo
// spreparowanych żądań, żeby wnioskować z rozmiaru odpowiedzi — model zagrożenia tego
// systemu (sekcja 10) to pasywne podsłuchanie WiFi, nie taki aktywny oracle, więc uznajemy
// to ryzyko za akceptowalne przy tej skali (30 osób, zamknięta sieć).
builder.Services.AddResponseCompression(options => options.EnableForHttps = true);

var app = builder.Build();

app.UseResponseCompression();

// CELOWO BRAK UseHttpLogging / W3CLogger / Serilog z request-loggingiem (niezmiennik I5).
// Endpoint oddania głosu nie może zostawiać śladu IP ani User-Agent w żadnym logu —
// przy 30 osobach uprawnionych to wystarczyłoby do odtworzenia "kto na kogo głosował".
// Nie dodawaj tu middleware'u logującego żądania, nawet do debugowania — patrz CLAUDE.md sekcja 1 i 4.

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
    app.UseHsts();
}

// Captive portal (Etap 7, sekcja 7 roadmapy): telefony/laptopy zaraz po podłączeniu do
// WiFi odpytują te konkretne adresy PO ZWYKŁYM HTTP, żeby sprawdzić "czy to sieć z
// dodatkowym logowaniem". Musi to zadziałać PRZED UseHttpsRedirection — inaczej system
// dostanie przekierowanie zamiast oczekiwanej odpowiedzi, uzna sieć za captive portal
// i pokaże "Zaloguj się do sieci" / ograniczy ruch w tle aplikacjom.
//
// Wymaga też: router (Cudy/OpenWrt) musi przekierowywać DNS domen captive.apple.com,
// connectivitycheck.gstatic.com, www.msftconnecttest.com, detectportal.firefox.com
// na adres tego serwera — to konfiguracja sieci (sekcja 12), nie kod.
app.Use(async (context, next) =>
{
    switch (context.Request.Path.Value)
    {
        case "/hotspot-detect.html":        // Apple, starszy format
        case "/library/test/success.html":  // Apple, nowszy format
            context.Response.ContentType = "text/html";
            await context.Response.WriteAsync("<HTML><HEAD><TITLE>Success</TITLE></HEAD><BODY>Success</BODY></HTML>");
            return;
        case "/generate_204":  // Android / ChromeOS
        case "/gen_204":
        case "/redirect":      // Firefox
            context.Response.StatusCode = StatusCodes.Status204NoContent;
            return;
        case "/connecttest.txt": // Windows NCSI
            await context.Response.WriteAsync("Microsoft Connect Test");
            return;
        default:
            await next(context);
            return;
    }
});

app.UseHttpsRedirection();

// Panel administratora i wydruki (surowe tokeny!) tylko z samego serwera. Operator
// pracuje na ekranie laptopa (sekcja 12), więc z WiFi nie ma po co tam wchodzić — a bez
// tej blokady każdy telefon w sali mógłby: (1) ustawić hasło administratora, jeśli
// serwer wystartował bez niego, (2) dziesięcioma złymi hasłami zablokować logowanie
// operatora (limit prób jest wspólny dla panelu), (3) zgadywać hasło.
// "Ten komputer" = adres pętli zwrotnej ALBO adres źródłowy równy adresowi serwera
// (przeglądarka na laptopie wchodząca na domenę certyfikatu łączy się z własnym adresem
// w sieci WiFi). Podrobienie takiego adresu z innego urządzenia nie zestawi połączenia
// TCP — odpowiedzi serwera nie wyszłyby z laptopa. Wyłączenie (np. drugi komputer
// komisji): "Admin:TylkoZTegoKomputera": false w appsettings.
var adminTylkoLokalnie = app.Configuration.GetValue("Admin:TylkoZTegoKomputera", true);
app.Use(async (context, next) =>
{
    var sciezka = context.Request.Path;
    var chroniona = sciezka.StartsWithSegments("/Admin") || sciezka.StartsWithSegments("/Print");
    if (adminTylkoLokalnie && chroniona && !ZTegoKomputera(context.Connection))
    {
        context.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }
    await next(context);
});

app.UseRouting();

app.UseAuthentication();
app.UseAuthorization();

app.MapStaticAssets();
app.MapRazorPages()
   .WithStaticAssets();

// Licznik frekwencji na żywo (SSE, sekcja 4/9) — jednokierunkowy strumień, więc SSE
// wystarcza, SignalR byłby przerostem formy. Publiczny (bez [Authorize]): to jedyna
// informacja, którą wolno pokazywać W TRAKCIE głosowania (I6 — sam COUNT(*), nigdy
// wyniki) i tak widzi ją każdy w sali na rzutniku.
app.MapGet("/sse/frekwencja/{votingId}", async (string votingId, HttpContext context, Db db, CancellationToken anulowano) =>
{
    context.Response.Headers.ContentType = "text/event-stream";
    context.Response.Headers.CacheControl = "no-cache";

    while (!anulowano.IsCancellationRequested)
    {
        int liczba;
        using (var connection = db.OpenConnection())
        {
            liczba = connection.QuerySingle<int>(
                "SELECT COUNT(*) FROM token_usage WHERE voting_id = @votingId", new { votingId });
        }

        await context.Response.WriteAsync($"data: {liczba}\n\n", anulowano);
        await context.Response.Body.FlushAsync(anulowano);

        try
        {
            await Task.Delay(TimeSpan.FromSeconds(1), anulowano);
        }
        catch (OperationCanceledException)
        {
            break;
        }
    }
});

// Automatyczne odświeżanie telefonów po otwarciu/zamknięciu głosowania (SSE).
// Wysyła listę identyfikatorów otwartych głosowań — przy połączeniu i potem TYLKO przy
// zmianie; strona porównuje ją ze stanem z chwili załadowania (_Odswiezanie.cshtml).
// Strumień jest identyczny dla wszystkich (bez token_id), więc niczego nie zdradza
// o konkretnym głosującym. Co 15 s komentarz ": \n\n", żeby router/telefon nie uznał
// cichego połączenia za martwe. Po zerwaniu przeglądarka sama łączy się ponownie
// i od razu dostaje aktualny stan.
app.MapGet("/sse/glosowania", async (HttpContext context, VotingService votingService, CancellationToken anulowano) =>
{
    context.Response.Headers.ContentType = "text/event-stream";
    context.Response.Headers.CacheControl = "no-cache";

    string? wyslany = null;
    var sekundyCiszy = 0;
    try
    {
        while (!anulowano.IsCancellationRequested)
        {
            var stan = votingService.OtwarteGlosowaniaStan();
            if (stan != wyslany)
            {
                await context.Response.WriteAsync($"data: {stan}\n\n", anulowano);
                wyslany = stan;
                sekundyCiszy = 0;
            }
            else if (++sekundyCiszy >= 15)
            {
                await context.Response.WriteAsync(": \n\n", anulowano);
                sekundyCiszy = 0;
            }
            await context.Response.Body.FlushAsync(anulowano);
            await Task.Delay(TimeSpan.FromSeconds(1), anulowano);
        }
    }
    catch (OperationCanceledException)
    {
        // Telefon zamknął stronę albo zasnął — normalne zakończenie strumienia.
    }
}).RequireAuthorization();

// Migracje uruchamiamy raz przy starcie, na osobnym połączeniu, przed przyjęciem
// pierwszego żądania — offline'owy serwer na sali nie może czekać na leniwą inicjalizację.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<Db>();
    using var connection = db.OpenConnection();
    MigrationRunner.Run(connection);
}

app.Run();

static bool ZTegoKomputera(ConnectionInfo polaczenie)
{
    static IPAddress? Normalizuj(IPAddress? adres) =>
        adres is not null && adres.IsIPv4MappedToIPv6 ? adres.MapToIPv4() : adres;

    var zdalny = Normalizuj(polaczenie.RemoteIpAddress);
    if (zdalny is null)
        return false;
    return IPAddress.IsLoopback(zdalny) || zdalny.Equals(Normalizuj(polaczenie.LocalIpAddress));
}

// Umożliwia testom integracyjnym (WebApplicationFactory) odwołanie się do tej klasy.
public partial class Program;
