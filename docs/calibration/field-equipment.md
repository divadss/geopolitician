# Technika, posily a průběh bojů ve World 2000

Na tuto sérii navazuje [kontrola rozsahu zámořních operací](overseas-operations.md) s novými výsledky pro stejné výchozí podmínky.

## Rozsah a jednotky

Denní výpočet v hlavní hře používá pro každou stranu každého probíhajícího boje vlastní výkaz. Dávku techniky určuje země, formace, druh, technologická skupina a případná nákupní objednávka. Hra nevytváří objekty pro jednotlivá vozidla a žádné z rozhodnutí nevyžaduje příkaz hráče.

| Body návrhu | Co se počítá a kde |
|---|---|
| 1–10 | `ParticipationCalendar` společně vymezí podíly všech střetů. `FieldOperations.Equipment` rozdělí celé kusy mezi formace, odečte nevyložený náklad a rezervuje osádky. `FieldOperations.Transit` použije na pochodující oddíly jen zbývající podíl. |
| 11–25 | `FieldOperations.Combined` rozlišuje hlavní a lehké tanky, BVP, transportéry, průzkum, tři druhy děl, leteckou podporu a podpůrná vozidla. Dopravní letadla podporují letecký most a ošetření, průzkumná letadla pozorování. |
| 26–35 | Souhra závisí na výcviku, velení, zkušenostech, kompatibilitě a začleňování posil. Obrněná vozidla vyžadují krytí pěchotou. Potlačovací palba zpomaluje protivníka. Protibaterijní palba omezuje dělostřelectvo a zvyšuje jeho zranitelnost. |
| 36–45 | Regionální pokryv, členitost, zastavěnost, počasí, roční období, noční vidění, překážky a škody ovlivňují mobilitu, poruchy, průzkum a zásobování. Ženisté snižují účinek překážek při přechodu sektoru. |
| 46–57 | `CloseField` připisuje zásahy jen přítomné bojeschopné technice v sektorech s kontaktem. `SettleLand` uzavírá ztráty v registru původního vlastníka. Opuštěné kusy vyžadují prohlídku u nové armády. Části odepsaných kusů urychlí opravy. Ztráty osádek se účtují v regionu incidentu. |
| 58–67 | Místní zásoba je rozdělena na pěchotní, tankovou, dělostřeleckou, raketovou a leteckou munici. Sklady mají omezenou kapacitu. Tok ze zásobovací trasy a tok od skladu k jednotce omezují různé faktory. |
| 68–77 | `ServiceTechnology` vyhodnocuje stáří, modernizace, ochranu, senzory a výcvik. `AirCapabilities` a technická vyspělost ovlivňují průzkumné, útočné a FPV drony i rušení. Doktrína reaguje na průběh ofenzivy. |
| 78–87 | Velení přehodnocuje složení posil, naléhavost a potřebu přeskupení či doplnění zásob. Pěchota pomáhá udržet obydlené oblasti. Průzkum a velení ovlivňují koordinaci úderů. |
| 88–95 | `FieldEquipment.vue` zobrazuje stav jednotlivých účastníků na začátku dne, překážky, zásoby, čas příjezdu, graf ztrát a historii posil. Součty zahrnují jen načtené dny do zvoleného data. |

## Deset změn posil

1. Naléhavost roste při početní převaze protivníka, ztrátě pozic, izolaci, stresu a únavě.
2. Velikost mezery, přetížení a naléhavost určují, kdy odejde další oddíl. Krizový stav přerušuje běžný cyklus revize plánu.
3. Klidnější úsek může uvolnit odpočatý oddíl přes skutečně průchodnou trasu ve stejné válce. V místě zůstává krytí.
4. Spojenci sdílejí prostor a přepravní kapacitu. Žádost je rozdělena před kontrolou jejich vlastních rozpočtů.
5. Únava rozhoduje o vystřídání. Při návratu musí existovat cesta domů a při ohrožení je nutno zachovat obranu.
6. Část přítomných vojsk zůstává ve druhém sledu a může posílit kontakt. Je zahrnuta v celkovém počtu osob.
7. Naléhavost ovlivňuje důvěryhodnost čerstvých vlastních či sdílených hlášení.
8. Další vlnu omezují dostupné osoby, přepravní rozpočet, přístup, zásobování a místní kapacita. Počet současně cestujících oddílů už nemá číselný strop.
9. Při nedostatku vlastních sil se požadavek přepočte mezi oprávněné členy stejné koalice. Souhlas, financování a průchodnost jsou stále nutné.
10. Detail zobrazuje přicházející oddíly podle země a druhu přepravy. Při čekání na trasu či naložení zůstává termín otevřený.

## Kalibrační předpoklady

