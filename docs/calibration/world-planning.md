# Svět 2000 · rozhodování států a kontrola vývoje

## Nová hra

Při prvním načtení starší generace nahradí server rozehranou větev i její herní archiv novou pozastavenou hrou od 1. ledna 2000. World 2000 používá generaci 14 a laboratoř generaci 1. Při dalším spuštění se už pokračuje z nového uložení. Účty, kredity a evidence útrat jsou vedené samostatně. Zásahy z předchozí hry se do nového světa nepřenášejí ani se znovu neúčtují.

## Co se rozhoduje při uzávěrce

Čísla v závorkách odpovídají zadání. Výpočty běží automaticky. Změna vlády nebo válka mohou přesměrovat priority státu bez pokynu hráče.

- **Obchod a podniky (1, 4, 7, 8)**. Obnovení dodávek závisí na skutečně dodaném objemu z minulého období, obchodních vazbách a přístupu na trh. U menších trhů a otevřených ekonomik roste zbývající obchodní koš rychleji. Podíl přidané hodnoty jednotlivých odvětví na domácím produktu se porovnává se světovým podílem ve stejné měně. Tato míra specializace ovlivňuje skladbu výroby. Objednávky předcházejí expanzi kapacit, přebytek kapacit tlumí další objednávky. Finanční potíže zahraničních dodavatelů se přenášejí podle podílu dodávek na dovozu odběratele.
- **Kurzy a rezervy (2, 3)**. Tlak na odliv kapitálu reaguje na důvěryhodnost měnové politiky, otevřenost, finanční tíseň a stav dodavatelů. Vstupuje do poptávky po kapitálu. Plovoucí režimy při nízkém krytí dovozu omezují běžné prodeje deviz. Vážná krize může rezervy vyčerpat. Země měnové unie samostatně nebrání národní kurz. Změny nominální jednotky převádějí vykázané částky i kurz stejným dělitelem, účetnictví zůstává v původní jednotce. [Přehled měn a dat](../../src/WorldSim.Core/CurrencyScale.cs) zahrnuje mimo jiné Mosambik, Zimbabwe a Zambii. U Zimbabwe je pevně datovaný pouze přechod ze ZWD na ZWN, další hyperinflace a přechody se automaticky nevynucují.
- **Vláda a voliči (9, 10, 28, 29, 30)**. Hlavní a vedlejší priorita vycházejí ze stranického programu, politické soutěže, zaměstnanosti, zásobování, dluhu a konfliktů. Revize nastává po čtyřech letech, dřív při výrazném zhoršení nebo válce. Kabinet přijímá měřitelné cíle daně z příjmu a podílu transferů. Plnění se měří vůči výchozímu stavu příslušného mandátu. Strana dostane jednou ročně hodnocení. Při plnění alespoň 65 % získává důvěru, pod 35 % ji ztrácí. Opakované neplnění ovlivňuje budoucí podporu strany. Zvýšení daní a omezení transferů mají samostatné, postupně odeznívající politické náklady.
- **Diplomacie (12)**. Příjem pomoci, válka, mír a účast spojenců mění důvěru partnerů v dosavadním systému vyjednávání. Evidence uzavřených a porušených dohod se při změně důvěry zachová. Země si pamatuje až 32 partnerů.
- **Obyvatelstvo (18)**. Ve všech výchozích správách se ročníky sledují do věku 84 let. Skupina 85+ zůstává otevřená. Na počátku se uvnitř pětileté skupiny používá rovnoměrné rozdělení. Po narozeních, úmrtích, stárnutí a migraci se ročníky vyrovnají na celkový počet obyvatel. Přechod do vyšší skupiny probíhá od nejstarších ročníků.
- **Válka a mír (38, 39, 40, 42, 43, 44, 46)**. Každá strana mezistátního konfliktu sleduje vlastní cíl a postup k němu. Při vyjednávání zvažuje vyčerpání, prostředníky, veřejnou strategii a únosnost reparací. Dohoda přebírá projednané podmínky. Vojenské zásoby představují měsíce intenzivního nasazení. Výroba závisí na financích, vstupech a přechodu k válečné výrobě, která váže civilní práci a kapitál. Nedostatek snižuje účinnost nasazení. Odpor v okupovaném regionu vychází ze spokojenosti, služeb a posádky. Projevuje se výpadky výroby a náklady správy v již schváleném vojenském rozpočtu. Jde o souhrnný model odporu bez samostatných partyzánských jednotek. Obnova po válce směruje dostupné investice do poškozených kapacit a závisí na financování a dodávkách.
- **Návazné krize a rozhraní (48, 56)**. Nedostatek jídla, energie nebo potíže dodavatelů mohou přerůst v tlak na domácnosti a v krizi důvěry. Kronika propojuje změny fáze a zotavení s předchozí událostí. Detail státu uvádí změnu reálného produktu rozloženou na zaměstnanost a výkon na pracovníka, bilanci obyvatel včetně dalších změn, rozdíly obchodních toků, rezerv a podpory. Jde o rozklad uzavřeného měsíce. Dále ukazuje přijaté priority, plnění programu, vojenské zásoby a jednání o míru.

