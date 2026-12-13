# Uživatelské účty a správa hry

Hru lze sledovat anonymně. Přihlášený hráč vidí svůj zůstatek v tlačítku u herních hodin. První přihlášení nebo návštěva pod platnou relací připíše **100 kreditů za kalendářní den v pásmu Europe/Prague**. Zůstatek se sčítá napříč dny a světy. Dny bez přihlášené návštěvy se zpětně nepřipisují.

Administrátor může měnit rychlost, pozastavit nebo obnovit běh, posunout datum ručně a používat stávající ruční příkazy simulace. Účty a příděly se ukládají do samostatných tabulek ve stejné databázi SQLite jako svět. Přihlášení hráči mohou ve World 2000 [měnit statistiky za kredity](INTERVENTIONS.md).

## Přehled účtů a útrat

Administrátor otevře **Účet → Správa účtů**. Podle jména, poskytovatele přihlášení nebo interního ID může vyhledat uživatele a zkontrolovat zůstatek, celkovou útratu, počet plateb a poslední přihlášení. Seznam se stránkuje po 50 účtech.

**Historie útrat** u vybraného účtu ukazuje celkem připsané kredity a potvrzené platby ze všech světů od nejnovějších po 20. U každé platby je uvedena cena, pražský čas a cíl zásahu. Po rozbalení se zobrazí svět, datum v simulaci a hodnoty ukazatelů před změnou a po ní. Náhledy ani zamítnuté platby se nezapočítají. Prohlížení historie nemění zůstatek sledovaného účtu.

## Zapnutí přihlášení

U alespoň jednoho poskytovatele zaregistruj webovou OAuth aplikaci. Jako návratovou adresu použij úplný veřejný HTTPS původ hry a příslušnou cestu v tabulce.

| Poskytovatel | Cesta pro návrat | Nastavení aplikace |
|---|---|---|
| Google | `/signin-google` | [Google OAuth pro ASP.NET Core](https://learn.microsoft.com/aspnet/core/security/authentication/social/google-logins) |
| Facebook | `/signin-facebook` | [Facebook Login pro ASP.NET Core](https://learn.microsoft.com/aspnet/core/security/authentication/social/facebook-logins) |
| Microsoft | `/signin-microsoft` | [Registrace aplikace v Microsoft Entra](https://learn.microsoft.com/aspnet/core/security/authentication/social/microsoft-logins) |
| GitHub | `/signin-github` | [Registrace OAuth aplikace na GitHubu](https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/creating-an-oauth-app) |

Předej konfiguraci serveru přes proměnné prostředí nebo správce tajných údajů. Například pro Google nastav `Accounts__Providers__Google__ClientId` a `Accounts__Providers__Google__ClientSecret`. Další poskytovatele zapne stejná dvojice s názvem `Facebook`, `Microsoft` nebo `GitHub`. Hra nabídne jen nakonfigurované poskytovatele.

Při místním vývoji povolí `ASPNETCORE_ENVIRONMENT=Development` přihlášení i přes HTTP na loopbacku. Registrovaný poskytovatel musí tuto návratovou adresu podporovat.

`AllowedHosts` nastav na veřejný název hostitele. Za HTTPS reverzní proxy nastav `ReverseProxy__KnownProxy` na IP adresu bezprostřední proxy. Proxy předává původní hlavičku `Host`, `X-Forwarded-Proto` a `X-Forwarded-For`. Prohlížeč, API i návratové adresy používají stejný HTTPS původ. Klíče pro ochranu relací ulož do trvalého neveřejného adresáře `Accounts__KeyDirectory`. Výchozí umístění přidá k cestě databáze příponu `.keys`. [Nastavení důvěryhodné proxy](https://learn.microsoft.com/aspnet/core/host-and-deploy/proxy-load-balancer)

## První přihlášení správce

1. Přihlas se u zvoleného poskytovatele a otevři panel účtu.
2. Do konfigurace serveru ulož název poskytovatele jako `Accounts__Administrator__Provider`. Hodnotu **Provider account ID** ulož jako `Accounts__Administrator__Subject`.
3. Restartuj server. Ovládání herních hodin a **Manage accounts** se zobrazí u této identity.

Identita účtu je dvojice poskytovatele a jeho identifikátoru. Při přihlášení přes různé poskytovatele vznikají samostatné účty. Testovací poskytovatel pro automatické testy přijímá jen lokální adresu a registruje se výhradně v prostředí Development.
