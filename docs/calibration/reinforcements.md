# Posily a věrohodnost počtu padlých

Další úpravy dopravy, příměří a zdravotní péče zachycuje [nové srovnání](campaign-depth.md).

## Co měříme

Ve scénáři World 2000 porovnáváme 16 dvojic běhů před úpravou a po ní. Každá dvojice má stejné země, horizont i počáteční hodnotu generátoru. [Základ](reinforcement-baseline.csv) pochází z [předchozí kalibrace](combat-duration.md). [Rozklad změny](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/reinforcement-effects.csv) a [průběh po úpravě](reinforcement-results.csv) uvádějí všechny dvojice včetně zhoršení. Pro krátký i dlouhý běh Indie proti Pákistánu je stejných prvních 71 dní. Nejde o dvě nezávislá pozorování.

Počet padlých na pozemních frontách lze při nenulovém kontaktu rozložit na součin tří veličin.

1. Dny s bojem na alespoň jednom úseku. Souběžné fronty počítáme jednou.
2. Průměrný denní počet přímo zapojených vojáků obou stran na úsecích s nenulovou délkou boje. Osoboden se započítá i při střetu kratším než 24 hodin.
3. Počet hlášených pozemních úmrtí na osoboden. Tento poměr zahrnuje i dopady intenzity bojů, složení sil, ošetření a pozdějších úmrtí na zranění.

Příspěvky v počtech padlých jsou průměry přes všech šest pořadí postupné výměny veličin. Před zaokrouhlením dávají přesně rozdíl pozemních úmrtí. Při nulovém kontaktu v jednom z běhů necháváme příspěvky prázdné. Rozklad je účetní. Samotná změna poměru úmrtí na osoboden nedokazuje změnu parametru smrtnosti.

## Změny simulace

- Bojové ztráty a dezerce se rozdělují poměrně mezi přítomné jednotky příslušného střetu. Zaokrouhlení využívá deterministický posun. Pochodující jednotky a oddíly jiného boje se z tohoto rozdělení vynechávají.
- Při trvajícím mandátu lze za války dokončit výcvik dříve povolaných záloh a zařadit uzdravené. Nové povolávací rozkazy vyžadují oprávněnou vládu.
- Ze stejné základny mohou postupně vyrazit další oddíly. Plánovač odečte již přidělené síly, domácí rezervu a využitou regionální kapacitu. Při výpadku zásobování posily pozastaví. Slučování kompatibilních oddílů v cíli zachovává počty a váží únavu i zkušenosti velikostí oddílů.
- Přínos zavedených zásobovacích tras narůstá plynule. Při přetížení může po polovině lhůty pro stažení odejít část oddílu, pokud má cestu domů. Model cílí na pokrytí o deset procentních bodů nad minimem, nejvýše 100 %. Při trvajícím nedostatku se dál uplatní pravidlo úplného stažení.
- Pokud zahajující strana velké války zajistila vlastní pohraničí a její cíl trvá, může při měsíční kontrole 14 až 60 dní poté otevřít sousední dostupnou frontu. Vyžaduje to mimo jiné platné oprávnění, podporu, zásobovací trasu a nepřítomnost příměří. Hráč armádám nevydává pokyny.

Prahy jsou předpoklady simulace. Koeficienty ztrát se v tomto kroku nezvyšovaly.

## Reprodukce

```sh
dotnet build src/WorldSim.Cli -c Release
python3 scripts/test-ground-calibration.py
python3 scripts/ground-calibration.py --quick --jobs 3 --out .local/relief --baseline docs/calibration/reinforcement-baseline.csv
python3 scripts/ground-calibration.py --joint-seeds 42 17 81 22 --jobs 2 --out .local/relief-joint --baseline docs/calibration/reinforcement-baseline.csv
```

Obě dávky vytvoří `summary.csv` a `effects.csv`. V uložených tabulkách následuje druhá dávka za první bez opakování hlavičky. Měsíční snímky v JSON ukazují obě hlavní země a účastníky místních front. Celková vojenská úmrtí zahrnují i ostatní spojence. `reinforcements` sčítá zachycené příchody pozemních posil po prvním aktivním dni, včetně opakovaných cest a po odečtení případných ztrát v den příchodu. Počet jedinečných vojáků z tohoto údaje určit nelze. Důvody přerušení popisují vždy jeden hlavní důvod na kalendářní den bez kontaktu před mírem. V běhu Etiopie a Eritreje chybí seznam členů válečné rady. Rozdělení podle účastníků proto zůstává prázdné. Celkových 157 vojenských úmrtí souhlasí s měsíčními výkazy pozemních front.

## Co se změnilo