- Příděl je denní stav formace včetně dostupnosti osádky. Nové jednotky se postupně začleňují. Sklady a zálohy jsou skupinové, trvalé sériové číslo vozidla se nevede.
- Počet podpůrných vozidel vychází z aktivního personálu a provozuschopnosti. Výchozí poměry jsou jeden nákladní vůz na 32 osob, ženijní vozidlo na 520, vyprošťovací na 750 a mobilní komplet PVO na 1 800. Tyto poměry a koeficienty zranitelnosti jsou modelové předpoklady.
- Kompatibilita zjednodušuje standardy do domácí, převážně dovážené a dodatečně nakoupené výzbroje. Model nevede ráže jednotlivých nábojů. Místní zásoby používají typickou denní spotřebu, kapacity jsou 10, 7, 9, 5 a 6 dní podle druhu munice. Stav dronů je ukazatel dostupnosti schopnosti v intervalu 0–1.
- Lehká, střední a těžká oprava spotřebuje 1, 3 a 7 jednotek práce. Při plném zásobování a kvalifikaci vyžaduje jeden ukořistěný kus přibližně tři týdny kontrol. Výcvik a zkušenost osádky se evidují skupinově.
- U ztrát se eviduje událost, nikoli jedinečný kus. Stejný kus lze po opravě znovu poškodit. Poruchy jsou podmnožinou poškození. Ukořistěná technika je podmnožinou opuštěné. Počty v národních dílnách se nesčítají přes fronty.
- Ztráty v pozemním výkazu nezahrnují nezávislé letecké, námořní ani přepravní incidenty. Ty mají samostatné účetnictví. Vojenská úmrtí v celé válce zahrnují i tyto příčiny.

## Reprodukce

```sh
dotnet build WorldSim.slnx -c Release
python3 scripts/field-equipment.py --out .local/field-equipment --seed 17 --jobs 3
```

Každý běh používá nový svět, plný denní krok `WorldEngine.Advance`, shodné počáteční podmínky a řízené vyhlášení války v CLI. V sedmém konfliktu vstoupí do války s USA současně Rusko a Čína. Ostatní státy se rozhodují autonomně. Terénní dvojice mění jen vlastnosti bojiště při stejných výchozích armádách Indie a Pákistánu. Technologická dvojice používá Rusko a Ukrajinu s posunutým technologickým rokem leteckého boje a dronů. Ekonomiky, hranice, výzbroj a demografie zůstávají na výchozích hodnotách World 2000. Srovnání nepopisuje skutečný svět roku 2025.

Kontroly zahrnují společný limit národních zásob na všech frontách, nepřekročení počtu přítomných osádek a kusů, stav dílen, zásoby munice, denní součty sektorů, měsíční součty padlých, rozdíl mobility a dostupnost FPV. Výsledky jednoho semene slouží ke kontrole mechanismů a citlivosti. Samy nepostačují pro odvození pravděpodobnosti vítězství či historické přesnosti.

## Změny mezi běhy

První sestavení už používalo skutečně doručenou techniku. Při kontrole se ukázaly dvě další nesrovnalosti.

- Zvýšení počtu angažovaných vojáků stejné formace se vykazovalo jako příjezd. Po opravě vyžaduje příjezd doložený přechod z pochodu nebo přepravy. V průlivu u Tchaj-wanu klesl údaj za 120 dní z 205 477 na 12 254. Nezávislé sčítání v CLI po odečtení denních ztrát zaznamenalo 12 127 osob přivezených po moři.
- Intenzita snižovala délku kontaktu a současně znovu vstupovala do kvadratického výpočtu ztrát. Nově se expozice váží osobohodinami v jednotlivých sektorech. Roli hraje i délka nepřetržitého kontaktu, terén, krytí a možnost vyproštění. V běhu Rusko–Ukrajina bylo při stejných 81 dnech kontaktu místo 39 zničeno 144 kusů techniky. Jde o výsledek citlivostní zkoušky. Hodnota 144 nebyla cílem kalibrace.

### Série 17

[Stav před změnou](field-equipment-baseline.csv) a [výsledky po úpravách](field-equipment-results.csv) používají stejný horizont každé dvojice. Hlavních devět scénářů vyžaduje deset běhů, protože terén má dvě varianty a technologické srovnání znovu používá základní běh Rusko–Ukrajina. Jedenáctý běh prodlužuje scénář Iráku. Všech 101 700 porovnání souběžných přídělů s dostupnými skupinami techniky prošlo. Opakované kontroly téhož dne a skupiny v různých scénářích nejsou nezávislá pozorování.

