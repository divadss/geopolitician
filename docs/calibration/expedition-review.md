# Ověření koaličních operací ve World 2000

Rusko a Čína společně vyhlašují válku USA 1. ledna 2000. Účast dalších států, místa střetů a mírové podmínky určuje simulace. Stejná tři semena jako v [původní sérii](war-audit.csv) umožňují porovnat celé průběhy. Každý běh končí po 1 827 dnech nebo sedm dní po uzavření míru, podle toho, co přijde dříve. [Nové výsledky](expedition-review.csv) uvádějí úmrtí vojáků všech účastníků včetně následků zranění zaúčtovaných do konce pozorování.

Tato série zachycuje předchozí verzi plánování. [Nové ověření regionálního velení](regional-commands.md) rozlišuje současné výsadky jedné země a skutečně bojující fronty.

## Výsledky

| Semeno | Dní do dohody | Dní pozemních bojů dříve → nyní | Maximum současných linií | Vojenská úmrtí dříve → nyní | Z toho na pozemních frontách nyní |
|---|---:|---:|---:|---:|---:|
| 17 | 693 | 129 → 474 | 3 | 37 196 → 71 764 | 40 506 |
| 42 | 574 | 262 → 387 | 3 | 83 597 → 78 565 | 39 385 |
| 73 | 665 | 123 → 450 | 2 | 38 843 → 44 676 | 12 313 |

Při semenech 17 a 42 připadlo na polskou frontu 30 431 a 32 708 vojenských úmrtí. Při semenu 73 se tato fronta neotevřela. Rusko obnovilo výsadek na Aljašce, kde měly obě bitvy dohromady 10 677 vojenských úmrtí. Na Havaji jich bylo dalších 1 636. Všechny tři války skončily monitorovaným příměřím.

Medián součtu osobodnů v pozemních střetech vzrostl ze 7,90 na 20,09 milionu. V jednom dni pozemních bojů ale bylo při semenu 73 v průměru zapojeno 44 634 vojáků obou stran oproti původním 60 832. Délka kontaktu sama proto nevystihuje jeho rozsah. Ve všech třech bězích se opakovala podobná posloupnost ostrovních výsadků. Na Guamu, Severních Marianách a menších odlehlých ostrovech USA nebyla v pozemních hlášeních zaznamenána úmrtí. Pro posouzení věrohodnosti těchto epizod je důležité i počáteční rozmístění posádek.

## Rozhodování koalice

- Každá země má vlastní rozpočet, plán a evidenci nasazení. Člen útočné koalice s dostatečnými silami a vlastním oprávněním může připravovat samostatný výsadek. V této verzi mohla jedna země řídit nejvýše jeden samostatný výsadek v daném tažení. Menší kontingenty mohou sdílet hlavní předmostí. Námořní střety, vyjednávání a účet ztrát zůstávají společné.
- Po uzavření bitvy se zbývající výsadkové jednotky vracejí. Příprava změny pobřeží vyžaduje alespoň 28 dní a čas přesunu. Návrat na stejné pobřeží vyžaduje přeskupení podle vyčerpání a počtu předchozích bitev, potom přípravu nového pokusu. Každá bitva má vlastní identifikátor a návaznost na předchozí střet.
- Ochota jednat sama o sobě neruší vojenský mandát. Vláda s pravomocí pokračovat může obnovit již autorizovanou operaci na stejném pobřeží. Změnu cíle musí schválit vláda oprávněná rozhodnout o nové operaci. Přijatou dohodu, zmrazení bojů, kapitulaci a místní příměří kontroluje simulace odděleně.
- Po 42 dnech bez pozemního kontaktu může koalice při měsíční revizi hledat dostupnou spojeneckou hranici. Ověřuje cestu jednotky i zásobování. Při dlouhodobě neprůchodném pobřeží může plánovač po 56 dnech hledat jiný přístup i před první bitvou.

## Přesuny, zásobování a letectvo

- Pozemní cesta od přijímacího letiště nebo přístavu může vést přes více zemí. Pro každou z nich se ověřuje souhlas s tranzitem. Znovu se kontrolují i už vydané rozkazy. Vojáci mohou cestovat letecky, zatímco technika dorazí po moři a pokračuje po silnici. Obě části mají vlastní dobu přepravy a spotřebovávají dostupnou kapacitu.
- Při déletrvajícím nedostatku přepravy může financovaná velká operace postupně zlepšit využití zásobovací sítě. Rozvoj začíná po 14 dnech a končí po 180 dnech. Maximální přírůstek efektivity je 45 % při plné dostupnosti zásob. Omezení rozpočtem, stavem lodí, letišti, přístavy a průchodností pobřeží zůstávají v platnosti. Výpadky financování a zásob snižují dosaženou úroveň.
- Nečinná válčiště postupně ztrácejí prioritu. Přebytečná plovoucí záloha se může vrátit po jednotlivých kolonách, pokud ji potřebuje jiná fronta. Přesun vyžaduje návrat, odpočinek a novou přepravu.
- Ve velké válce může letectvo udržovat kontakt i mezi námořními střety. Počet misí a velikost skupin závisí na dostupných strojích, opravách, zásobách, počasí a dosahu. Námořní raketové útoky čerpají konvenční zásoby. Časové podmínky zavádění technologií zůstaly zachované.

## Jak číst měření

`ground_days` počítá kalendářní dny s oboustranným pozemním bojem. `peak_fronts` udává maximum současně sledovaných linií. `distinct_coast_days` počítá dny, kdy členové koalice vedli plány pro odlišná pobřeží, včetně příprav. Samotná existence plánu nedokládá vylodění. `reopened_regions` počítá další bitvy na již použitém území.

`reinforcements` zachovává původní význam pozemních posil. `air_reinforcements` a `sea_reinforcements` zachycují příjezdy po zahájení bitvy podle způsobu přepravy lidí. Jde o součty příjezdů, takže opakovaně nasazený voják může být započten vícekrát. Technika přijíždějící odděleně počet osob nezvyšuje.

Denní záznam `deployment` obsahuje zemi, požadované a přidělené počty, skutečné nasazení, pohyb, čekání a hlavní omezení. Pole `Blocks` uchovává souběžné důvody odmítnutí jednotlivých možností přepravy. Neúspěšný pokus na jednom terminálu nevylučuje úspěch na jiném. Poslední revize výsadku je v `operationPlan`. Rozhodnutí o přepravě se používají v běžném kroku hry bez zásahu hráče.

Použité prahy jsou parametry herního modelu. Tři běhy slouží ke kontrole mechanismů a nevytvářejí historickou referenci pro hypotetický konflikt.

## Reprodukce

```sh
dotnet build src/WorldSim.Cli -c Release
python3 scripts/air-campaign-calibration.py --series coalition --jobs 3 --save /tmp/coalition > /tmp/coalition.csv
python3 scripts/air-campaign-calibration.py --series coalition --reports /tmp/coalition
```
