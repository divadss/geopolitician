[Spotřeba domácností, jednotný trh a ostrovní sítě](calibration/world-households.md) porovnává sedm variant a ověřuje vybranou kalibraci se třemi různými průběhy událostí.

[Produktivita, příjmy a životní úroveň domácností](calibration/world-living.md) porovnává vývoj produktu na pracovníka, reálných příjmů a spotřeby ve dvou 26letých bězích.

[Inflace, kurzy a spotřeba domácností](calibration/world-prices.md) porovnává vývoj cen, měn a reálných nákupů na obyvatele ve 198 výchozích správách.

[Obchod a devizové rezervy](calibration/world-trade.md) porovnává dovoz, vývoz a rezervy ve dvou bězích a sleduje i největší odchylky jednotlivých zemí.

[Kalibrace dluhu, růstu a rezerv](calibration/world-macro.md) porovnává roční odchylky let 2000–2025 a výsledky tří pětiletých běhů.

[Vývoj států a kontrola více běhů](calibration/world-ensemble.md) popisuje změny simulace, výroční zprávy a srovnání výsledků podle skupin zemí.

[Nová kalibrace světa](calibration/world-tuning.md) porovnává vývoj všech 198 výchozích správ včetně veřejného dluhu a doplněných historických řad.

[Kalibrace 198 správ a dlouhodobá kontrola světa](calibration/world-planning.md) popisuje pravidla od generace 14, srovnání s roky 2000–2025 a postup spuštění.

[Výsledky po úpravách koalic](AUDIT-COALITIONS-AFTER.md) zahrnují změny obchodních omezení, přímé účasti a mírových dohod.

[Audit světové války a koalic z 15. prosince 2026](AUDIT-COALITIONS.md) porovnává deset běžných simulací s vyvolanými krizemi a zátěžovými testy až 97 států.

[Výsledky po opravách a nové srovnání všech zemí](calibration/opravy-auditu.md) navazují na níže uvedený původní stav.

[Aktuální průřezový audit World 2000 z 13. prosince 2026](AUDIT-2026-12-13.md) zahrnuje i srovnání jednotlivých zemí.

# Audit hry k 11. prosinci 2026

## Kalibrace výchozího roku ve World 2000

Výchozí měsíční produkce vychází z ročního HDP za rok 2000 děleného dvanácti. Proto porovnáváme i součet dvanácti uzávěrek se stejnou roční základnou. Obě řady používají výchozí měnové kurzy. Výsledky vycházejí ze simulace se seedem 2000.

| Ukazatel | Před úpravou (`d70a75e`) | Po úpravě |
| --- | ---: | ---: |
| Leden 2000 vůči výchozímu měsíci | 90,07 % | 97,91 % |
| Prosinec 2000 vůči výchozímu měsíci | 83,56 % | 98,63 % |
| Rok 2000 vůči výchozímu roku | 84,16 % | 99,14 % |
| Meziroční reálný růst v roce 2001 | 2,68 % | 1,97 % |