| Scénář | Dny pozemního střetu před → po | Úmrtí na pozemních frontách před → po | Vojenská úmrtí celkem před → po |
| --- | ---: | ---: | ---: |
| Rusko a Čína proti USA, medián pěti běhů | 218 → 208 | 3 754 → 5 339 | 34 861 → 37 169 |
| Rusko a Čína proti USA, počáteční hodnota 2000 | 218 → 208 | 5 524 → 5 864 | 37 267 → 37 658 |
| Indie a Pákistán, horizont 1 096 dní | 291 → 291 | 5 458 → 7 862 | 5 526 → 7 937 |
| Indie a Pákistán, horizont 71 dní | 58 → 58 | 1 104 → 1 184 | 1 105 → 1 187 |
| Rusko a Ukrajina | 197 → 205 | 8 719 → 12 479 | 8 899 → 12 738 |
| Irák a Írán | 193 → 219 | 2 301 → 4 455 | 2 316 → 4 477 |
| Ázerbájdžán a Arménie | 174 → 93 | 251 → 130 | 254 → 144 |
| Itálie a Vatikán | 5 → 5 | 0 → 0 | 0 → 0 |

U dlouhého scénáře Indie a Pákistánu vzrostl počet osobodnů z 9,30 na 11,85 milionu při stejném počtu dnů kontaktu. Z přírůstku 2 404 pozemních úmrtí vychází přibližně 1 594 na vyšší průměrný počet přítomných a 810 na vyšší pozorovanou úmrtnost. U Ruska a Ukrajiny vychází z přírůstku 3 760 přibližně 419 na délku bojů, 1 624 na počet přítomných a 1 717 na úmrtnost.

### Zámořský konflikt

Při hodnotách generátoru 2000, 42, 17, 81 a 22 vzrostly pozemní ztráty ve čtyřech dvojicích a v jedné zůstaly stejné. Kontakt se prodloužil ve třech, zkrátil v jedné a jednou zůstal beze změny. Medián osobodnů vzrostl ze 4,18 na 4,92 milionu. Vojenská úmrtí v celé válce se po změně pohybovala mezi 30 555 a 38 218. Rozpětí pěti běhů nevyjadřuje pravděpodobnost výsledku skutečné války.

V hlavním běhu obě strany uzavřely mír 23. února 2002 po 784 dnech. Kronika zaznamenala 385 dní s akcí, polská fronta trvala 208 dní a skončila vítězstvím Polska. Během 556 dní nebyla otevřena žádná pozemní fronta. V této variantě nedošlo k vylodění. Vojenská úmrtí za Rusko činila 15 668, za Čínu 13 834, za USA 5 048 a za ostatní spojence USA 3 108. Hra evidovala 55 368 zraněných vojáků a 912 civilních úmrtí.

Ze všech 37 658 vojenských úmrtí připadlo 22 565 na příslušníky námořnictva. Samostatná evidence podle příčiny vykázala 8 183 úmrtí při přepravě. Druh ozbrojených sil a příčina úmrtí se mohou překrývat. V součtu jsou i nebojová úmrtí. Pro hodnocení věrohodnosti je proto důležité ověřovat posádky, přepravované osoby a jejich záchranu odděleně.

## Co dál ověřit

1. **Dostupnost bojiště po stažení.** U Ázerbájdžánu byl původní plán pro Stěpanakert přesměrován do oblasti Ararat. Po červnovém přetížení zásobování skončil pozemní kontakt 12. června. V dodatečném diagnostickém běhu se stejnou počáteční hodnotou měl plánovač 1. a 11. července povolené nasazení, volnou kapacitu pro 1 019 osob a osm dostupných zdrojových formací. Z žádné z nich nenašel průchodnou pozemní trasu. Přednost má kontrola změn průchodnosti, oprávnění k tranzitu a přehodnocování cíle po ztrátě cesty. Samotné měření nedokládá, zda blokace byla oprávněná. Výsledek se vzdálil historické referenci.
2. **Doba bez bojů.** U Ruska a Ukrajiny připadlo 420 dní na příměří. U Etiopie a Eritreje bylo jen 14 dní pozemních střetů a 323 dní bez otevřené fronty. Irák a Írán uzavřely mír už 23. prosince 2000, přestože horizont testu byl 2 890 dní. Je potřeba ověřit důvody uzavření fronty a podmínky obnovení bojů při nevyřešeném válečném cíli.
3. **Počet nasazených a raněných podle typu války.** Pro každou historickou referenci má smysl doplnit měsíční stavy obou stran v bojové oblasti, zranění, úmrtí na následky zranění a návraty do služby. Při srovnání ostrovních konfliktů je navíc potřeba ověřit skutečnou velikost výsadku a jeho zásobování. Ve scénáři Argentiny a Británie bylo na souši současně nejvýše 913 osob a za celou válku jen dvě vojenská úmrtí. V krátkém testu USA a Iráku se bojovalo na souši devět dní ze 45.
4. **Samostatné ověření proti historii.** [Podklady COW a UCDP](ground-losses.md) poskytují souhrnné počty s různými definicemi. V 71denním testu Indie a Pákistánu vychází 1 187 vojenských úmrtí proti 1 172 v COW. Tento případ sloužil k ladění. Zbývajících osm analogií má výrazně nižší součty než historické reference. U Ukrajiny je včetně civilistů 14 095 úmrtí proti střední hodnotě 242 368 v UCDP. Hra vždy začíná ve světě roku 2000 a dále volí vlastní cíle, spojence a mírové podmínky. Pro kalibraci rizika je nutné nejprve porovnat běhy s podobným rozsahem a délkou skutečného nasazení. Plošné zvýšení smrtnosti by poškodilo krátké konflikty.
