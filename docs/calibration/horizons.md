# Svět 2000 · kontrola po 25, 50 a 100 letech

Ke konci let 2024, 2049 a 2099 je uzavřeno 300, 600 a 1 200 měsíců. Datum uloženého světa je vždy 1. ledna následujícího roku. Simulace běží bez zásahů hráčů, v historickém režimu. Čísla za horizontem známých dat slouží k diagnostice modelu. Hra je nezobrazuje jako budoucí výsledky.

## Jak kontrolu zopakovat

Z kořene repozitáře po instalaci SDK podle `global.json` a Pythonu 3.10 nebo novějšího spusťte následující příkazy. Každý experiment potřebuje nový název pro databáze.

```bash
dotnet build src/WorldSim.Cli -c Release
cli=src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll
world=data/scenarios/00-world.json
out=$(mktemp -d)
dotnet "$cli" horizon "$world" 100 42 - > "$out/engine.jsonl"
dotnet "$cli" horizon "$world" 100 42 "$out/sample" --sample > "$out/archive.jsonl"
python3 scripts/horizon.py "$out/archive.jsonl" --repeat "$out/engine.jsonl" \
  --storage-prefix "$out/sample" --through 2099 --out "$out/report"
python3 scripts/test-horizon.py
```

- `-` spouští denní kroky bez zápisu do databáze. Samotná cesta k novému souboru zapne skutečné ukládání po celou dobu běhu. Je potřeba počítat s desítkami GB.
- `--sample` provede dvanáct měsíčních příkazů přes WorldRunner a SQLite v prvním, 25., 50., 100. a posledním roce. Mezi vzorky se počítá každý den přímo v enginu. Každý vzorek má vlastní soubor s počáteční a konečnou lednovou zálohou. Počáteční ekonomické váhy zůstávají zachované.
- `--repeat` vyžaduje stejnou posloupnost roků, seed, součty, seznamy i jednotlivé exportované hodnoty zemí. Vynechává blok měření času, paměti a úložiště. Srovnání nezaručuje binární totožnost interního stavu. Více souborů jako poziční argumenty umožňuje vyhodnotit různé varianty nebo seedy vedle sebe.
- Pro pokračování ze samostatného vzorku použijte `dotnet "$cli" horizon "$world" 100 42 - --from "$out/sample.25.db"`. Načte se poslední kompatibilní lednová záloha jen pro čtení. Číslo 100 udává celkový horizont od roku 2000. Seed pro pokračování je nutné zadat. Výstup obsahuje jen navazující roky, pro celý panel připojte před ně prvních 25 řádků původního běhu. Změny před uloženým datem vždy přepočítejte od počátku.
- [Nezávislá účetní kontrola](world-planning.md) zahrnuje i referenční panel, fyzické bilance a měsíční změny obyvatel. Pro celé století se spouští přes `python3 scripts/world-validation.py --years 100 --seed 2000 --out "$out/validation"`.

## Význam souborů

**annual.csv a checkpoints.csv** obsahují roční a vybrané souhrny. Země mají v mediánu a 95. percentilu stejnou váhu. Sloupec realOutputUsdMillions je součet reálné produkce v posledním uzavřeném měsíci v milionech USD. Násobky dluhu, úspor a hotovosti vycházejí z nominálního produktu za dvanáct měsíců ve stejné účetní měně. Úspory domácností zahrnují zůstatky všech pěti příjmových skupin. Nezahrnují ocenění bydlení. Veřejný stabilizační fond je součástí státních aktiv, nepřičítá se k hotovosti podruhé.

Počítáme zahájení ozbrojených epizod podle událostí `war_opened`, obnovení podle `war_renewed` a vítězství vyzyvatele z armády nebo bezpečnostních služeb v mocenském střetu. Poslední ukazatel je úzká definice převzetí moci. Územní změny sledujeme podle nových států a federací v ústavním registru a kódů, které z přehledu zmizely. Samotná okupace regionu neznamená vznik nového státu. Kumulativní četnosti na 100 zeměroků zohledňují počet měsíců s publikovaným pozorováním.

**countries.csv** zahrnuje každou zemi včetně nových správ. Sloupec months rozlišuje celé a neúplné roky. Změna populace po odečtení narozených, zemřelých a čisté migrace může obsahovat přesun území a další ztráty. Účetní kontrola celosvětové populace pracuje zvlášť s bojovými úmrtími. Znalosti průmyslu a služeb jsou indexy, research je podíl výzkumu a milestones je počet dosažených milníků.

