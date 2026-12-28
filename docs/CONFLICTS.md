# World 2000 · Posádky a konflikty

Přehled zámořních operací, okupací a jejich kalibrace je v [rozboru světové války](WAR-REVIEW.md).

[Vojenská kapacita a výdrž](calibration/campaign-capacity.md) popisuje národní zásoby, výrobu, výcvik a ověření deseti scénářů v denním kroku.

## Co hráč vidí

V mapových vrstvách lze zapnout základny. Po přiblížení se seskupují v regionu. Odznak armády ukazuje aktuální počet lidí, zatímco symbol základny otevírá přehled regionu. V záložce Armáda jsou měsíční stavy, dohody, historie přesunů, světové konflikty a společenské dopady. Historické pohledy čtou uložený stav ke zvolenému dni. Staré snímky bez registru nemají zpětně dopočítanou historii.

## Propojené konflikty

V záložce Diplomacie je pro vybranou zemi společný přehled válek, dodávek, incidentů a jednání. Jméno fronty otevírá detail bitvy. Ukazatel Probíhající konflikty počítá samostatné aktivní konflikty včetně účasti přes koalice. Boje u hranic ukazují nejvyšší zaznamenanou zátěž sousedních úseků na stupnici 0–100.

- Propojení vzniká při účasti téhož státu, společném dodavateli nebo při styku front na souši. Jedna země může mít několik rolí. Boje u hranice zatěžují souseda podle intenzity a evidovaných incidentů z posledních 180 dnů. K diplomatické reakci jsou potřeba skutečné incidenty. Hra dál kontroluje vládu, vztahy a schopnost zasáhnout.
- Dárce nejdřív řeší obranu vlastního území příjemce, souběh válek a nedostatek zásob. Každý měsíc může vyslat jednu novou misi. Vyhrazené zásoby už nejsou volné. Při válce mezi dárcem a příjemcem se mise odvolá a dárce získá zpět pouze nedoručený náklad.
- Stát se dvěma mezistátními válkami s otevřenými frontami může svolat mírovou konferenci. Souhlas dávají oba hlavní účastníci každé války a partneři vázaní společným vyhlášením či mírem. Sousedství ani zásobování samy hlasovací právo nezakládají. Konzultace trvá nejvýše 21 dní. Po posledním podpisu se od následujícího dne uplatní třicetidenní příměří na všech zahrnutých frontách.
- Vládní mandáty se ověřují ještě před účinností. Místní závazky mají přednost. Prodloužení vyžaduje další souhlas, celkem nejvýše na 90 dnů. Mír vyžaduje nejméně 28 klidných dnů a znovu podléhá jednotlivým politickým, územním a koaličním podmínkám. Separátní mír ponechává zbývající příměří v platnosti. Podpisy se při opakování války nepřenášejí.

## Regionální model

- Počáteční rozdělení zachovává počet lidí v jednotlivých složkách. Počet regionů závisí na velikosti složky, populaci a dostupnosti civilní infrastruktury. Umístění představuje odhad za celý region. Několik zařízení stejné země a složky v regionu tvoří jeden záznam.
- Hostovaní lidé se odečítají z domácího stavu. [Právní rámce](../data/research/inbox/m4-military-bases/) poskytují kontext pro osm ilustrativních vztahů. Skutečné počty, budovy, souřadnice, místní názory či ceny smluv z nich nelze určit. Pětileté období je parametr simulace. Změna vlády, pokles souhlasu a ztráta kontroly mohou vést k odchodu.
- Kapacita omezuje stálá místa. Přebytek je dočasný. Opotřebení, investice, změna působiště, přechod do zálohy, uzavření a civilní využití se řídí stavem simulace. Provoz a výstavba jsou odhadované části již započtených výdajů. Příjem hostitele má odpovídající výdaj druhé strany.
- Registr ukládá nejvýše 60 změn stavu na místo a 12 posledních záznamů na útvar. Vlády rozhodují samostatně. Hráč sleduje výsledky bez přímého ovládání přesunů.

## Průběh a následky

Politická krize, mandát vlády a první den skutečného střetu mají samostatný význam. Každý konflikt má měsíční historii. Den se dvěma aktivními regiony přidá jeden den konfliktu a dva regionální dny. Graf sčítá denní maxima intenzity na stupnici 0–3. Jmenovatel odpovídá počtu uplynulých dní v měsíci vynásobenému třemi. Jednání zohledňuje podporu, zprostředkování, únavu, nevyřešené spory a souhlas významných domácích skupin. Po půl roce bez kontaktu se neuzavřený konflikt s doloženým střetem označí jako zamrzlý. Po obnovení zůstává uzavřená epizoda v archivu.

