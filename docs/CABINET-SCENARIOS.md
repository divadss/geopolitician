# Rozhodování vlád v plném světě

Pro každý běh vznikne samostatný svět se 198 zeměmi. Od první uzávěrky (1. února 2000) běží všechny denní kroky včetně politiky, hospodářství a konfliktů. Stejné semeno a výběr zemí umožňují porovnat varianty. Změny rozhodnutí mohou změnit i další vývoj světa.

## Opakování

Z kořene repozitáře po sestavení v režimu Release lze provést všech 14 běhů. Druhý příkaz jen zkontroluje již uložené výstupy.

```sh
dotnet build WorldSim.slnx -c Release
python3 scripts/cabinet-scenarios.py --seeds 42 2026 --jobs 2
python3 scripts/cabinet-scenarios.py --seeds 42 2026 --read
```

Soubory JSON najdeš v `.local/cabinet-scenarios`. Jediný běh lze zopakovat například příkazem `dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll cabinet-scenarios data/scenarios/00-world.json stress 42`. Kontrola ověřuje i délku běhu, počty zemí a mandátů, opakování pokynů a shodu sledovaných zemí při porovnání správy. Navíc ověřuje, že konflikt skutečně začal a u konferencí se zapojilo dvacet vlád a alespoň jeden závazek byl v plné výši uhrazen.

## Samostatné porovnání vyjednávacích mandátů

```sh
python3 scripts/cabinet-scenarios.py --social-pair --seeds 42 --jobs 2
python3 scripts/cabinet-scenarios.py --social-pair --seeds 42 --read
```

Obě varianty sledují stejné výchozí vlády po tři roky. V `away` mají strategii bez samostatného vyjednávacího mandátu. V `social` dostane každá vláda navíc pravidla pro vnitro, automatiku pro zahraničí a mandát na 730 dní. Horní hranicí pracovního ústupku je 6 % mzdy nebo šest dnů volna na dva roky, veřejný rozpočet omezuje strop 4 ‰ měsíční produkce. Investiční filtr připouští 2 až 4 ‰ po dobu nejvýše šesti měsíců. Po úvodních pokynech už skript nezasahuje.

Sloupce `disputes` a `settled` počítají pracovní spory projednávané sledovanými kabinety a jejich přijaté dohody. Ostatní údaje zahrnují celý svět. `strikes` počítá počátky odvětvových stávek, `agreements` podpisy smluv, `general_months` a `movement_months` měsíce jednotlivých zemí s generální stávkou nebo organizovaným hnutím. Výsledky projektů zachycují uzavřené záznamy v historii zemí na konci běhu. Průběh se může lišit i následkem jiné volby resortních pravidel. Jeden pár slouží k funkční kontrole.

### Kontrolní běh se semenem 42

Oba světy dokončily 1 096 dní a v obou zůstalo deset původních kabinetů. Kontrola nezachytila duplicitní provedení pokynu. V obou bězích se odbory vyhodnotily ve všech 198 zemích ve všech 36 měsících.

| Varianta | Spory kabinetů | Z toho dohody | Začátky stávek ve světě | Měsíce s generální stávkou | Podpisy smluv ve světě |
| --- | ---: | ---: | ---: | ---: | ---: |
| Bez mandátu | 5 | 0 | 201 | 11 | 37 |
| S mandátem | 3 | 3 | 194 | 13 | 38 |

Bez mandátu čtyřem sporům vypršela lhůta a jeden skončil s vládou. Světy se postupně rozešly, takže nejde o srovnání pěti totožných sporů. V obou světech skončila jedna kandidatura neúspěchem ve výběru, jeden projekt uspěl a pět projektů selhalo. Souhrn slučuje selhání financování i nízkou kvalitu. Delší cykly včetně olympijských her přesahují délku běhu.

## Nastavení

Výběr zahrnuje deset dostupných zemí s nejnižší a deset s nejvyšší politickou soutěží. Vlády začínají se stejnými váhami priorit (ekonomika 35, obrana 15, domácnosti 25, stabilita 15, diplomacie 10), ochotou riskovat 45 ze 100 a hranicí dluhu 90 % ročního produktu. Na každou vládu připadají dva úvodní pokyny. Po skončení mandátu se další hráč nedosazuje.

