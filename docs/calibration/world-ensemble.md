# Vývoj států a kontrola více běhů

World 2000 vyhodnocuje nové vazby při uzávěrce měsíce. Investiční rozhodnutí, politická opatření a rozdělení výrobních kapacit vycházejí z dostupných údajů. Následující období už může zohlednit právě uzavřené výsledky. Starší uložené stavy bez přehledů je začnou vytvářet při další uzávěrce.

## Jak spolu souvisejí jednotlivé změny

- **Rezervy a kapitál.** Cílové krytí dovozu reaguje na kurzový režim, otevřenost ekonomiky, kolísání vývozu, politiku vlády a strukturu země. Obchodní bilance mění tempo doplňování. Nákup potřebuje devizové příjmy. Prodej nemůže přesáhnout stav rezerv. Členové společné měny nemají samostatný cíl krytí dovozu. Měsíční účet kontroluje vazbu mezi běžným účtem, úvěry, investicemi, portfoliem a intervencí.
- **Přímé investice.** Projekty soutěží o omezený rozpočet země původu. Pořadí ovlivňují ziskovost, růst, finanční tíseň, nákladový rozdíl, obchodní kontakty a dosavadní vazby. Sankce a válka mohou nabídku zablokovat. Příchozí platba se rozděluje podle poptávky, investic a ziskovosti odvětví. Přesun výroby je podmnožinou platby. Stejná hodnota se zaznamená v původním i cílovém odvětví. Technologie se vstřebává postupně podle vzdělání a dostupnosti vstupů. Odvětvové účty sledují investice od zavedení modelu. Počáteční zahraniční aktiva zůstávají v souhrnném finančním účtu.
- **Obyvatelstvo.** Po vyčerpání historické řady se pozvolna zvyšuje váha věkových skupin. Porodnost ovlivňuje věk potenciálních rodičů, vzdělání, příjmy a zatížení nájmem. Dostupnost péče, místní životní podmínky, epidemie a škody ovlivňují délku života a úmrtnost. Běžné přesuny a nucená migrace mají rozdílný věkový profil. Příchody a odchody se párují včetně kvalifikovaných pracovníků. Vzdělání se překrývá s věkem. Odchody a návraty ovlivňují lidský kapitál i růst produktivity.
- **Politika.** Dlouhodobý cíl trvá deset let. Kratší vládní program může během této doby měnit priority. První účinky přicházejí po 3 až 12 měsících, další postup závisí na správě země, financování a mandátu vlády. Dosažení cíle snižuje potřebné úsilí. Tři nejsilnější zahraniční vazby vycházejí z dodávek, investic, pomoci a obranných dohod. Vliv se mění postupně a ovlivňuje výběr investičních projektů a příjemců pomoci. Nepřátelé v aktivním konfliktu se vyloučí.
- **Rozhraní.** V Rozvoji se po první uzávěrce zpřístupní přehledy změn. Výroční zpráva je k dispozici až po uzavření všech dvanácti měsíců. HDP a toky se sčítají, zaměstnanost a nedostatek potravin se průměrují, zásoby a počet obyvatel platí ke konci roku. Meziroční růst vyžaduje dvě celé zprávy. Dřívější zpráva se zobrazí z uloženého stavu příslušného data.
- **Zásahy.** Historie sleduje řetězec příčin událostí do vybraného dne a revize ve stejné větvi. Ukáže nejvýše 50 navazujících událostí. Vedle toho uvádí poslední zveřejněný stav při zásahu, první další stav, odstup tří a šesti měsíců, výročí a poslední dostupnou hodnotu. Na celý vývoj působí i další vlivy. Přímou změnu popisuje původní účtenka. Veřejný přehled nepřenáší údaje o účtu hráče.

## Reprodukce

Z kořene repozitáře lze spustit tyto příkazy.

```sh
dotnet build src/WorldSim.Cli -c Release
python scripts/test-world-validation.py
python scripts/test-world-ensemble.py
python scripts/world-ensemble.py --years 5 --seeds 2000 42 2026 --out .local/ensemble
python scripts/world-validation.py --years 26 --out .local/history --baseline docs/calibration/world-results-2025.csv
```

Přepínač `--mode free` umožňuje samostatné porovnání bez historického režimu. Při zpracování uložených běhů lze místo `--seeds` předat `--reports` a alespoň dvě cesty k výstupům JSON z příkazu `audit-all`. Soubory musí pocházet ze stejné verze modelu. Skript kontroluje různá semena, stejný režim, délku, pokrytí zemí, skupiny, kalendář i výsledek kontrol v simulaci. [Postup v GitHub Actions](../../.github/workflows/world-validation.yml) opakuje tři běhy týdně a při ruční pětileté kontrole. Kontrola při pushi zachovává srovnání s výchozími mezemi.