Diagnostické meze pro ruční prověření jsou meziroční pohyb populace přes 5 %, nevysvětlený rozdíl přes větší z 10 obyvatel a 0,1 % předchozí populace, změna měsíční reálné produkce meziročně přes 50 %, veřejný dluh přes 200 %, hotovost přes 100 %, soukromý dluh přes 150 % a úspory přes 400 % HDP. Po roce 2026 sledujeme i stagnaci obou indexů, pokles a skoky znalostí nad 15 % ročně. Prahy nemění stav hry.

**db.csv** měří stránky SQLite, živý stav, délku poslední zálohy, čtení zálohy a součet velikostí databáze, WAL a sdílené paměti před uzavřením. Odhad celé historie započítává počáteční zálohu a živý stav jednou a mezi změřenými přírůstky roční historie lineárně interpoluje. Nezohledňuje budoucí růst hloubky indexů, alternativní větve, omezenou retenci ani zásahy hráčů. Čas přímého kroku zahrnuje sběr událostí, čas příkazu s databází zahrnuje zápis a nezahrnuje následné čtení žurnálu. Měření pod souběžnou zátěží slouží k orientaci.

## Kontroly za běhu

WorldHealth před potvrzením měsíce hlídá konečné hodnoty, znaménka, intervaly podílů, kladné kurzy a ceny, saldo migrace a fyzické bilance paliv a elektřiny. Narušení účetní podmínky vrátí diagnostiku s datem a dotčenou oblastí. Při automatickém postupu se uchová poslední potvrzený stav a zastaví se opakování chybného kroku. Běžné uživatelské oprávnění k pozastavení hry se tím nemění.

## Výsledky kontroly

Výchozí model s nastavením náhody 2000 prošel 1 200 měsíčními uzávěrkami bez účetní chyby. Počet obyvatel 1. ledna 2100 byl 9 743 676 716 a medián dluhu 144,48 % HDP. V [historickém srovnání](world-reference.csv) se pro rok 2025 podařilo porovnat populaci 193 správ. Medián absolutní relativní odchylky činil 5,86 %. Podle stejné metodiky vyšel medián odchylky produktivity na 20,39 % u 165 správ. Účetní správnost sama o sobě nezaručuje věrohodný ekonomický vývoj.

Pro kontrolu reprodukovatelnosti se použilo jiné nastavení náhody, 42. Stejná výchozí verze enginu dokončila přímý běh a běh s databázovými vzorky. V obou případech se shodlo všech 100 ročních souhrnů včetně 20 279 řádků pro jednotlivé země. Výstupní časy a paměť se při porovnání ignorovaly.

### Úložiště a odezva

| Uzavřený rok | Počet událostí | SQLite po ukončení (MB) | S WAL během běhu (MB) | Měsíční příkaz (s) | Čtení zálohy (s) | Odhad celé historie (GB) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 2000 | 205 318 | 322,2 | 399,7 | 2,13 | 1,79 | 0,32 |
| 2024 | 192 620 | 354,7 | 443,0 | 2,79 | 3,63 | 6,71 |
| 2049 | 187 670 | 345,7 | 432,9 | 2,73 | 1,59 | 13,12 |
| 2099 | 191 124 | 358,4 | 449,2 | 2,93 | 4,00 | 25,90 |

Jednotky jsou desetinné. Na stroji se čtyřmi sdílenými procesorovými jádry současně běžely další simulace a testy prohlížeče. Vzorky zachycují náklady na zápis a čtení v jednotlivých etapách hry. Latenci dotazů nad průběžně rostoucí databází by bylo potřeba změřit zvlášť. Ve vzorku z roku 2024 zabraly události a jejich indexy přibližně 224 MB. Samotná poslední roční záloha měla 31,6 MB.

### Nastavení ekonomiky

Všech pět pokusů s úpravami navazuje na stejnou uzávěrku 1. ledna 2025 z kontrolního běhu s nastavením náhody 42. Po změně ekonomického rozhodování se mohou rozcházet i politické a územní události. Srovnání popisuje citlivost tohoto konkrétního světa. Přesné efekty jednotlivých změn napříč různými průběhy by bylo nutné ověřit na více seedech.