| Scénář | Roky | Postup |
| --- | ---: | --- |
| 76 · Nepřítomnost (`away`) | 3 | Po úvodních pokynech už žádný hráč nezasahuje. |
| 77 · Souběh krizí (`stress`) | 2 | Mezi 20 vládami jsou i Indie a Pákistán. V testu se zahájí válka, zvýší dvě ceny paliv a následující měsíc přijde bankovní šok. Délka války ani dopad na ekonomiku nejsou předepsané. |
| 78 · Režimy (`regimes`) | 5 | Obě skupiny dostanou stejnou sadu pokynů pro recesi. Porovnává se podpora, produkce a změna vládního období. |
| 79 · Konference (`summit`) | 3 | Dostupné vlády jednají každý měsíc ve trojicích. Střídají usnesení, společnou pomoc, investice a podporu obrany. Každé třetí kolo vychází z pořadí vlád, v ostatních se hledají dvojice přispěvatelů s vyšší volnou hotovostí. Účastníci hlasují pro i při nedostatku peněz. Domácí schvalování i platby probíhají běžnou cestou. |
| 80 · Způsob správy | 5 | Ve variantě `active` skript jednou měsíčně reaguje na nejurgentnější případ, dovolí-li to politický kapitál. V `auto` po nastavení pracuje jen kabinet. V `control` zůstává stejných 20 zemí od začátku v režii simulace. |

Do hry se nepřenášejí žádné testovací šoky ani předem určené odpovědi. Skriptované reakce zastupují hráče. Výsledky vypovídají o těchto konkrétních postupech a dvou semenech.

## Výsledky před přidáním odvětvových dohod

Podání a provedení se vztahují k pokynům kabinetu. U případů rady jsou uvedeny celkový počet, počet automatických odpovědí, propadlé lhůty, případy přerušené koncem mandátu a otevřené věci na konci běhu. Odpověď může být později zamítnuta. Počet zbývajících mandátů sleduje původní hráčské funkce, změna držitele sama o sobě neznamená pád režimu.

| Varianta | Semeno | Dny | Mandáty | Podáno | Provedeno | Případy | Automaticky | Propadlo | Konec mandátu | Otevřeno |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| away | 42 | 1096 | 10 | 65 | 64 | 64 | 35 | 21 | 7 | 1 |
| away | 2026 | 1096 | 12 | 83 | 83 | 98 | 43 | 45 | 7 | 3 |
| stress | 42 | 731 | 13 | 82 | 81 | 75 | 47 | 22 | 4 | 3 |
| stress | 2026 | 731 | 15 | 94 | 94 | 101 | 54 | 39 | 5 | 3 |
| regimes | 42 | 1827 | 9 | 78 | 77 | 80 | 42 | 30 | 8 | 0 |
| regimes | 2026 | 1827 | 11 | 101 | 101 | 138 | 55 | 73 | 7 | 3 |
| summit | 42 | 1096 | 10 | 65 | 64 | 64 | 35 | 21 | 7 | 1 |
| summit | 2026 | 1096 | 12 | 83 | 83 | 98 | 43 | 45 | 7 | 3 |
| active | 42 | 1827 | 9 | 79 | 78 | 101 | 19 | 4 | 8 | 0 |
| active | 2026 | 1827 | 11 | 97 | 97 | 161 | 23 | 39 | 3 | 3 |
| auto | 42 | 1827 | 9 | 74 | 73 | 79 | 41 | 30 | 8 | 0 |
| auto | 2026 | 1827 | 11 | 97 | 97 | 138 | 57 | 70 | 8 | 3 |
| control | 42 | 1827 | — | 0 | 0 | 0 | 0 | 0 | 0 | 0 |
| control | 2026 | 1827 | — | 0 | 0 | 0 | 0 | 0 | 0 | 0 |

Nedostatek znamená měsíc v jedné ze sledovaných zemí s pokrytím poptávky po jídle pod 85 % nebo po elektřině pod 80 %. Pokles produkce označuje měsíce, kdy nominální produkce v USD klesla o více než 3 % proti výchozí hodnotě. Ukazatel reaguje také na kurz a ceny. Čas v milisekundách měří výpočet jednoho herního dne včetně měsíčních uzávěrek. Souběžně běžely až čtyři světy, část času i sestavení a testy. Časy slouží k posouzení provozní rezervy při rychlosti čtvrt roku za reálný den.

| Varianta | Semeno | Nedostatek | Pokles produkce | Průměr na krok (ms) | 95. percentil (ms) |
| --- | ---: | ---: | ---: | ---: | ---: |
| away | 42 | 19 | 95 | 672 | 1285 |
| away | 2026 | 33 | 102 | 454 | 1151 |
| stress | 42 | 13 | 86 | 797 | 2695 |
| stress | 2026 | 19 | 100 | 866 | 1807 |
| regimes | 42 | 22 | 142 | 304 | 666 |
| regimes | 2026 | 41 | 152 | 296 | 544 |
| summit | 42 | 19 | 95 | 735 | 1302 |
| summit | 2026 | 33 | 102 | 745 | 1075 |
| active | 42 | 22 | 139 | 365 | 786 |
| active | 2026 | 41 | 146 | 644 | 1229 |
| auto | 42 | 22 | 139 | 297 | 548 |
| auto | 2026 | 41 | 146 | 464 | 1065 |
| control | 42 | 22 | 140 | 516 | 1056 |
| control | 2026 | 41 | 153 | 396 | 930 |