Váhy, prahy, velikost zásob a rychlost přizpůsobení jsou parametry modelu. Specializace popisuje současnou skladbu výroby. Nevychází z úplné mezinárodní tabulky nákladů všech firem. Intenzita odlivu kapitálu je index. Příspěvky k růstu jsou účetní rozklad, který sám o sobě neurčuje příčinu změny produktivity.

## Srovnání a dlouhé běhy (65, 66, 69)

[Kontrola po 25, 50 a 100 letech](horizons.md) doplňuje opakování se stejným seedem, výstupy pro všechny země, pohyby území a měření SQLite.

[Referenční panel](world-reference.csv) má 200 katalogových kódů pro roky 2000–2025. Srovnává se 198 výchozích správ. Černá Hora a Jižní Súdán jsou v úvodním světě zahrnuté pod jinou správou. Kontroly uvnitř enginu se vztahují i na nově vzniklé země. Jednotlivé časové řady nemají stejné pokrytí. Chybějící hodnoty se nedoplňují nulami.

- [World Development Indicators](https://databank.worldbank.org/source/world-development-indicators) poskytují SP.POP.TOTL, NY.GDP.MKTP.KD, SL.UEM.TOTL.ZS, FP.CPI.TOTL.ZG, NE.IMP.GNFS.CD, NE.EXP.GNFS.CD, FI.RES.XGLD.CD a PA.NUS.FCRF. [OWID Energy](https://github.com/owid/energy-data) poskytuje výrobu elektřiny v TWh. Převod kódů zahrnuje XKX, PSE a SSD. Pro obnovu souboru slouží `python scripts/world-reference.py energie.csv slozka-zip`. Soubory hromadného exportu WDI mají ve vstupní složce názvy podle kódu ukazatele s příponou .zip.
- Populace je průměr začátku a konce roku v odpovídajícím územním vymezení. Růst reálného produktu je kumulativní vůči průměru roku 2000. Nezaměstnanost a inflace jsou průměry měsíčních hodnot. U těchto tří procentních ukazatelů je rozdíl v procentních bodech. Inflace vyžaduje celý rok dostupných pozorování. Roční obchod a konečné rezervy jsou v milionech USD. U kladných referencí se zbývající rozdíly počítají relativně v procentech.
- **Srovnatelné území.** Historický katalog určuje, které části spadaly při zahájení hry pod společnou správu. Pro takové celky sčítáme populaci, výrobu elektřiny a reálný produkt v konstantních dolarech. Růst počítáme z poměru součtů za daný rok a za rok 2000. Územní základ se při pozdějším osamostatnění části země nemění. Například ke Srbsku patří v tomto srovnání Černá Hora. Kosovo má samostatnou správu. K Súdánu patří Jižní Súdán.
- Součet vyžaduje údaje za všechny části. Při neúplném pokrytí zůstává řada původní správy jen přibližným srovnáním. Jižní Súdán například nemá řadu reálného produktu pro rok 2000, proto nelze sestavit společný základ pro růst. Sazby, dluhové poměry a kurzy se nesčítají. Spotřeba na osobu používá počet obyvatel ze stejného území jako příslušná řada spotřeby.
- Před porovnáním s WDI se kurzy vracejí do účetní jednotky konkrétní země. U syntetických měn a více neslučitelných režimů Zimbabwe od roku 2006 a Venezuely od roku 2018 se porovnání vynechává. Rozdíl oficiálního a paralelního kurzu může zůstat velký.
- Běžný historický režim využívá dostupné roční údaje scénáře. Výsledky tedy nejsou nezávislou předpovědí. Přepínač `--mode free` odpojí následné roční řady zemí, ostatní vstupy scénáře zůstávají aktivní.

### Jak kontrolu zopakovat

Z kořene repozitáře s .NET SDK podle global.json a Pythonem 3.12 spusťte následující příkazy.

```sh
dotnet build src/WorldSim.Cli -c Release
python scripts/test-world-validation.py
python scripts/world-validation.py --years 5 --out .local/validation --baseline docs/calibration/world-baseline-2004.csv
python scripts/world-validation.py --years 26 --out .local/historical
python scripts/world-validation.py --years 50 --mode free --seed 2026 --out .local/free-50
python scripts/world-validation.py --years 100 --out .local/century
```

GitHub Actions kontrolují pět let po relevantních změnách. Ručně lze zvolit také 26, 50 nebo 100 let. Historický běh se semenem 2000 porovnává mediány absolutních odchylek s [pětiletou tabulkou](world-baseline-2004.csv) nebo při delším běhu s [celým obdobím do roku 2025](world-results-2025.csv). Tolerance činí desetinu původní odchylky plus 0,25 bodu nebo 0,5 % podle jednotky. Kontrola selže také při poklesu pokrytí. Pro [jednotlivé země v roce 2004](world-country-errors-2004.csv) se hlídají větší skoky podle ukazatele. Přesné hranice jsou ve funkci check_countries. Tyto hranice slouží k zachycení regresí, nepředstavují intervaly spolehlivosti.

Příkaz kontroluje měsíční bilance v enginu, úplnost let, rozsah hodnot a složení panelu. Ukládá data po zemích do countries.csv, souhrn odchylek do summary.csv, roční stav světa včetně přírůstku obyvatel, narození a oddělených úmrtí při konfliktech do stress.csv a meziroční propady na polovinu i nárůsty na dvojnásobek do warnings.csv. Velký skok populace nebo produktu se posuzuje zvlášť kvůli možným územním změnám. Uložený audit lze přepočítat pomocí `--report cesta/audit.json` místo `--years`.

### Výsledky původní verze 6046a05

Aktuální soubory CSV už obsahují výsledky [následné kalibrace](world-tuning.md). Níže jsou zachované hodnoty před úpravami.

V roce 2004 byl medián absolutní relativní odchylky populace 0,99 % pro 193 správ. U růstu reálného produktu byl medián absolutního rozdílu 4,83 procentního bodu pro 189 správ. Odpovídající výsledky pro nezaměstnanost a inflaci byly 1,09 a 1,02 bodu.

Pro devět zemí ze [starší jihoafrické dávky](jar-2004.csv) se v roce 2004 snížil medián absolutní chyby dovozu z 28,43 na 20,62 % a vývozu z 31,49 na 27,37 %. U JAR se změnila odchylka dovozu z −10,4 na −3,0 % a vývozu z −13,3 na −6,7 %. Model podhodnotil vývoz Mosambiku o 77,9 % a Zambie o 57,2 %. Vývoz Zimbabwe se mírně vzdálil od reference. Srovnání zahrnuje všechny změny od dané dávky.

Pro celý panel činí v roce 2004 medián absolutní chyby dovozu 18,61 % a vývozu 20,18 %. Ve srovnání s průběžnou verzí před posledním laděním obchodu a intervencí klesl počet správ s nulovými rezervami z 38 na 29. Medián chyby rezerv klesl ze 72,14 na 67,27 %, u měnových kurzů vzrostl z 21,39 na 22,36 %. U obou ukazatelů zůstávají podstatné odchylky.

### Ověření do roku 2025

Po pětiletém úvodním období působí další přenos výrobních postupů. Jeho roční příspěvek je nejvýše 3,5 procentního bodu a vyžaduje financované vybavení, vstupy a elektřinu. Přínos dohánění klesá s růstem reálného produktu na člověka. Stávající financovaná expanze snižuje dodatečný příspěvek. Síť opakovaných dodávek umožňuje další zapojení do obchodu s ohledem na investice, izolaci, expozici a zbývající prostor na trhu. Oba mechanismy se uplatňují i po roce 2025 a nepoužívají budoucí pozorované výsledky zemí.

Dva běhy se semenem 2000 před touto úpravou a po ní měly totožné výsledky sledovaných ukazatelů do roku 2004 včetně. Za 312 měsíců nového běhu nevznikla žádná nesrovnalost v měsíčních kontrolách ani varování o skoku populace či reálného produktu. V původním zkušebním běhu se při změně italského volebního zákona během volebního období lišil počet mandátů Senátu od jeho zákonné velikosti po 45 měsíců. Nyní se velikost mění při volbách obou komor.

[Roční výsledky](world-results-2025.csv) uvádějí vedle absolutní chyby i znaménko mediánové odchylky. V následující tabulce je medián absolutní chyby v roce 2025 pro dostupná pozorování.

| Ukazatel | Správy | Před úpravou | Po úpravě |
|---|---:|---:|---:|
| Populace | 193 | 7,05 % | 7,00 % |
| Růst reálného produktu od roku 2000 | 179 | 60,02 p. b. | 53,22 p. b. |
| Nezaměstnanost | 173 | 3,15 p. b. | 3,14 p. b. |
| Inflace | 166 | 1,80 p. b. | 1,78 p. b. |
| Dovoz | 134 | 60,45 % | 48,56 % |
| Vývoz | 134 | 60,87 % | 53,05 % |
| Výroba elektřiny | 89 | 25,19 % | 24,40 % |
| Měnový kurz | 160 | 25,24 % | 26,13 % |
| Devizové rezervy | 128 | 85,59 % | 90,14 % |

Zlepšení dovozu se projevilo ve 120 ze 134 případů a vývozu ve 112. U růstu reálného produktu se odchylka zmenšila u 112 ze 179 správ. Výsledky u měn a rezerv se zhoršily. Na konci roku 2025 mělo nulové rezervy 25 správ z 198 oproti 23 před úpravou. Simulace přitom u řady zemí stále podhodnocuje objem obchodu, takže další ověření vyžaduje i vazba mezi financováním dovozu, přílivem kapitálu a cílovými rezervami.

| Růst reálného produktu 2000–2025 | Před úpravou | Po úpravě | Historie |
|---|---:|---:|---:|
| USA | 60,8 % | 74,7 % | 69,3 % |
| Čína | 478,4 % | 479,6 % | 586,8 % |
| Indie | 143,3 % | 261,1 % | 361,4 % |
| Uganda | 86,2 % | 120,7 % | 329,1 % |
| JAR | 65,0 % | 78,9 % | 66,9 % |
| Fidži | 74,5 % | 102,2 % | 70,8 % |
| Česko | 154,6 % | 182,5 % | 77,8 % |
| Švýcarsko | 28,7 % | 43,0 % | 57,6 % |

Při interpretaci je potřeba počítat s odlišnou historií jednotlivých zemí. Zejména v Česku a na Fidži roste produkt příliš rychle a v části Afriky zůstává daleko pod doloženým růstem. Jediné semeno ověřuje opakovatelnost a bilance, nestačí k určení pravděpodobností.

### Padesátiletá a stoletá kontrola

Za 36 525 dní od 1. ledna 2000 do 1. ledna 2100 proběhlo 1 200 uzávěrek, včetně kontroly po 50 letech. Konečný svět měl 202 zemí. Žádná měsíční kontrola neselhala. Ve sledovaném panelu nevznikl meziroční skok populace ani reálného produktu na dvojnásobek či polovinu. [Roční výsledky zátěžového běhu](world-stress-2099.csv) jsou test vývoje jedné varianty světa. Po roce 2025 neměří historickou přesnost.

První běh odhalil dlouhodobý vliv původních hrubých měr porodnosti a úmrtnosti. Nově se po roce 2025 a po posledním dostupném pozorování každého ukazatele váha přesouvá k aktuálním věkovým skupinám. Výchozí věkové složení a vitální míry pocházejí z katalogů podle [UN World Population Prospects 2024](https://population.un.org/wpp/). Časová konstanta přechodu je 12 let. Přibližný podíl žen v součtu ročníků 15–49 let je 49 %. Počet dětí na ženu vychází z dostupnosti vzdělávání a zdravotní péče. Míra úmrtí je vážená podle počtů dětí, lidí v produktivním věku a seniorů. Koeficienty jsou odhady. Uvnitř zemí zůstávají místní rozdíly, důsledky konfliktů a účinky zásahů. Schéma nenařizuje cílový počet obyvatel.

| Výsledek | Původní běh | Po úpravě |
|---|---:|---:|
| Populace na konci 2049 | 11,23 mld. | 10,30 mld. |
| Nepokrytá poptávka po jídle 2049 | 3,62 % | 2,16 % |
| Populace na konci 2099 | 19,41 mld. | 11,92 mld. |
| Nepokrytá poptávka po jídle 2099 | 30,62 % | 10,35 % |

Roční přírůstek na konci běhu činil 13 498 348 lidí. Součet 170 698 145 narození po odečtení 157 198 689 běžných a 1 108 válečných úmrtí odpovídá změně světové populace. Dalším tématem je mimořádně rychlé oddlužování. V roce 2074 je medián poměru veřejného dluhu k produktu nulový, přitom část zemí má stále nedoplatky. Dlouhodobou úroveň dluhu, dostupnost jídla a odchylky zemí je potřeba posuzovat odděleně od správnosti účetních bilancí.
