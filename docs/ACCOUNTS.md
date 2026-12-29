# Uživatelské účty a správa hry

Hru lze sledovat anonymně. Přihlášený hráč vidí svůj zůstatek v tlačítku u herních hodin. První přihlášení nebo návštěva pod platnou relací připíše **100 kreditů za kalendářní den v pásmu Europe/Prague**. Zůstatek se sčítá napříč dny a světy. Dny bez přihlášené návštěvy se zpětně nepřipisují.

Administrátor může měnit rychlost, pozastavit nebo obnovit běh a ručně posunout datum. Účty a příděly se ukládají do samostatných tabulek ve stejné databázi SQLite jako svět. Přihlášení hráči mohou ve World 2000 [měnit statistiky za kredity](INTERVENTIONS.md).

Bez aktivní kariéry a po uplynutí případné čekací lhůty má správce v pozastavené simulaci k dispozici ruční příkazy pro všechny země. Během kariéry může takto jednat pouze za vlastní zemi, pokud ji vede a může ve věci rozhodnout samostatně. Ministři podávají návrhy přes **Můj stát**. Během přípravy státu a čekání na další kariéru zůstávají ruční příkazy za země vypnuté. Správa času a účtů funguje dál.

V nabídce **Účet → Můj stát** může přihlášený hráč [založit stát, převzít vládu země nebo nastoupit na ministerstvo](PLAYER-STATES.md). Při zakládání státu zůstává částka v rezervaci až do vyhlášení nezávislosti. Při převzetí vlády je výchozí volbou zachování režimu. Případný příplatek za změnu se započítá do jediné platby při nástupu do úřadu. Jeden účet může mít současně jen jednu kariéru.

## Přehled účtů a útrat

Administrátor otevře **Účet → Správa účtů**. Podle jména, poskytovatele přihlášení nebo interního ID může vyhledat uživatele a zkontrolovat zůstatek, celkovou útratu, počet plateb a poslední přihlášení. Seznam se stránkuje po 50 účtech.

V **Kredity a útraty** může správce u kteréhokoli účtu včetně vlastního zadat nový disponibilní zůstatek od 0 do 999 999 999 999 celých kreditů a zvolit **Uložit zůstatek**. Zadává se výsledný počet volných kreditů. Rezervace na založení státu zůstane nedotčená. Pokud se zůstatek mezitím změnil, hra načte aktuální údaje a správce musí částku zadat znovu. Databáze uchová původní i nový zůstatek, čas a účet správce. Součet úprav se zobrazuje odděleně od denních přídělů a útrat.

**Historie útrat** u vybraného účtu ukazuje potvrzené platby ze všech světů od nejnovějších po 20. U každé platby je uvedena cena, pražský čas a cíl zásahu. Po rozbalení se zobrazí svět, datum v simulaci a hodnoty ukazatelů před změnou a po ní. Náhledy ani zamítnuté platby se nezapočítají. Prohlížení historie nemění zůstatek sledovaného účtu.

## Google pro místní hru