## Interpretace souborů

- `peer-errors.csv` a `peer-range.csv` ukazují odchylku od [historických hodnot](world-tuning.md), počet porovnatelných zemí a rozsah mediánů mezi běhy. Každý stát patří do první odpovídající skupiny v pořadí ostrovní, surovinové, vyspělé, industrializující se, zemědělské a ostatní ekonomiky. Skupina vychází z výchozího profilu. Chybějící údaje do mediánu nevstupují. Ukazatel růstu vyjadřuje kumulativní změnu od roku 2000.
- `persistent-bias.csv` zaznamená odchylku mediánu přes 5 procentních bodů nebo 20 % stejným směrem ve všech bězích nejméně ve třech letech. V každém musí být k dispozici alespoň pět zemí. Výběr slouží ke kontrole parametrů. Skript nepřepisuje referenční hodnoty ani koeficienty simulace.
- `extremes.csv` řadí meziroční skoky podle násobku kontrolní hranice. U devizových rezerv zmírňuje vliv téměř nulového základu při řazení pomocí měsíčního dovozu. Uvádí i skutečnou změnu a souběžné jevy k prověření. U měnových přechodů se různé jednotky neporovnávají. Pokud není dost údajů, zůstane souvislost otevřená.
- `frequency.csv` a `frequency-range.csv` počítají kumulativní počet začátků událostí na 100 státoroků. Expozice je počet skutečně vyhodnocených měsíců zemí dělený dvanácti. Obnovení téhož konfliktu se do nových válek nezapočítává. Opakování ratingu D během dvanácti měsíců zůstává jedinou epizodou. Nové běhy počítají úspěšné převraty podle dne skutečného převzetí moci včetně výměny junty. Staré výstupy používaly příslušnost vyzyvatele. Pásma četnosti jsou pracovní meze pro kontrolu extrémů a vyžadují ověření proti srovnatelným historickým řadám. Do 500 státoroků skript upozorní na malý vzorek.

## Pětiletá kontrola po zavedení modelu

Tři historické běhy se semeny 42, 2000 a 2026 sledují stejné výchozí země v letech 2000–2004. Opakování semene 42 dalo shodný soubor JSON. Všechny tři běhy splnily bilanční kontroly. V každém z nich se opakují následující odchylky podle skupiny. Jde o medián podepsaných odchylek za roky splňující podmínku pro kontrolu.

| Skupina | Ukazatel | Odchylka | Období |
| --- | --- | ---: | --- |
| Zemědělské | Rezervy | −41,35 % | 2002–2004 |
| Industrializující se | Veřejný dluh vůči HDP | −9,48 p. b. | 2001–2004 |
| Ostrovní | Veřejný dluh vůči HDP | −7,98 p. b. | 2001–2004 |
| Ostrovní | Vývoz | −25,95 % | 2001–2004 |
| Ostatní | Veřejný dluh vůči HDP | −10,09 p. b. | 2001–2004 |
| Surovinové | Rezervy | +55,43 % | 2001–2003 |

Na shodu dluhu má vliv i rozdíl mezi historickým dluhem všech veřejných institucí a herním dluhem státního rozpočtu. U rezerv se po úpravě cílového krytí dovozu snížil medián absolutní odchylky za rok 2004 se semenem 2000 z 55,23 % na 51,61 %. Rozptyl mezi zeměmi zůstává velký.

Při dlouhodobé kontrole se projevil nízký růst výroby elektřiny u vývozců surovin. Proto dodatečná spotřeba průmyslu a chlazení po pátém roce postupně zpomaluje podle zajištěných investic. Rostoucí odběr musí dál pokrýt domácí výroba a dovoz. Parametr neupravuje první pětileté období.

## Kontrola období 2000–2025

Historický běh se semenem 2000 uzavřel 312 měsíců bez porušení bilančních kontrol. Prošel srovnáním s mezemi ve `world-results-2025.csv` i s kontrolou jednotlivých zemí pro rok 2004. V roce 2017 zůstává malá rezerva u kumulativního růstu reálného HDP. Medián absolutní odchylky činil 35,51 procentního bodu při limitu 35,70. U výroby elektřiny v roce 2022 činila odchylka 25,69 % při limitu 27,74 %.

V roce 2025 činil medián absolutní odchylky počtu obyvatel 5,67 % u 193 zemí. U devizových rezerv to bylo 68,30 % u 128 zemí a u kumulativního růstu HDP 54,38 procentního bodu u 179 zemí. Tyto ukazatele vyžadují další kalibraci. Výsledky nelze bez dalších běhů vztáhnout na volný režim nebo na celé století.