Při souběhu se denní změna souhrnných ztrát přiřadí prvnímu příslušnému konfliktu v pořadí scénáře. Totéž platí pro měsíční regionální škody. Odhad dodatečných výdajů používá čtvrtinu poměrné části schváleného rozpočtu za dny účasti. Účetně zaúčtované náklady zůstávají v národním výkazu. Splátky reparací se řídí příjmy a prodlením. Pozorovatelé ovlivňují obnovu důvěry. Sankce omezují průmyslový dovoz během sporu.

Pohřešovaní a zajatí jsou odhadované podíly již vyřazených osob. Invalidita je odhad z návratů do civilního života. Nepřímá úmrtí jsou podmnožinou běžných úmrtí. Přeshraniční uprchlíci a jejich návraty procházejí migrační bilancí s omezením míst k bydlení. Ukazatel platí pro nově simulované příchozí od ledna 2000. Historické stavy uprchlíků zahrnují i starší pohyby. [Humanitární podklady](../data/research/inbox/m4-humanitarian/) a [návraty do civilního života](../data/research/inbox/m4-conflict-calibration/) proto nedokládají výši všech koeficientů modelu.

## Jak měření zopakovat

```bash
dotnet build WorldSim.slnx -c Release
dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll audit data/scenarios/00-world.json 1827 2000 > audit-2000.json
python3 scripts/country-calibration.py audit-2000.json > comparison.csv
```