U investic se dříve plošně odečítalo 15 %. Nově se odečítá plán veřejné výstavby. Podniky zadržují peníze na investice podle stavu hotovosti. Výpočet spotřeby porovnává příjmy domácností s referenčními příjmy. Kalibrace odvodů používá stejný základ jako výpočet mezd a tržeb. Vnitrostátní převody umožňují pokrýt část nedostatku energie z přebytků ostatních regionů. Podrobnosti, omezení a odhady uvádějí [podklady](DATA.md#opening-output-and-domestic-energy).

Kontrolní běh s vypnutým katalogem náhodných událostí dosáhl v roce 2000 hodnoty 99,16 % a v roce 2001 růstu 1,96 %. Shoda celosvětového součtu s výchozími daty nevypovídá o přesnosti jednotlivých zemí. Přehled porovnává meziroční růst v roce 2001 s [WDI](https://data.worldbank.org/indicator/NY.GDP.MKTP.KD.ZG).

| Země | Simulace | Bez náhodných událostí | WDI |
| --- | ---: | ---: | ---: |
| Česko | 1,38 % | 1,37 % | 2,92 % |
| Německo | 1,60 % | 1,62 % | 1,64 % |
| USA | 2,36 % | 2,32 % | 0,96 % |
| Polsko | 2,50 % | 2,50 % | 1,23 % |
| Slovensko | 1,39 % | 1,43 % | 2,93 % |
| Japonsko | −0,04 % | −0,05 % | 0,28 % |

Audit za 7 305 dní do 1. ledna 2020 ověřil všech 240 měsíčních uzávěrek. Domácí převody energie mají v každé zemi nulový součet a zbytek odpovídá skutečným dodávkám na trasách. Roční výstup dosáhl v roce 2009 hodnoty 134,67 % výchozího roku a v roce 2019 hodnoty 190,71 %. V lednu 2020 měla simulace 7 686 851 574 obyvatel, osm vlád s nedoplatky a sedm bankovních sektorů se záporným kapitálem. Dlouhodobý růst i výskyt krizí jsou modelové výsledky.

Prošlo 273 testů .NET včetně mezí výstupu v prvním roce a kontroly energetických převodů při nedostatku. Dále prošlo 11 referenčních scénářů, M3, desetiletý audit laboratoře, sestavení, kontrola typů, lint a tři cílené testy v Chromiu.

## Předchozí audit po rozšíření M5 (`d70a75e`)

Běhy na 3 653 a 7 305 dní se shodují ve všech publikovaných vzorcích za společných deset let. V delším běhu prošlo všech 240 měsíčních uzávěrek bez porušení kontrol včetně nových kontrol věkové bilance, pokrytí průmyslových vstupů a datace výsledků. Samostatný desetiletý audit laboratoře, 11 referenčních scénářů a kontrola M3 rovněž prošly. M3 ověřuje připravenost podkladů k simulaci. Otevřené otázky historické přesnosti trvají.

| Datum zveřejnění | Obyvatelé | Měsíční reálný výstup v % výchozí úrovně | Milníky napříč zeměmi | Vlády s nedoplatky | Banky se záporným kapitálem | Regiony s nedostatkem jídla |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 1. 1. 2001 | 6 246 761 726 | 83,6 | 0 | 45 | 0 | 0 |
| 1. 1. 2010 | 6 951 367 990 | 121,3 | 420 | 19 | 5 | 113 |
| 1. 1. 2020 | 7 686 434 858 | 185,9 | 725 | 9 | 8 | 141 |

Výstup za prosinec 2009 se při výchozích kurzech změnil z 92,1 % původní úrovně ve staré verzi na 121,3 %. Poměr porovnává úrovně jednotlivých měsíců. Při první uzávěrce dosahuje jen 90,1 % a v prosinci 2000 dále klesá. Tento propad vedl k nové kalibraci popsané výše. Citlivost dlouhodobého růstu na investice, chování domácností a technologické změny vyžaduje další historické srovnání.

Prošlo 272 testů .NET, sestavení serveru i klienta, kontrola typů a lint. V Chromiu jsme cíleně ověřili deník, porovnání dvou zemí, omezení dat podle archivního snímku, ovládání na úzkých displejích a průzkumník regionů. Hlavní soubor JavaScriptu má po kompresi gzip přibližně 404 kB.

V prvních deseti letech se narodilo 1 370 821 347 lidí, běžných úmrtí bylo 581 960 724 a simulované konflikty vykázaly 31 dalších úmrtí. Počet obětí je silně omezen pokrytím konfliktů. Věkové struktury jsou odhady. Za stejnou dobu proběhlo 15 348 náhodných událostí ze 428 typů. [Předpoklady modelu](M5.md#vývoj-zemí-a-deník)

## Výchozí audit před rozšířením M5

Následující výsledky popisují stav v revizi `dc975d9`. Slouží jako základ pro srovnání.

Oba scénáře prošly 3 653 denními kroky od 1. ledna 2000 do 1. ledna 2010. V každém z nich proběhlo 120 měsíčních uzávěrek bez porušení níže uvedených kontrol. Historická věrnost závisí na pokrytí dat a na odhadech jednotlivých modelů.

Prošlo 265 testů .NET, 11 referenčních scénářů, kontrola M3 a 50 testů v Chromiu. Po posledních úpravách rozložení se cíleně opakovaly testy zpráv, úzkých displejů, profilu, mapových vrstev a veřejné bezpečnosti. Sestavení, kontrola typů a lint prošly. Vite upozorňuje na velikost hlavního souboru JavaScriptu, který má po kompresi gzip přibližně 400 kB.

## Kontroly a opravy

| Oblast | Co jsme ověřili a změnili |
| --- | --- |
| M0 · Čas, mapa a archiv | Detail události respektuje datum archivu. Neplatné území vrací chybu. Pozdní odpověď serveru už nepřepíše novější výběr. Při oddálení se mapa řídí načtením zdrojů popisků. |
| M1 · Ekonomika a služby | Obě metody výpočtu HDP, peněžní toky státu, dluh, zásoby, energie, jídlo, doprava, ubytování, školství a zdravotnictví prošly měsíčními kontrolami. Opravy zahrnují váhy zaměstnanosti, řecký spotřební koš po přijetí eura, příčinu nedostatku energie a obnovu zásob po načtení hry. Odstranění minimální spotřeby pro 80 osob odstranilo v prvním měsíci umělý nedostatek v šesti malých regionech. |
| M2 · Politika a bezpečnost | Testy pokrývají volby, předání vlády, reformy, shromáždění a soudy. Bezpečnostní ukazatele používají populaci v příslušném období. Účast na shromáždění omezuje počet obyvatel regionu i po změně správy. |
| M3 · Historické podklady | Kontrola mapy, vstupních dat a první uzávěrky prošla pro 198 vlád a 3 470 regionů. Podklady pro dobové hranice, vlajky, dopravní kapacity, měny a instituce jsou stále neúplné. Viz [M3](M3.md). |
| M4 · Diplomacie a konflikty | Testy pokrývají vztahy včetně nesousedících zemí, příměří, převody území, vysídlení, obnovu a pomoc. U pomoci rozlišujeme slíbený objem, dodanou splátku a dosavadní součet. Historický scénář zahrnuje jen část konfliktů a ztrát. |
| M5 · Dlouhodobá simulace | Přenos technologií zohledňuje skutečné dodávky průmyslu, jídla a energie v celém roce. Investice pro zavádění technologií používají stálé ceny. Opraveny podmínky událostí, popis vlivu na úvěry i sdílení limitů migračních tras. |
| M6 · Ukládání a porovnání | Testy ověřují historické pohledy, rekonstrukci stavu a porovnání energetického scénáře. Trvalé alternativní větve zbývají v plánu. |
| M7–M8 · Účty a zásahy | Testovací přihlášení, přístupová práva a připsání kreditů jednou denně. Produkční poskytovatel OAuth vyžaduje ověření při nasazení. Utrácení kreditů a provádění zásahů zůstávají mimo aktivní hru. |

## Rozhraní

Kontrola v Chromiu zahrnula obrazovky 320 × 640, 390 × 780, 844 × 390, 1 024 × 768 a 1 440 × 900. Po první uzávěrce jsme při šířce 320 pixelů prošli všech 13 dostupných sekcí českého profilu. Automatický test kontroluje polohu horních ovladačů i to, zda do jejich středu skutečně dopadne kliknutí. Rozměry mobilů jsou simulované v prohlížeči.

- Hlavička přizpůsobuje šířku obou výběrů a polohu mapových nástrojů skutečné výšce hodin. Na nízkém displeji má profil vlastní plochu. Volba **Show on map** vycentruje mapu na území. Po zavření lze stejnou zemi ihned znovu vybrat.
- Politická mapa používá tlumenější paletu. Všech 198 barev zůstává odlišných. Přehledové značky zobrazují součet za zemi. Po přiblížení nebo výběru země jsou dostupné regionální značky. Ukazatele a tematické vrstvy mají vlastní barevné stupnice.
- Zprávy se čtou ve svislém seznamu. **Clear filters** zruší všechny filtry. Klávesa Escape zavře nabídku nebo panel. Mezerník na rozbalovací nabídce už současně nespustí čas.
- Na úzkých displejích se částky státního rozpočtu zobrazují pod názvy položek. Ve veřejné bezpečnosti je zvýrazněná otevřená karta.

## Obyvatelstvo a události ve World 2000

Počátečních 6 162 507 398 obyvatel plus 1 394 929 072 narozených po odečtení 539 958 488 běžných úmrtí a 31 samostatně evidovaných úmrtí v simulovaných konfliktech dává **7 017 477 951 obyvatel**. Průměrný roční přírůstek činí 1,31 %. Počet obětí vypovídá jen o pokrytí herních událostí. Při každé uzávěrce se součet příchodů rovnal součtu odchodů a změna světové populace odpovídala narozením a úmrtím.

Po skončení řady WDI v roce 2005 používá simulace průměr posledních tří dostupných ročních sald. Jde o herní odhad. Bez tří pozorování pokračují pouze běžné trasy. V prosinci 2006 se uskutečnilo 375 160 přeshraničních přesunů. [Zdroje a předpoklady](DATA.md#closing-calibration-for-20002005)

V běhu se seedem 2000 nastalo 15 359 pseudonáhodných událostí ze 427 různých typů. Katalog má 500 pravidel. Jeden běh nezaručuje splnění všech podmínek ani výskyt vzácných jevů.

## Kalibrace a otevřená rizika

Roční reálný růst v roce 2001 vychází z poměru součtů dvanácti měsíčních reálných výstupů za roky 2001 a 2000. Referenční hodnoty pocházejí z [WDI](https://data.worldbank.org/indicator/NY.GDP.MKTP.KD.ZG) uvedených v [podkladech](DATA.md).

| Země | Simulace | Bez náhodných událostí | WDI |
| --- | ---: | ---: | ---: |
| Česko | 3,11 % | 3,05 % | 2,92 % |
| Německo | 1,86 % | 1,87 % | 1,64 % |
| USA | 2,57 % | 2,59 % | 0,96 % |
| Polsko | −0,17 % | −0,18 % | 1,23 % |
| Slovensko | 2,27 % | 2,29 % | 2,93 % |

V prosinci 2009 činil součet měsíční reálné produkce při výchozích kurzech 92,1 % výchozí úrovně. Výsledek bez náhodných událostí byl 92,0 %. Výrazný pokles nastává již při první uzávěrce. Při dalším ladění je třeba ověřit počáteční využití kapacit, dostupnost energie a investice. Tento poměr měsíčních úrovní nelze zaměňovat za roční růst HDP.

Na konci běhu mělo 29 vlád nezaplacené závazky a 10 bankovních sektorů záporný vlastní kapitál. Ve 133 regionech zůstala část poptávky po jídle neuspokojená. Nedostatek energie zaznamenaly domácnosti v 7 regionech a průmysl ve 180 regionech. Účty těchto regionů se uzavírají. Četnost a závažnost krizí vyžadují další srovnání s daty. Další nedokončené funkce eviduje [stav vývoje](STATUS.md).

## Opakování kontrol

Spusťte z kořene repozitáře. Příkaz `audit` zakládá izolovaný svět a vrací JSON. Denně kontroluje identitu a datum událostí, měsíčně stav účtů a populace. Při chybě vrací kód 1 a vypíše nejvýše 20 příkladů. Číselná tolerance účetních rovností je 10⁻⁸ násobená větší absolutní hodnotou obou stran, nejméně však 10⁻⁸. Vzorky uvádějí kumulativní narození a úmrtí od začátku hry a přeshraniční pohyb za právě uzavřený měsíc.

```sh
dotnet test --project tests/WorldSim.Tests -c Release
dotnet run -c Release --project src/WorldSim.Cli -- verify-scenarios --file data/fixtures/reference-scenarios.cs.json
dotnet run -c Release --project src/WorldSim.Cli -- m3-coverage data/scenarios/00-world.json web/public
dotnet run -c Release --project src/WorldSim.Cli -- audit data/scenarios/00-world.json 3653
dotnet run -c Release --project src/WorldSim.Cli -- audit data/scenarios/00-world.json 7305
dotnet run -c Release --project src/WorldSim.Cli -- audit data/scenarios/10-m4-laboratory.json 3653
```

Doplňkové porovnání růstu používá samostatný běh se stejnými vstupy a vypnutým katalogem náhodných událostí. Standardní příkaz `audit` používá nastavení zvoleného scénáře.