## Kontrola scénářů

Celkem proběhlo 20 462 denních kroků. Z 998 jednotlivých podání se u 992 do konce sledování potvrdilo provedení. Zbývajících šest do provedených nezapočítáváme. U stejné vlády se stejný pokyn se stejným cílem neopakoval v intervalu kratším než 30 dní ani jednou. U 1 197 případů rady podal kabinet 494 odpovědí z vlastní iniciativy.

### Nepřítomnost a zátěž

Za tři roky bez dalšího zásahu bylo v součtu obou běhů provedeno 147 ze 148 podání kabinetů. Z 66 propadlých případů rady připadá 37 na stávky. Ústupek je omezen disponibilní hotovostí, rozpočtem resortu, zadlužením a ochotou vlády riskovat. Samotné vypršení lhůty neidentifikuje konkrétní překážku. Dalších 14 případů ukončených ztrátou mandátu je v tabulce zvlášť.

V zátěžovém scénáři válka trvala 248 a 339 dní. Rady reagovaly na všech 13 válečných případů, šest v prvním a sedm ve druhém běhu. V měsíčních odečtech se souběh více programů pomoci sám nevyskytl. Nezávislé vypršení a zachování druhého programu proto ověřuje cílený test `OfflineReliefMaturesIndependentlyAndPreservesTheOtherProgramme`.

### Politická soutěž

| Semeno | Průměrná soutěž na začátku | Změna podpory (p. b.) | Změna souhrnné produkce v USD | Země se změnou období |
| ---: | ---: | ---: | ---: | ---: |
| 42 | 5,38 | +0,10 | +35,28 % | 3 z 10 |
| 42 | 89,22 | +2,42 | +18,22 % | 8 z 10 |
| 2026 | 5,38 | −0,34 | +34,18 % | 1 z 10 |
| 2026 | 89,22 | +2,55 | +18,54 % | 8 z 10 |

Složení ekonomik i počáteční podmínky se liší. Samotný rozdíl mezi řádky neudává účinek politického uspořádání. Změna období znamená, že identifikátor vládního období na konci je jiný než na začátku.

Při řešení ministerské krize dříve propadlo rozhodnutí o výměně nestraníka při dohledávání strany. Opravená výměna používá stejný výběr nestraníků jako sestavení vlády. V původním běhu se semenem 42 se zrušilo 17 odpovědí, v konečném žádná.

V sadě pro recesi blokoval i neaktivní pokyn pro zdravotnictví odpovědi rady na recesi a nedostatek. Po zohlednění skutečného splnění podmínky klesl počet propadlých případů ze 45 na 30 a ze 100 na 73. Po změně se zopakovaly oba běhy s touto sadou. U ostatních variant pravidlo pro přednostní financování zdravotnictví nastavené nebylo.

### Konference

| Semeno | Vlády | Návrhy | Zamítnuto doma | Bez krytí | Splněno včetně usnesení | S platbou | Zaplaceno celé | Porušeno |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 42 | 20 | 159 | 40 | 78 | 39 | 3 | 1 | 2 |
| 2026 | 20 | 183 | 53 | 86 | 42 | 3 | 1 | 2 |

Sloupce s platbami se překrývají s konečnými stavy. U každého semene jedna dohoda dospěla k úplnému zaplacení a dvě po první platbě k porušení. I při jednomyslném hlasování omezily většinu finančních návrhů domácí schvalování a chráněná hotovost. Výsledky nelze přenášet na četnost úspěšných dohod mezi skutečnými hráči.

V původním pokusu s pevnými trojicemi a semenem 2026 skončilo 86 ze 183 návrhů porušením. Při jinak stejném opakování po kontrole první platby jich bylo 89 zastaveno pro nedostatek peněz, 56 zamítnuto a 38 splněno. Žádná dohoda při tomto opakování neskončila porušením. Konečný test v tabulce navíc mění složení skupin podle dostupné hotovosti. Trest za pozdější nezaplacení nese jen odpovědná vláda. Přijetí pomoci ani nezávazná usnesení nezvyšují spolehlivost.

### Způsob správy

Při měsíční odpovědi hráče propadly 4 ze 101 a 39 ze 161 případů rady. Při delegaci to bylo 30 ze 79 a 70 ze 138. Hráčská volba může otevřít další jednání, proto se počty případů mezi variantami liší. V obou variantách zůstalo podle semene 9 nebo 11 mandátů. Počet měsíců s nedostatkem se ani u jednoho semene mezi třemi způsoby správy nelišil. U obou kontrolních světů byly všechny společné vykazované ukazatele kromě časů shodné s předchozím během téhož semene.

Dvě semena dobře odhalila chyby v rozhodování. Pro odhad dlouhodobé úspěšnosti konkrétní politiky nebo pro vyčíslení výhody pravidelného přihlašování je vzorek malý.
