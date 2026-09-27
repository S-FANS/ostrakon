using Glosowania.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace Glosowania.Pages.Admin;

// Zabezpieczone konwencją AuthorizeFolder("/Admin", "Admin") w Program.cs.
public class SettingsModel(SettingsService settingsService) : PageModel
{
    [BindProperty] public string? Miasto { get; set; }
    [BindProperty] public string? Przewodniczacy { get; set; }
    [BindProperty] public List<string?> Czlonkowie { get; set; } = [];

    public bool Zapisano { get; private set; }

    public void OnGet()
    {
        var ustawienia = settingsService.Wczytaj();
        Miasto = ustawienia.Miasto;
        Przewodniczacy = ustawienia.Przewodniczacy;
        Czlonkowie = ustawienia.Czlonkowie.ToList();
    }

    public void OnPost()
    {
        settingsService.Zapisz(new EventSettings(Miasto, Przewodniczacy, Czlonkowie));
        Zapisano = true;
        while (Czlonkowie.Count < SettingsService.LiczbaCzlonkow)
            Czlonkowie.Add(null);
    }
}