Audit kontroluje bilance pro celý svět. Navíc ukládá řady pro Etiopii, Fidži, USA, Čínu a Česko. Vstupy pro srovnání jsou v [tabulce WDI](calibration/country-observations.csv). Údaje z edice Světové banky z 11. listopadu 2026 byly staženy 12. prosince 2026 pro roky 2000–2024 ve dvou dávkách s předělem mezi roky 2010 a 2011. Použité ukazatele jsou [počet obyvatel](https://api.worldbank.org/v2/country/ETH;FJI;USA;CHN;CZE/indicator/SP.POP.TOTL?date=2000:2024&format=json&per_page=200), [růst reálného HDP](https://api.worldbank.org/v2/country/ETH;FJI;USA;CHN;CZE/indicator/NY.GDP.MKTP.KD.ZG?date=2000:2024&format=json&per_page=200) a [spotřebitelská inflace](https://api.worldbank.org/v2/country/ETH;FJI;USA;CHN;CZE/indicator/FP.CPI.TOTL.ZG?date=2000:2024&format=json&per_page=200).

Roční HDP je součet dvanácti uzavřených měsíců. Poměr vůči prvnímu roku odstraňuje rozdíl ve výchozí úrovni. Pro srovnání s ročními odhady WDI aproximujeme střední stav obyvatel průměrem sousedních lednových stavů. Meziroční změna prosincových cen a průměrná roční inflace se mohou lišit. WDI v této tabulce slouží pouze k porovnání. Původní kalendáře porodnosti, úmrtnosti, čisté migrace a cen do roku 2005 se se zdroji částečně překrývají, takže první roky nejsou nezávislou předpovědí.

Kontrola platební bilance zahrnuje čisté čerpání rozvojových úvěrů. Poměr dluhu k HDP používá posledních 12 měsíců nominálního produktu. Na začátku chybějící měsíce zastupuje průměr výchozího roku. Tím se omezí výkyvy poměru v měsíci sklizně. Vztah počáteční produktivity, zdrojů pro investice a růstu pracovní síly k poptávce je společný pro všechny země. Dodatečné přepravní vazby dovozců potravin vycházejí z odhadu dostupných přebytků. Stále podléhají omezením přístavů.

### Vyhodnocení běhů

Pro pět, deset a 25 uzavřených let se předává nástroji `audit` postupně 1 827, 3 653 a 9 132 dní. Číslo semene určuje posloupnost náhodných rozhodnutí, letopočet scénáře zůstává stejný. Soubory lze vyhodnotit společně.

```bash
python3 scripts/country-calibration.py audit-2000.json audit-2026.json audit-2024.json audit-2027.json --conflicts conflicts.csv > countries.csv
```

- [Výsledky po zemích](calibration/country-validation.csv) uvádějí růst od roku 2000, rozdíly v procentních bodech, dluh, nepokrytou poptávku po potravinách, inflaci, kumulativní přímá úmrtí a aktuální počet uprchlíků v zahraničí. První rok ještě chybí meziroční srovnání cen.
- [Výsledky pro svět](calibration/conflict-validation.csv) používají stávající kontroly v `scripts/economy-audit.py`. Rozdíly reálného produktu a průmyslových vstupů jsou relativní vůči srovnávací řadě. Počty dnů, obětí, mandátů a nových epizod se sčítají od začátku scénáře. Počet otevřených, zamrzlých nebo urovnaných sporů popisuje stav ke dni uzávěrky. U obnoveného sporu je předchozí epizoda v archivu.
- Ve světovém modelu vyžaduje patová situace 21 aktivních dnů s rozpětím skóre nejvýše 1,5 bodu, včetně stavu před prvním dnem. Před změnou stačilo sedm dní a čtyři body. Ve starém modelu se na semenech 2000, 2001 a 2024 jako patové označilo 85,5 %, 79,6 % a 81,4 % aktivních regionálních dnů v prvních pěti letech. Pokles po úpravě částečně odráží změnu definice. Není doložen historický cílový podíl.
- Světová demografická kontrola v `scripts/world-calibration.py` měří průměr absolutních odchylek za 25 let. Původní meze pro populaci, urbanizaci, porodnost, úmrtnost, HDP a vstupy zůstaly beze změny. Země hodnotíme také jednotlivě, se stejnou vahou bez ohledu na počet obyvatel. U relativní chyby HDP dělíme simulovaný index jeho historickým protějškem při stejné základně roku 2000.

Výsledky představují alternativní průběh dějin. Nedokládají počet obětí konkrétní skutečné války ani pravděpodobnost konkrétní události. Počáteční hospodářská data, návazné smlouvy, počasí, rozhodnutí vlád i výsledky jednání mohou změnit průběh téhož sporu.

### Výsledky z 12. prosince 2026

Finální verze prošla kontrolami po pěti letech (semeno 2000), deseti letech (2026) a ve dvou bězích po 25 letech (2024 a 2027). V 65 uzavřených letech nebyla zjištěna chyba účetních bilancí. Podíl patových dnů za prvních pět let se pohyboval mezi 14,52 a 19,55 %. U semen 2000 a 2024, u kterých je dostupný i původní běh, se změnil z 85,5 na 18,19 % a z 81,4 na 18,58 %.

| Verze a semeno | Světové HDP v roce 2024 | Průmyslové vstupy v roce 2024 | Světová populace v roce 2024 | Průměrná absolutní chyba HDP pěti zemí za 25 let |
| --- | ---: | ---: | ---: | ---: |
| První dlouhá kontrola po změně cen a zásob, 2024 | −19,20 % | −27,05 % | −0,59 % | — |
| Varianta s rychlejším růstem produktivity, 2024 | −1,36 % | −8,40 % | −0,31 % | 9,93 % |
| Zvolená varianta, 2024 | −5,47 % | −12,65 % | −0,34 % | 7,36 % |
| Zvolená varianta, kontrolní semeno 2027 | −4,40 % | −11,23 % | −0,43 % | 8,45 % |

První tři číselné sloupce ukazují odchylku od srovnávací řady. Zvolená varianta více zohledňuje přirozený přírůstek, odchody obyvatel a skutečně financované investice. Zhoršila shodu světového součtu, ale zmenšila průměrnou chybu pěti zemí a prošla původními tolerancemi. Druhé dlouhé semeno nebylo použito při výběru koeficientů.

| Země | Populace, semeno 2024 | Populace, semeno 2027 | Reálné HDP, semeno 2024 | Reálné HDP, semeno 2027 |
| --- | ---: | ---: | ---: | ---: |
| Etiopie | 2,95 % | 2,97 % | 18,44 % | 19,41 % |
| Fidži | 0,81 % | 0,81 % | 6,72 % | 6,42 % |
| USA | 0,60 % | 0,60 % | 3,64 % | 6,42 % |
| Čína | 1,08 % | 1,08 % | 1,85 % | 2,60 % |
| Česko | 0,59 % | 0,59 % | 6,16 % | 7,40 % |

Tabulka obsahuje průměrné absolutní relativní chyby indexů za roky 2000–2024. Nejistota je největší u Etiopie. Její reálný produkt na konci období dosáhl přibližně 4,1 až 4,2násobku výchozí hodnoty, historicky téměř sedminásobku. V obou bězích byl na konci simulovaný veřejný dluh Etiopie nulový. Cenový model po vyčerpání historické řady podhodnocuje vysokou etiopskou inflaci. Při dalším ověřování má smysl zaměřit se na příjmy veřejných rozpočtů, úvěrové podmínky, kurz a přechod od zemědělství ke službám. Dosavadní globální kontrola sama o sobě spolehlivost těchto národních údajů nezaručuje.
