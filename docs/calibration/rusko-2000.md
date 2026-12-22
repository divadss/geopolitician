# Rusko a srovnatelné ekonomiky ve World 2000

Výchozí atlas obsahuje 84 ruských ploch včetně malého ostrova. Hranice odpovídají herní mapě. Regionální řady jsou přepočtené na srovnatelné území, některé tehdejší federální subjekty jsou proto sloučené.

## Vstupy a rozhodnutí

| Oblast | Zapojení do hry | Omezení |
|---|---|---|
| Geografie | RU-MOS označuje ve stávající geometrii město Moskvu, RU-MOW okolní oblast. Finanční specializace patří městu. Altajský kraj a republika mají odlišné názvy. Korsakov a jeho tři vývozní vazby jsou na Sachalinu. | Kvůli uloženým hrám zůstala ID polygonů beze změny. Odlišili jsme i město a oblast u Kyjeva a Almaty. |
| Regionální produkt | [Characteristics of Russian Regions](https://www.kaggle.com/datasets/valentinateslenko/characteristics-of-russian-regions), sloupec vrp za rok 2000, miliony RUB. Poměry 81 oblastí rozdělují národní objem výroby po odečtení nepokrytých oblastí. | Dvě položky nesou název Rostov. Používáme jen řádek odpovídající rozloze. Dagestán, Čečensko a ostrov zůstávají odhadem. |
| Pracovní síla | Počty zaměstnaných v tisících (occ) vůči obyvatelstvu dávají relativní váhy v rozmezí 0,30 až 0,75. Po přepočtu zůstává pracovní síla i nezaměstnanost na národním základu. | Jde o aproximaci ekonomické aktivity. Rychlost návratu do zaměstnání po krizi je modelový parametr odlišný pro tři skupiny transformačních ekonomik. Při nedostatku energie se návrat zpomaluje. |
| Porodnost a úmrtnost | [Russian Demography](https://www.kaggle.com/datasets/dwdkills/russian-demography), roční počty na tisíc obyvatel pro 82 oblastí, urbanizace jako místní základ před vyrovnáním na národní průměr. | Bez srovnatelné sazby pro Čečensko a ostrov. Krym a Sevastopol nejsou součástí ruských dat pro rok 2000. |
| Migrace | Národní řada včetně hodnoty +1 358 944 zůstává v historických datech. V roce sčítání 2002 je odhad čistého toku +258 209, průměr let 2001 a 2003. | Oddělení statistické úpravy je odhad. Skutečné přesuny ve hře podléhají dostupným trasám, bydlení a kapacitě cílových zemí. |
| Zemědělství | Rozdělení národní úrody podle oblasti, polohy a urbanizace. Sklizeň přichází od července do září. Domácí dodavatelé se řadí podle objemu přebytku a oblasti s nízkou úrodou mohou průběžně doplnit zásoby. | Relativní váhy 0,08 až 1,85 a počet 16 dodavatelů jsou odhady. Celkový objem se normalizuje, zůstává jedna jednotka jídla. |
| Výroba elektřiny | Váhy pro osm technologií prostorově rozdělují výchozí národní mix. Výroba prochází běžným modelem sítě. | Poloha a poměry výkonů jsou aproximace, zejména u tepelných zdrojů. Nejde o měření výroby jednotlivých elektráren. |
| Těžební příjmy | Měsíční těžba krát modelová cena. Orientační sazby jsou 9 % u ropy, 6,5 % u plynu a 3 % u uhlí. Výběr omezuje zisk a správa daní. Odvody se účtují spolu s ostatními podnikovými daněmi od druhé uzávěrky. | Rozdělení základu podle výroby s trojitou vahou těžební specializace. Rafinace a výroba elektřiny nenesou další těžební daň. |
| Stabilizační fondy | Rusko od roku 2004, Kazachstán a Ázerbájdžán od roku 2001, dále Norsko, Kuvajt, SAE a Omán. Po doplacení závazků se část přebytku ukládá do likvidní rezervy místo splácení jistiny. | Podíl 45 až 75 % z vybrané těžební daně nad 2 % příjmů je odhad. Fond je součástí hotovosti. Schodek jej může vyčerpat. Samotné založení nezaručuje vklad. |
| Vyrovnání rozpočtů | Vnitrostátní rozpočet služeb přihlíží k přítomným obyvatelům, odlehlosti a nezaměstnanosti. Součet změn po měnovém přepočtu je nulový. | Odhadovaná váha vyrovnání 26 % v Rusku a 16 % v dalších zapojených zemích. |
| Závislost na odvětví | Změny objednávek a ztráty v těžbě, hutnictví a automobilovém průmyslu ovlivňují místní nábor i v části Kanady, USA, Brazílie, Austrálie a Kazachstánu. | Závislost měst na jednom zaměstnavateli zastupuje regionální expozice 24 až 38 %. Samostatné podnikové účetnictví jednotlivých měst chybí. |
| Odlehlé oblasti | Řídké osídlení ve vyšších zeměpisných šířkách a předchozí úbytek obyvatel zvyšují motivaci k přesunu uvnitř velkých ekonomik. | Odhad odlehlosti podle hustoty a zeměpisné šířky. Přesun vyžaduje místo v cíli. |
| Důchody | [SSA, Rusko](https://www.ssa.gov/policy/docs/progdesc/ssptw/2002-2003/europe/russia.html), v roce 2000 muži 60 a ženy 55 let. Změny průměrného věku proti zahájení scénáře se promítají do pracovní síly i počtu příjemců. | Pohlaví mají stejnou váhu. Harmonogramy reforem u vybraných států jsou po ročnících zjednodušené. Bez profilu se použije 65 let. |
| Volby | Kandidáti první přímé volby pocházejí z datované kandidátky. Úřadující prezident Ruska na začátku zastupuje odstoupivšího prezidenta. Zvolení se počítá jako první mandát. Při absenci většiny následuje druhé kolo. | [IFES](https://www.ifes.org/publications/parliamentary-and-presidential-elections-russia-1999-2000-technical-assessment), herní odstup 21 dní. Váhy kandidátů reagují na podporu vlády. Další volby se řídí vývojem hry. |
| Oživení HDP | Po předchozí recesi se v ekonomikách s čistým vývozem ropy a volnými úsporami přesouvá část dočasného oživení do růstu výrobního potenciálu. | Příspěvek k potenciálnímu růstu nejvýše 2,4 procentního bodu před postupným odezněním výchozí kalibrace. |

## Reprodukce

Po případné obnově základních katalogů regionů, HDP, porodnosti a energetiky spusťte `python3 scripts/prepare-russia-2000.py`. Pro offline opakování přijímá skript jako argument adresář s archivy `economy.zip` a `demog.zip` z výše odkazovaných sad. Skript kontroluje mapování polygonů, počet záznamů a zachování ostatních zemí.

[Porovnání všech 198 zemí](rusko-2004.csv) používá stejné historické reference jako [předchozí kontrola](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/uganda-2004.csv). Každá verze se počítá třikrát příkazem `audit-all data/scenarios/00-world.json 1827 SEED` se semeny 2000, 2001 a 2002. Základ před změnou odpovídá commitu `12fa596`. Sloupce před a po jsou průměry tří běhů. Reálný HDP a střední stav populace porovnávají rok 2004 s rokem 2000 na srovnatelném území. Nezaměstnanost a nepokrytá potřeba jídla se týkají roku 2004, zásoby konce roku v měsících spotřeby. Prázdná reference se do odchylky nezahrnuje.

## Výsledek kalibrace

| Rusko | Před změnou | Po změně | Historická hodnota |
|---|---:|---:|---:|
| Růst reálného HDP (%) | 34,166 | 30,784 | 26,574 |
| Změna populace (%) | -1,111 | -1,662 | -1,726 |
| Nezaměstnanost (%) | 12,024 | 7,350 | 7,763 |

Průměrná absolutní odchylka v procentních bodech před změnou a po ní. Každá země má stejnou váhu.

| Skupina | Růst HDP | Změna populace | Nezaměstnanost |
|---|---:|---:|---:|
| 15 bývalých svazových republik | 11,184 → 10,036 | 0,779 → 0,710 | 2,821 → 0,987 |
| Celý panel s dostupnou referencí | 11,100 → 11,038 | 0,363 → 0,395 | 1,912 → 1,758 |

Počet dostupných historických srovnání v celém panelu je 195, 197, 182 v pořadí sloupců. Tři pětileté běhy představují kontrolu citlivosti. Stejné období sloužilo pro ladění koeficientů, takže nejde o nezávislou validaci mimo vzorek.

Ruské HDP je stále příliš citlivé na události. V jednotlivých bězích činil růst 26,66 %, 32,01 % a 33,68 %. Po úpravě migrace se populační odchylka zmenšila v postsovětské skupině, ale zvětšila napříč zeměmi. Vyrovnání světových toků má po odstranění zlomu v ruské řadě v roce 2002 méně míst pro příchozí. Například při semenu 2000 se saldo Marshallových ostrovů v tomto roce změnilo z −1 208 na −1 022 osob a Samoy z −3 243 na −2 728. Změnu nelze vykládat jako přímou migraci z těchto ostrovů do Ruska. Jde o omezení společného párování zbytkových toků, které zachovává světovou populaci. K přesnější kalibraci by pomohla srovnatelná matice migračních koridorů pro rok 2002.
