# Katar a vývozci ropy a plynu ve World 2000

Scénář začíná v lednu 2000. Katar, SAE, Bahrajn, Omán, Kuvajt a Saúdská Arábie sdílejí mechanismus dovozu a zásob, náboru zahraničních pracovníků a zásobování vodou. Brunej a Norsko jsou srovnávací země s vlastními profily těžby a fondů. Parametry v [ExporterProfile](../../src/WorldSim.Core/ExporterProfile.cs) jsou herní odhady. Historické koncové hodnoty slouží ke kalibraci. Simulace je nepoužívá jako povinný výsledek.

## Co ovlivňuje měsíční uzávěrku

| Oblast | Mechanika a meze interpretace |
|---|---|
| Jídlo | [Výchozí bilance](../../data/catalogs/food-supply-2000.json) pro Katar znamená 12 % vlastní produkce a 88 % dovozu. Místní úroda se rozdělí podle regionálního zaměření a osídlení při zachování národního součtu. Všechny toky mají jedinou jednotku jídla. Poptávka sleduje počet přítomných lidí. |
| Doprava | U odvozených dovozních linek se k výchozímu objemu přidává 95 % kapacitní rezervy plus místní odchylka závislosti na dovozu. Dostupná část reaguje na růst spotřeby a pokles zásob. U námořních tras se počítá nakládka a vykládka. Nabídka, obchodní omezení, přístavy a kupní síla domácností stále mohou dodávku omezit. Seznam dodavatelů a měsíční propustnost jsou přibližné. |
| Zásoby | Cílová zásoba činí 1,5 až 2,5 měsíce podle země, sezónní potřeba může být vyšší. Po krácení dodávek lze využít volnou vnitrostátní silniční kapacitu a zásoby z minulého měsíce. Odesílateli zůstávají alespoň tři týdny po vlastní spotřebě. Pořadí nákupů upřednostňuje spotřebu před doplňováním skladů. |
| Plyn a LNG | Čtyři etapy po deseti plně zaplacených měsících. Částečné platby posouvají dokončení. Výstavba soutěží o prostředky s elektrárnami a sítí. Přírůstek dostupný od dalšího měsíce závisí na kapacitě, zásobách a existenci vývozního terminálu. Produkce, zkapalnění a skutečně odeslané množství se vykazují odděleně. |
| Ropa a HDP | Počáteční tempo změny kapacity klesá v šestém roce k nule. Zralá pole v Ománu, Bahrajnu a Norsku už zahrnují pokles, další tlak z vyčerpání nastává při zásobě pod 12 měsíců. Poměr fyzické produkce k výchozím objemům mění produkční potenciál. Odvětví rozdělují existující přidanou hodnotu. Prodej surovin se k HDP znovu nepřičítá. |
| Státní příjmy | Podíl státu z hodnoty primární produkce používá tržní ceny. U státních producentů se odděluje nárok na produkci a inkaso ze zisku. Příjem se účtuje z 65 % jako těžební odvody a z 35 % jako dividendy, zbytkové odvody z práce mají strop 17 % mezd. Skutečné podmínky smluv se liší. |
| Pracovní trh | [Pracovní migrace](pracovni-mobilita.md) zohledňuje zakázky, bydlení a povolení. Převody domů závisejí na mzdách, dostupnosti a úhradě. Počet zahraničních rezidentů přibližují komunity migrantů. Zbytek populace zastupuje občany, což nezachytí naturalizaci ani původ dětí. Veřejná a soukromá místa i mzdové indexy se vyrovnají na celkovou zaměstnanost a mzdy. |
| Regiony a voda | Dauhá má finanční zaměření, Al Chúr a Al Wakra zastupují průmyslová centra Rás Laffán a Mesaieed. Kapacita odsolování pokrývá na začátku 21 až 44 % regionální potřeby včetně dodávek sítí. Přidává odběr elektřiny a při výpadcích klesá ochrana podzemních zásob. Výstavba vyžaduje pobřeží a místní výdaje. |
| Fondy | Likvidní rezerva je součástí státní hotovosti. Nákup zahraničních aktiv odčerpá 60 % nově kryté úspory. Aktiva v USD se úročí podle dolarové sazby. Při deficitu lze prodat nejvýše 2 % portfolia za měsíc. Prodej doplní hotovost pro další uzávěrku. Historické počáteční velikosti fondů nejsou doplněny. Katar začíná investovat od roku 2005. |
| Instituce | Vliv občanů závisí také na jejich nezaměstnanosti, veřejných pracovních místech a nedoplatcích státu. Životní podmínky všech rezidentů nadále působí na spokojenost a nepokoje. Politické bloky odlišují poradní radu, kuvajtské Národní shromáždění a vlády jednotlivých emirátů. Jde o výchozí uspořádání. |