| Scénář | Horizont ve dnech | Dny kontaktu | Pozemní úmrtí před / po | Zničeno | Poškozeno | Vojenská úmrtí celkem po |
|---|---:|---:|---:|---:|---:|---:|
| USA–Irák | 45 | 7 | 23 / 24 | 0 | 4 | 58 |
| Rusko–Ukrajina | 90 | 81 | 12 396 / 10 408 | 144 | 334 | 11 011 |
| Indie–Pákistán | 71 | 58 | 4 715 / 2 378 | 6 | 59 | 2 610 |
| Izrael–Libanon | 45 | 44 | 289 / 289 | 8 | 16 | 324 |
| KLDR–Jižní Korea | 60 | 47 | 754 / 419 | 8 | 19 | 707 |
| Čína–Tchaj-wan | 120 | 110 | 1 214 / 1 778 | 35 | 67 | 2 535 |
| Rusko a Čína–USA se spojenci | 180 | 143 | 7 517 / 6 917 | 89 | 213 | 15 567 |
| Otevřený terén | 71 | 58 | — / 3 100 | 10 | 76 | 3 348 |
| Členitý terén | 71 | 58 | — / 2 464 | 7 | 62 | 2 685 |
| Technologie roku 2025 | 90 | 81 | — / 9 976 | 146 | 329 | 10 512 |
| USA–Irák prodloužený běh | 83 | 45 | — / 218 | 5 | 23 | 430 |

### Jak číst rozdíly

V koaliční válce byly otevřeny až čtyři souběžné fronty. CLI po denním vypořádání zaznamenalo 137 740 pozemních, 99 884 leteckých a 45 151 námořních příchodů posil. Opakované cesty jedné jednotky se počítají opakovaně. Do přehledu `Arrivals` vstupují pouze příchody spárované s účastí v aktuálním polním výkazu před denním vypořádáním. Nejde tedy o stejnou populaci jako v přepravním přehledu. `Requests` je součet neuspokojených požadavků na pomoc za jednotlivé dny v osobodnech. `ReadyDays` a `TransitDays` jsou kusodny. `ConfirmedIncomingDays` jsou osobodny přesunů se známou dobou příjezdu.

Mobilita byla v otevřeném terénu 0,809 a v členitém 0,557. Výchozí armády jsou stejné mezi variantami, síly obou soupeřů se navzájem liší. Vyšší pohyblivost sama nezaručuje větší územní zisk. Průměrná dostupnost FPV se posunula z 0 na 0,259. Vyšší technologická úroveň nezvyšuje automaticky počet padlých.

### Meze historického srovnání

V [referenčních podkladech](ground-reference.csv) má invaze do Iráku roku 2003 za 45 dní 7 173 vojenských úmrtí a Kargil roku 1999 za 71 dní 1 172. V simulaci vyplouvají síly USA až po vyhlášení války. První výsadek 1 447 vojáků dorazil 9. února a pozemní stav USA dosáhl nejvýše 2 888 osob i v prodlouženém běhu. Chybí historické předchozí soustředění sil. U Indie a Pákistánu se naopak rozvinul rozsáhlejší konflikt s mnohem většími stavy než při omezeném střetu. Tyto rozdíly vyžadují při historické validaci kontrolu vstupního mandátu, předsunutých základen, dostupných přepravních kapacit a počátečního rozmístění. Globální koeficient úmrtí se kvůli nim nezvyšoval.

### Kontrolní série 42

[Kontrolní běhy](field-equipment-control.csv) používají stejný postup a jiné semeno. Reprodukce je možná příkazem `python3 scripts/field-equipment.py --out .local/field-control --seed 42 --jobs 3`. Dalších 88 808 kontrol přídělů na všech frontách prošlo. Součet za obě série činí 190 508 kontrol.

| Dvojice | Výsledek série 17 | Výsledek série 42 |
|---|---:|---:|
| Mobilita v otevřeném / členitém terénu | 0,809 / 0,557 | 0,805 / 0,552 |
| Pozemní úmrtí v otevřeném / členitém terénu | 3 100 / 2 464 | 4 536 / 2 481 |
| Dostupnost FPV při technologiích 2000 / 2025 | 0 / 0,259 | 0 / 0,253 |
| Pozemní úmrtí při technologiích 2000 / 2025 | 10 408 / 9 976 | 10 258 / 10 386 |
| Maximum souběžných front koaliční války | 4 | 2 |
| Osobodny v přímém kontaktu v koaliční válce | 5 607 075 | 1 046 804 |
| Pozemní úmrtí v koaliční válce | 6 917 | 629 |
| Všechna vojenská úmrtí v koaliční válce | 15 567 | 7 728 |

Rozdíl pohyblivosti podle terénu i dostupnosti dronů podle období se zopakoval. U počtu úmrtí při novější technologii se směr změny obrátil. Ve druhém běhu koaliční války nebyla 85 dní otevřena pozemní fronta, v prvním 37 dní. Skutečná účast v bojích proto vysvětluje část rozptylu ztrát. Obě války na konci 180. dne pokračovaly.
