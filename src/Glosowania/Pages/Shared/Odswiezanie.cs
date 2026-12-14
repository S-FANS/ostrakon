namespace Glosowania.Pages.Shared;

// Model fragmentu _Odswiezanie.cshtml (automatyczne odświeżanie po otwarciu/zamknięciu głosowania).
//   Stan     — wynik VotingService.OtwarteGlosowaniaStan() z chwili renderowania strony
//   Tryb     — co zrobić, gdy stan się zmieni:
//                Lista: przejdź na /Vote (lista albo od razu nowa karta) — nic tu nie przepada
//                Karta: NIE przeładowuj (skasowałoby zaznaczenia); jeśli TO głosowanie
//                       zniknęło z otwartych, pokaż komunikat
//                Kod:   NIE przeładowuj (kod potwierdzenia pokazujemy tylko raz);
//                       pokaż komunikat, że jest nowe głosowanie
//   VotingId — dla trybu Karta: głosowanie na ekranie
public enum TrybOdswiezania { Lista, Karta, Kod }

public sealed record Odswiezanie(string Stan, TrybOdswiezania Tryb, string? VotingId = null);