1. V [Google Auth Platform](https://console.cloud.google.com/auth/overview) vyber projekt. Při prvním nastavení vyplň název hry a kontaktní e-mail. Pro osobní účet zvol **External** a v **Audience → Test users** přidej svůj e-mail. [Nastavení souhlasu u Googlu](https://developers.google.com/workspace/guides/configure-oauth-consent)
2. V [Clients](https://console.cloud.google.com/auth/clients) zvol **Create client → Web application**. Do **Authorized redirect URIs** vlož přesně `http://127.0.0.1:5066/signin-google`. Stáhni JSON s údaji klienta mimo repozitář. [Registrace webového klienta](https://developers.google.com/identity/protocols/oauth2/web-server#creatingcred)
3. V PowerShellu v kořeni projektu spusť `./scripts/configure-google.ps1`. Ve Windows vyber stažený soubor. Cestu lze také předat parametrem `-ClientFile`. Skript ověří návratovou adresu a uloží ID a tajný klíč do [.NET User Secrets](https://learn.microsoft.com/aspnet/core/security/app-secrets) v uživatelském profilu. Toto vývojové úložiště není šifrované. Soubor ani klíč nesdílej.
4. Spusť znovu `./scripts/dev.ps1 -SkipRestore`, otevři [místní hru](http://127.0.0.1:5066/) a zvol **Přihlásit se → Pokračovat přes Google**. První přihlášení založí hráčský účet. [Oprávnění správce](#první-přihlášení-správce) se nastavuje zvlášť.

Pro jiný port uprav stejným způsobem adresu u Googlu, při importu použij například `-Origin http://127.0.0.1:5070` a při spuštění hry `-Port 5070`. V prohlížeči zachovej stejný název hostitele. Adresy s `localhost` a `127.0.0.1` se při přihlášení liší.

## Zapnutí přihlášení

U alespoň jednoho poskytovatele zaregistruj webovou OAuth aplikaci. Jako návratovou adresu použij úplný veřejný HTTPS původ hry a příslušnou cestu v tabulce.

| Poskytovatel | Cesta pro návrat | Nastavení aplikace |
|---|---|---|
| Google | `/signin-google` | [Google OAuth pro ASP.NET Core](https://learn.microsoft.com/aspnet/core/security/authentication/social/google-logins) |
| Facebook | `/signin-facebook` | [Facebook Login pro ASP.NET Core](https://learn.microsoft.com/aspnet/core/security/authentication/social/facebook-logins) |
| Microsoft | `/signin-microsoft` | [Registrace aplikace v Microsoft Entra](https://learn.microsoft.com/aspnet/core/security/authentication/social/microsoft-logins) |
| GitHub | `/signin-github` | [Registrace OAuth aplikace na GitHubu](https://docs.github.com/en/apps/oauth-apps/building-oauth-apps/creating-an-oauth-app) |

Předej konfiguraci serveru přes proměnné prostředí nebo správce tajných údajů. Například pro Google nastav `Accounts__Providers__Google__ClientId` a `Accounts__Providers__Google__ClientSecret`. Další poskytovatele zapne stejná dvojice s názvem `Facebook`, `Microsoft` nebo `GitHub`. Hra nabídne jen nakonfigurované poskytovatele.

Při místním vývoji povolí `ASPNETCORE_ENVIRONMENT=Development` přihlášení i přes HTTP na loopbacku. Skript `scripts/dev.ps1` tento režim nastaví pro server, pokud prostředí neurčuje `DOTNET_ENVIRONMENT` nebo `ASPNETCORE_ENVIRONMENT`. Registrovaný poskytovatel musí tuto návratovou adresu podporovat.

`AllowedHosts` nastav na veřejný název hostitele. Za HTTPS reverzní proxy nastav `ReverseProxy__KnownProxy` na IP adresu bezprostřední proxy. Proxy předává původní hlavičku `Host`, `X-Forwarded-Proto` a `X-Forwarded-For`. Prohlížeč, API i návratové adresy používají stejný HTTPS původ. Klíče pro ochranu relací ulož do trvalého neveřejného adresáře `Accounts__KeyDirectory`. Výchozí umístění přidá k cestě databáze příponu `.keys`. [Nastavení důvěryhodné proxy](https://learn.microsoft.com/aspnet/core/host-and-deploy/proxy-load-balancer)

## První přihlášení správce

1. Přihlas se u zvoleného poskytovatele a otevři panel účtu.
2. Do konfigurace serveru ulož název poskytovatele jako `Accounts__Administrator__Provider`. Hodnotu **Provider account ID** ulož jako `Accounts__Administrator__Subject`.
3. Restartuj server. Ovládání herních hodin a **Manage accounts** se zobrazí u této identity.

Identita účtu je dvojice poskytovatele a jeho identifikátoru. Při přihlášení přes různé poskytovatele vznikají samostatné účty. Testovací poskytovatel pro automatické testy přijímá jen lokální adresu a registruje se výhradně v prostředí Development.