## Zdroje a omezení

- [OWID Energy Data](https://github.com/owid/energy-data) pro roky 2000 a 2004, sloupce `gas_production`, `oil_production`, `electricity_generation` v TWh. Výchozí spotřeba a zásoby jsou v [energetickém katalogu](../../data/catalogs/energy-2000.json).
- Světová banka uvádí pro Katar v roce 2000 [ropnou rentu](https://data.worldbank.org/indicator/NY.GDP.PETR.RT.ZS?locations=QA) přibližně 40,8 % a [plynovou rentu](https://data.worldbank.org/indicator/NY.GDP.NGAS.RT.ZS?locations=QA) 5,8 % HDP. Renta měří hodnotu po odečtení nákladů těžby. Sama neurčuje daňovou sazbu ani příjmy rozpočtu.
- [ILO o pracovní migraci](https://www.ilo.org/regions-and-countries/arab-states/ilo-qatar/labour-migration-arab-states) popisuje roli zahraničních pracovníků. Podíly smluv, poměry mezd, veřejná místa a váhy politického vlivu jsou kalibrační předpoklady.
- [Qatar Investment Authority](https://www.qia.qa/en/About/Pages/default.aspx) uvádí založení v roce 2005. Podíly úspor, výnosový mechanismus a pravidla prodeje jsou herní parametry.

## Ověření od ledna 2000 do konce roku 2004

[Tabulka pro všech 198 zemí a území](katar-2004.csv) porovnává výchozí verzi `5191180` s novou simulací. Obě verze používají tři běhy `audit-all data/scenarios/00-world.json 1827 SEED` se semeny 2000, 2001 a 2002. Sloupce před a po jsou průměry těchto běhů. [Historické reference](rusko-2004.csv) mají stejnou definici jako v [předchozí kalibraci](rusko-2000.md). Prázdné pole znamená chybějící referenci.

HDP a populace jsou kumulativní procentní změny roku 2004 vůči roku 2000. Populace používá průměr počátečního a koncového stavu roku na srovnatelném území. Nezaměstnanost a nepokrytá část poptávky po jídle jsou v procentech za rok 2004. Zásoba se měří na konci roku v měsících spotřeby. Stabilita je herní index od 0 do 100. Šipka označuje změnu výsledku po úpravách.

| Země | HDP | HDP historicky | Populace po | Nezaměstnanost po | Chybějící jídlo | Zásoba po | Stabilita |
|---|---:|---:|---:|---:|---:|---:|---:|
| Katar | 15,28 → 33,72 | 37,70 | 19,54 | 1,70 | 13,33 → 0,00 | 2,56 | 37,80 → 57,64 |
| SAE | 26,06 → 29,19 | 23,82 | 26,07 | 1,59 | 12,00 → 0,00 | 2,43 | 44,57 → 66,66 |
| Bahrajn | 8,79 → 15,44 | 20,45 | 30,99 | 2,73 | 24,86 → 0,00 | 2,45 | 28,85 → 53,85 |
| Omán | 26,49 → 8,39 | 3,54 | 5,69 | 5,85 | 0,00 → 0,00 | 4,12 | 60,30 → 59,81 |
| Kuvajt | 26,44 → 21,64 | 33,52 | 10,36 | 1,06 | 2,09 → 0,00 | 2,52 | 62,00 → 66,68 |
| Saúdská Arábie | 13,10 → 19,73 | 17,75 | 21,21 | 7,28 | 3,45 → 0,00 | 4,58 | 47,96 → 55,07 |
| Brunej | 16,49 → 13,55 | 9,38 | 8,11 | 6,32 | 0,00 → 0,00 | 10,35 | 59,10 → 59,27 |
| Norsko | 4,52 → 5,45 | 9,33 | 2,26 | 4,86 | 0,00 → 0,00 | 9,04 | 73,06 → 73,44 |

Průměrná absolutní odchylka v procentních bodech zahrnuje jen země s dostupnou referencí. Kalibrace na stejném období měří shodu s historií, nikoli přesnost předpovědi.

| Skupina | HDP | Populace | Nezaměstnanost |
|---|---:|---:|---:|
| Šest států GCC | 11,83 → 5,52 | 0,59 → 0,59 | 1,33 → 1,19 |
| Osm vývozců | 10,37 → 5,14 | 0,44 → 0,45 | 1,17 → 1,02 |
| Celý svět | 11,04 → 10,86 | 0,39 → 0,40 | 1,76 → 1,75 |

### Kontrola energetiky

Změna ročních objemů v procentech mezi roky 2000 a 2004. Herní údaje pocházejí z úhrnu dvanácti měsíčních uzávěrek standardního scénáře, historické z řad OWID.

| Země | Plyn ve hře | Plyn historicky | Ropa ve hře | Ropa historicky | Elektřina ve hře | Elektřina historicky |
|---|---:|---:|---:|---:|---:|---:|
| Katar | 61,26 | 57,31 | 23,89 | 24,18 | 35,71 | 44,91 |
| SAE | 19,78 | 20,61 | 9,28 | 8,03 | 36,04 | 31,22 |
| Bahrajn | 2,21 | 1,04 | 3,07 | -1,19 | 17,47 | 16,52 |
| Omán | 81,51 | 80,77 | -17,53 | -18,28 | 26,30 | 26,23 |
| Kuvajt | 9,17 | 13,54 | 12,75 | 12,19 | 25,47 | 27,62 |
| Saúdská Arábie | 10,80 | 31,86 | 10,81 | 12,38 | 23,21 | 25,03 |
| Brunej | 4,87 | 8,27 | 7,03 | 8,84 | 24,41 | 28,35 |
| Norsko | 59,47 | 59,94 | -3,15 | -2,92 | -3,06 | -22,75 |

V Kataru klesl podíl odvodů ze mezd na příjmech rozpočtu za rok 2004 z 90,25 % na 25,75 %. Těžební odvody nyní tvoří 42,36 % a dividendy 22,81 % příjmů. Tento rozklad je modelový. Zahraniční investice katarského státního fondu se ověřují samostatným testem přechodu z roku 2004 do roku 2005.

### Co ještě zůstává nepřesné

- Ve všech třech bězích se v roce 2004 pokryla poptávka po jídle v celé šestici GCC. V Bahrajnu původně doprava do Muharraku vyžadovala překládku na loď. V civilní síti jsou nyní zohledněna již existující silniční spojení s Manámou. Výsledek stále závisí na dostupných dodavatelích a předpokládané kapacitě přístavů.
- Růst reálného HDP Kataru se mezi běhy pohybuje od 32,00 % do 34,98 %. Průměrná nezaměstnanost činí 1,70 % při historické referenci 0,87 %. Odchylka růstu HDP se zvětšila v Kuvajtu a SAE. Průměrná odchylka růstu populace všech zemí mírně stoupla z 0,395 na 0,396 procentního bodu.
- Další kontrolu vyžaduje pomalé rozšiřování těžby plynu v Saúdské Arábii, nízký růst výroby elektřiny v Kataru a malý pokles výroby elektřiny v Norsku. Výroba v jednotlivých letech závisí i na využití kapacity, počasí a vývoji cen.
