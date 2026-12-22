# Rozsah nasazení ve World 2000

Navazuje na [rozsah války](war-scale.md). Rozhodování probíhá v denním kroku hry. Hráč armádám nevydává rozkazy. Diagnostika je přístupná přes `front-audit --losses`.

## Co se změnilo

| Body návrhu | Pravidlo | Co omezuje výsledek |
|---|---|---|
| 1–6 | Denní národní plán rozděluje dostupný stav podle protivníka, naléhavosti cíle, směru, intenzity, vyčerpání a počtu front. Spojené deklarace sdílejí rozpočet kampaně. | Domácí obrana, strategická rezerva, jiné mise a dostupnost velitelů. Přebývající nebo vyčerpaná kolona se vrací po dostupné trase. Převelení tedy zabere čas. |
| 7–12 | Při dlouhé krizi začíná soustředění sil. Každé dva týdny může přibýt další prostor, až čtyři. Příprava zahrnuje dílčí povolávání, vybavení, munici a zásoby. | Zahraniční prostor vyžaduje platnou dohodu i průchod. Při nízké připravenosti může autonomní eskalace počkat do 90 dnů od zahájení příprav. Ruční zahájení kontrolního scénáře zůstává okamžité. |
| 13–21 | Přesun je samostatný denní výdaj kapacity. Mechanizovaná kolona má vyšší nároky. Pro každou zásobovanou oblast se zvlášť rozvíjí dočasné zázemí. Při nedostatku degraduje. Dlouhodobá kapacita roste podle potřeby a rozvoje zázemí. | Skutečné náklady, propustnost cesty, souhlas hostitele, poškození terminálu, volná sedadla, dostupná plavidla, počasí a kapacita předmostí. Obsazené civilní terminály omezují civilní dopravu přes stávající evidenci rezervací. |
| 22–30 | Velké útvary se dělí na kolony s vlastní dobou cesty. Další vlny mohou využít jinou trasu. První linii střídá druhý sled, místní zálohy jsou oddělené od podpory. Velká vycvičená kohorta může vytvořit několik samostatných útvarů. | Nováčci doplní útvar až po příchodu ke stejné misi. Počty a vážená zkušenost se přenesou. Technika má vlastní nároky na přepravu. Ztráty velitelů omezují nasazení. |
| 31–35 | Udržování schválené operace a její doplňování vyžaduje schopnost pokračovat. U připraveného výsadku se souhlas váže na konkrétní pobřeží a iniciující stát. Po neúspěchu se přehodnotí jiné směry včetně jiného pobřeží. | Nový cíl potřebuje nový souhlas. Operační přestávka, absence kontaktu a vyjednané příměří mají samostatné důvody. |
| 36–37 | Využití rozpočtu a čtvrtletní žádost o dodatečné prostředky reagují na mobilizaci a důležitost války. Každý člen koalice má vlastní vyčerpání a rozhodnutí o účasti. | Příjmy, schvalovací proces, pracovní síla, výcvik a ztráty. |
| 38–46 | Denní výkaz a měsíční CSV ukazují požadavek, příděl, skutečné přiřazení, pohyb, role, volnou kapacitu, překážky a důvody absence kontaktu. | Jedna hlavní překážka na stát, válku a den. Při více omezeních jde o diagnostiku aktuální fáze, nikoli odhad účinku odstranění jednotlivých omezení. |

## Jak číst výsledky

Pracovní pásma požadavku před korekcemi v procentech aktivního stavu včetně povolaných záloh jsou incident 0,1–2, omezený pohraniční konflikt 1–8, výprava 2–12, regionální válka 10–30, velká válka 25–55, opotřebení 35–70, existenční ohrožení 50–85 a totální válka 65–90. Jsou to parametry modelu. Skutečné nasazení může být výrazně nižší. U mikrostátů rozhoduje fyzická kapacita oblasti a počet obránců. Při otevření scénáře se respektuje účast v již probíhající válce.

V [měsíčním srovnání](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/deployment-monthly.csv) jsou denní průměry za sledované dny. U dalších spojenců se zaznamenávají dny s přidělenými jednotkami. Sloupec `samples` uvádí počet pozorování. `Requested` je požadavek, `Allocated` je plánovaný příděl, `Assigned` jsou skutečné jednotky s misí. Každý den platí `Assigned = Waiting + Travelling + Front + Second + Reserve + Rear`. Zaokrouhlení průměrů může způsobit desetinné rozdíly. Část mužstva na cestě může být už naložená, zatímco zbytek čeká. `theatre` měří síly na místě, `ground` přítomné pozemní síly a `deployedPct` celkové nasazení všech složek v oblasti včetně týlu vzhledem k aktivnímu stavu. Denní kapacity jsou v přepravních ekvivalentech za celý stát. Nelze je sčítat mezi konflikty.

