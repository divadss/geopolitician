# Autonomní plánování armád ve World 2000

Plánovač používá stávající regiony, mise, bojové linie, služby, sklady a přepravní terminály. Hráč nevydává rozkazy. Strategický cíl nadále určuje válečná rada. Každá země má vlastní operační plán uložený v `DefenseState.Operations`. Starší uložené hry ho vytvoří při prvním kroku. Po zavření poslední relevantní fronty se plán odstraní.

## Rozhodování

| Oblast | Co se skutečně počítá |
| --- | --- |
| Mapa vlivu a zpravodajství | Vlastní přítomnost a odhad síly protivníka z posledního kontaktu se šíří do dvou sousedních regionů s útlumem. Kvalita služby a stáří přímého či spojeneckého hlášení určují váhu pozorování. Plánovač nečte polohy skrytých nepřátelských jednotek. |
| Hlavní a vedlejší dějiště | Utility AI řadí fronty podle obrany vlastního území, politického cíle, ekonomické hodnoty, tlaku a zásobování. Předchozí hlavní směr dostane menší bonus kvůli stabilitě. |
| Rozklad operací | Jednoduchá hierarchie úkolů HTN zkouší v pořadí stabilizaci zásob, shromáždění sil a podporu. Podle stavu vybírá obranu, postup nebo ústup. Plán se obnovuje po sedmi dnech, při změně front nebo naléhavém ústupu i dříve. |
| Strategická záloha | Omezené stromové hledání Monte Carlo s výběrem UCT porovnává 36 průchodů třemi týdny s podílem zálohy 25, 32 a 40 %. Hodnotí nedostatek sil a neočekávaný tlak ve zjednodušeném modelu. Neprovádí dopředné kroky skutečného světa. |
| Přidělování jednotek | Tok s minimálními náklady vybírá dostupné zdroje, respektuje plánované podíly, zbývající požadavky i financovanou přepravu. Zpětné hrany dovolují přerozdělení před vytvořením oddílů. Místní obránci nečerpají pochodovou kapacitu. |
| Podpora a ústup | Pozemní síly, letectvo a námořnictvo sdílejí rozpočet. Požadovaná podpora mění váhy přidělení. Při ústupu se prověřuje cesta domů a při více kolonách poslední kryje ostatní. |
| Rozšíření fronty | Navržený směr vyžaduje sousední území a samostatnou zásobovací trasu. O otevření rozhoduje též skutečná bojeschopnost, průběh války a jednání. Občanské konflikty a omezená bojiště mikrostátů mají vlastní pravidla. |

## Přesuny a zásobování

- Společné pole vzdáleností pro jeden cíl a druh mobility vzniká zpětným hledáním. Varianta D* Lite s nulovou heuristikou opravuje hodnoty po změně rezervací. Pole je dočasné pro plánované kolony. U již vydaného rozkazu se při uzavření cesty hledá nová trasa od poslední skutečné polohy.
- Kooperativní A* pracuje s regionem a časovým oknem čtrnácti dní. Na dlouhých přeshraničních cestách používá zjednodušenou hierarchii HPA* se státy jako oblastmi. Neprůchodný návrh se přepočítá na původním grafu. Metoda nezaručuje globálně nejlepší rozvrh všech pochodů.
- Předpokládané obsazení trasy se každý den znovu odvozuje z uložených cest. Skutečný postup omezuje propustnost regionu podle silnic, železnice, povrchu a poškození. Přesuny mohou použít až 40 % denní propustnosti. O spotřebovanou část se sníží kapacita pro zásoby.
- Druhá optimalizace toku vybírá sklady a zásobovací trasy. Přesně řeší přidělení mezi sklady a frontami v síti dostupných cest. Sdílené mezilehlé uzly se poté vypořádají poměrově s dalším kolem využití zbytku. Oprávnění platná pro jednu zemi se nepřenášejí na ostatní.
- Pochod může kombinovat pěší, silniční, železniční a námořní úseky. U konkrétních expedičních cílů mají vojáci a náklad vlastní čas příjezdu. Pokud lze využít přístavy na obou koncích, technika letecky přepraveného oddílu může přijet lodí. Do té doby se odpovídajícím způsobem sníží počty obrněných vozidel a děl. Technika je společný náklad, jednotlivá vozidla nemají vlastní trasu. Společná námořní operace si nadále drží jeden přepravní seznam pro celé předmostí.

Číselné váhy jsou pracovní parametry hry. Míru jejich shody s historií je třeba posuzovat odděleně od správnosti algoritmů.

## Ověření

Spusťte `dotnet build src/WorldSim.Cli -c Release` a `python3 scripts/ground-calibration.py --quick --jobs 3`. Soubor pro každý scénář obsahuje kromě údajů o bojích také počet revizí plánů (`reviews`), nejvyšší počet současně plánovaných front jedné země v dané válce (`peakOrders`), počet příkazů k ústupu při revizi (`withdrawals`) a osobodny čekání na techniku či průchod koridorem (`waitingForEquipment`, `queuedPersonnelDays`). Popis srovnávacích scénářů je v [metodice ztrát](ground-losses.md).

### Výsledky kontroly

[Souhrn dvanácti scénářů](army-planning.csv) používá počáteční stav 1. ledna 2000 a hodnotu generátoru 2000. Srovnávací základ zachycuje verzi po zavedení přepravy a před zavedením operačního plánování. Historické konflikty zde slouží jako kontrolní dvojice zemí, jejich historický průběh se nepředepisuje.

| Scénář | Nejvíc současně bojujících před změnou | Po změně | Dny pozemních bojů před změnou | Po změně |
| --- | ---: | ---: | ---: | ---: |
| Rusko proti Ukrajině | 41 547 | 55 995 | 228 | 186 |
| Indie proti Pákistánu, dlouhá varianta | 46 354 | 47 961 | 291 | 291 |
| USA proti Iráku, 45 dní | 21 540 | 22 544 | 7 | 9 |
| Rusko a Čína proti USA | 35 715 | 36 659 | 137 | 128 |

V rusko-ukrajinské variantě se dvě fronty překrývaly 38 dní. Jednotlivě bylo zaznamenáno 87 a 137 dní kontaktu, po odečtení souběhu tedy 186 kalendářních dní. Datum míru se nezměnilo. U velké zámořské války připadlo z 37 707 vojenských úmrtí na pozemní střety 1 866. V jiném běhu se stejnou dvojicí států a hodnotou generátoru 17 bylo do stého dne ověřeno 41 dní kontaktu na Severních Marianách.

Při opakování Falkland a 45denní invaze do Iráku se všechna původní pole výsledků JSON shodovala. Dodatečná měření ukázala na Falklandách 962 a u Iráku 20 934 osobodnů čekání na techniku. V těchto dvou případech nebylo zaznamenáno čekání na pozemní kapacitu. Omezení průchodu, změnu směru po uzavření cesty a podmínky ústupu proto kontrolují také samostatné testy.