- V původním výpočtu se po 360 měsících zastavil referenční dolarový cenový index. Nově pokračuje dvouprocentním tempem a počáteční rozdíl místní inflace proti němu postupně vyprchává. Jde o výpočetní základ, skutečné ceny se mění i s nabídkou, poptávkou, měnou a výpadky.
- Použitelná část přebytku v pokladně může financovat služby a dávky. Výpočet chrání stabilizační fond a tříměsíční příjmy. Omezuje ho dluh, finanční tíseň, pětileté uvolňování přebytku a mez 12 % měsíčního produktu.
- Přizpůsobení nákupů začíná u každé příjmové skupiny zvlášť po překročení dvanáctiměsíční rezervy. Při vysokém stresu tento impuls mizí. Domácnost zaplatí výhradně za dodané zboží a služby.
- Když mzdy převýší vytvořenou soukromou přidanou hodnotu a domácnosti drží vysoké zůstatky, firmy zohlední krytí mezd z tržeb. Mechanismus se zavádí postupně a při stejné zaměstnanosti dovoluje snižovat stávající objem mezd o 1,5 % měsíčně. Samostatné vlivy zaměstnanosti a sektorového složení zůstávají aktivní.
- Při nedostatku dodávek může být pro investice vyčleněna část průmyslových výrobků i služeb. Vychází z místního podílu investic, nejvýše 35 % kapacity, a výše financovaných objednávek. Nulová objednávka nerezervuje kapacitu. Objednávky domácností, mzdové přizpůsobení a financované rezervace se zavádějí lineárně během 12 let od 25. výročí začátku scénáře.
- Pokus o omezení promítání produktivity do cen zhoršoval reálnou produkci. Ve výsledné variantě zůstává původní vztah mezi technologickou účinností a jednotkovými náklady.

Doby přechodu, podíly a prahy jsou parametry kalibrace. Změny nepřepisují stavy účtů podle cílové hodnoty HDP.

### Vybraná varianta

[Souhrnné hodnoty obou běhů](horizon-checkpoints.csv) uvádějí podíly jako desetinná čísla. Pro kontrolu koncového roku používáme nominální poměry a produkci ve stálých cenách z prosincové uzávěrky.

| Délka | Obyvatelstvo po úpravě | Dluh před → po (% HDP) | Úspory před → po (násobek HDP) | Změna světové produkce vůči původní verzi |
| --- | ---: | ---: | ---: | ---: |
| 25 let | 8 236 163 350 | 47,7 → 47,7 | 3,20 → 3,20 | 0 % |
| 50 let | 9 499 958 634 | 76,5 → 58,4 | 13,28 → 3,45 | +10,9 % |
| 100 let | 9 946 266 928 | 149,4 → 90,4 | 78,00 → 6,80 | −14,0 % |

Počátečních 25 let mají pokusy společných z konstrukce experimentu. Vybraná varianta zakončila století s nejvyšším reálným výstupem z upravených modelů. Při srovnání s výchozí verzí klesl počet správ s dluhem nad 200 % HDP z 86 na 33 a počet správ s úsporami přes čtyřnásobek produktu ze 199 na 140. Z 20 406 ročních pozorování upravené verze je 17 neúplných z důvodu vzniku nových správ. Bylo zaznamenáno 45 pohybů populace přes 5 % a 19 větších rozdílů demografické bilance podle územní působnosti.

### Co zůstává otevřené

- Nejvyšší prosincová reálná produkce nastala v roce 2036. Na konci století byla o 23,9 % nižší než v tomto maximu. Přitom mediány technologických indexů mezi koncem let 2024 a 2099 vzrostly z 1,48 na 4,03 v průmyslu a z 1,62 na 7,03 ve službách. Medián milníků stoupl ze tří na šest. Po roce 2026 se neobjevila současná roční stagnace obou znalostních indexů ani přírůstek přes 15 %. Další kontrolu vyžaduje převod znalostí do reálné výroby.
- Ve správě PSX činily úspory na konci období 468 ročních produktů, ve Vanuatu byl dluh 1 120 % HDP a v Burundi dosáhla veřejná hotovost 22,86násobku produktu. Tyto poměry mohou růst i při rozpadu jmenovatele. Vynucený odpis by skryl účetní příčinu.
- Počet nově zahájených konfliktů se změnil z 61 na 83 a počet obnovení z 91 na 156. Převzetí moci podle uvedené definice vzrostla ze 146 na 240. Vzniklo 17 nových správ oproti původním osmi, bez nové federace. Z toho sedm správ vzniklo v poslední dekádě. Šest ze všech sedmnácti tvoří opakovaná oddělení regionů Madagaskaru. Jde o možnou kumulaci krizí, kterou je potřeba prověřit na dalších nezávislých průbězích. Z jednoho seedu nelze spolehlivě určit pravděpodobnost rozpadu země.