Pro [historické reference](field-strength.csv) je uveden odpovídající ukazatel a maximum v příslušném kalendářním měsíci scénáře, u prvního výsadku jeho první velikost. U soustředění před válkou jde o přibližné porovnání s prvním měsícem od vyhlášení. Britský výsadek v květnu a argentinské rozmístění v dubnu odpovídají třetímu a druhému kalendářnímu měsíci od března 1982. Pokud se první výsadek uskutečnil v jiném měsíci, měsíční porovnání zůstává prázdné. Pro srovnání bez ohledu na měsíc slouží [maxima celé kampaně](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/deployment-strength.csv). Chybějící údaje se nedoplňují interpolací. Výchozí svět, spojenci, technika a cíle odpovídají hře v roce 2000, historické události se nevynucují.

## Reprodukce

```sh
dotnet build src/WorldSim.Cli -c Release
python3 scripts/test-ground-calibration.py
python3 scripts/ground-calibration.py --quick --jobs 3 --out .local/forces --baseline docs/calibration/war-scale-results.csv
python3 scripts/ground-calibration.py --joint-seeds 42 17 81 22 --jobs 2 --out .local/forces-joint --baseline docs/calibration/war-scale-results.csv
python3 scripts/war-scale.py --out .local/forces/sensitivity.csv
```

[Výsledky](deployment-results.csv) a [rozklad změn](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/deployment-effects.csv) spojují obě dávky. [Historické ztráty](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/deployment-comparison.csv) srovnávají měřítko konfliktů. COW počítá vojenské ztráty na životech, u UCDP slouží jako přiblížení součet vojenských a přímých civilních úmrtí. Nepřímá úmrtí jsou samostatná.

## Co ukázalo ladění

V pilotní dávce vedlo současné otevření několika dopravních cest k předčasnému odjezdu dalších vln. Nyní je souběžná doprava podmíněná typem operace, připraveností trasy a skutečnou přepravní kapacitou. V kontrolním běhu Polska se 19. dubna 2000 přesouvala podpůrná jednotka o 11 211 lidech při limitu 4 752. Výjimka pro místní obránce se proto vztahuje jen na pozemní síly, které opravdu zůstávají na místě. Denní limit se vyhodnotí před změnou úrovně logistického zázemí. Při překročení limitu se generování měsíčního výkazu přeruší s chybou.

V hlavním běhu se oproti předchozí verzi zvýšil počet dnů pozemního kontaktu z 215 na 438, počet člověkodnů v kontaktu ze 4 288 860 na 6 684 824 a počet úmrtí na pozemních frontách z 2 319 na 3 744. Vojenská úmrtí celkem klesla z 30 463 na 26 979. U námořnictva klesla z 20 118 na 16 799. Síly měly kontakt v Pomořském vojvodství po 203 dnů a na Severních Marianách po 291 dnů. Po 56 dnů se bojovalo v obou oblastech současně. Obě obrany uspěly. Konflikt uzavřelo příměří s pozorovateli. Ze dnů bez pozemního kontaktu bylo 186 bez otevřené fronty, po dalších 159 dnů jedné ze stran chyběly dostupné síly.

Praktickým omezením zůstalo zásobování. Čína měla najednou v oblasti až 235 240 lidí, na pozemní frontě nejvýše 5 950. U USA byl nejčastějším zaznamenaným omezením dalšího nasazení limit dlouhodobého zásobování. Stávající námořní síly, posádky a mobilizované osoby nelze přičíst k počtu lidí na pozemní frontě.

### Odchylky od historických konfliktů

- Kargil za 71 dní vykazuje 1 307 vojenských úmrtí proti 1 172 v COW. V průběžném běhu po změně rozdělení sil to bylo 1 365, v předchozí verzi 1 199. Odchylka od zdroje tedy zůstává větší než před touto etapou.
- U Falkland dosáhl první britský výsadek 1 762 osob proti 4 000, maximum Argentiny na pozemní frontě vzrostlo z 1 889 na 2 887 proti více než 10 000. Čas a kapacita cesty jsou podstatné i při volné národní rezervě.
- U Iráku dosáhly USA během prvních 45 dnů maxima 25 479 lidí v oblasti oproti dřívějším 21 821. Referenční hodnota přes 340 000 zahrnuje i předchozí přípravu. Stejně tak u Ukrajiny kleslo maximum ruských sil ze 137 063 na 119 149 proti 150–190 tisícům soustředěným před útokem. U tří dalších záznamů se příslušný historický spojenec v modelu neúčastnil.
- Všechny čtyři dostupné dvojice pro srovnání velikosti sil jsou pod historickými hodnotami. Zvláště v případech dlouhých opotřebovacích válek se liší i počet dnů bojů. Válka Iráku a Íránu v modelu skončila v prosinci prvního roku. Změny samotného počtu vojáků nedokážou vyrovnat rozdíl oproti osmileté válce. Pro přesnější historickou kontrolu by pomohl samostatný soubor dat o počátečním rozmístění, povolených základnách a politických cílech jednotlivých koalic.

## Rusko a Čína proti USA

Výchozí svět začíná 1. ledna 2000. Rusko vyhlašuje válku USA a Čína vstupuje na ruské straně před prvním krokem. Reakce dalších účastníků řídí hra. Horní mez běhu je 1 096 dnů, po dohodě se sleduje ještě sedm dnů pro uzavření účtů. Počet dnů do dohody je rozdíl kalendářních dat. Dny pozemního kontaktu se počítají jen jednou i při bojích na více frontách.

| Seed | Dohoda | Dnů do dohody nebo konce | Dny bojů | Pozemní kontakt | Padlí na frontách | Vojenská úmrtí celkem | Přímá civilní | Nepřímá civilní |
|---|---|---|---|---|---|---|---|---|
| 2000 | 2002-02-23 | 784 | 538 | 438 | 3 744 | 26 979 | 383 | 1 149 |
| 17 | 2001-09-22 | 630 | 361 | 172 | 516 | 22 854 | 188 | 845 |
| 22 | 2002-01-26 | 756 | 446 | 258 | 3 716 | 27 772 | 379 | 1 093 |
| 42 | 2001-08-25 | 602 | 379 | 304 | 4 297 | 24 514 | 303 | 603 |
| 81 | 2001-12-22 | 721 | 495 | 397 | 6 377 | 24 385 | 386 | 934 |

### Hlavní běh se seedem 2000

| Země | Vojenská úmrtí | Ranění vojáci | Maximum v oblasti | Maximum u pozemních front | Maximum v první linii |
|---|---|---|---|---|---|
| Rusko | 11 299 | 22 951 | 93 334 | 35 161 | 13 281 |
| Čína | 9 899 | 13 833 | 235 240 | 5 950 | 1 460 |
| USA | 3 768 | 6 409 | 134 848 | 11 902 | 6 390 |

Čína z koalice vystoupila 1. prosince 2001. Pro měsíce po jejím odchodu nejsou vykazovány žádné čínské jednotky. Průměrná síla v kontaktu za bojový den klesla z 19 948 na 15 262 lidí. Zvýšení pozemních ztrát tedy souvisí hlavně s delším trváním bojů.

V pěti variantách se medián počtu dnů pozemního kontaktu zvýšil ze 170 na 304 a medián počtu padlých na frontách z 1 833 na 3 744. Medián vojenských úmrtí celkem klesl z 27 614 na 24 514. Série ověřuje citlivost na počáteční hodnotu generátoru. Pět běhů nestačí pro určení pravděpodobnosti skutečného výsledku války.

Maxima nastávají v různých dnech. Celkové ztráty zahrnují i další členy koalic. Počty raněných vyjadřují případy během války. Úmrtí na následky zranění jsou už zahrnuta v celkových úmrtích.

### Průměrná přítomnost v oblasti a v první linii

V každém poli je průměrný denní počet přítomných v celé oblasti a za lomítkem počet přímo v první linii. Závěrečné období může být kratší.

| Měsíce války | Rusko | Čína | USA |
|---|---|---|---|
| 1–3 | 36 238 / 0 | 90 908 / 0 | 64 078 / 0 |
| 4–6 | 47 573 / 3 301 | 187 189 / 0 | 113 399 / 0 |
| 7–9 | 46 760 / 6 308 | 210 915 / 0 | 113 354 / 0 |
| 10–12 | 50 133 / 2 452 | 224 276 / 0 | 112 612 / 0 |
| 13–15 | 51 556 / 3 928 | 225 134 / 775 | 112 252 / 1 930 |
| 16–18 | 49 330 / 2 382 | 222 816 / 1 266 | 128 470 / 4 129 |
| 19–21 | 82 098 / 1 214 | 223 090 / 1 386 | 134 258 / 5 906 |
| 22–24 | 90 513 / 688 | 235 013 / 1 038 | 123 122 / 2 930 |
| 25–26 | 92 785 / 0 | — | 110 862 / 0 |
