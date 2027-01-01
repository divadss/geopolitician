# Zpravodajské služby, politické násilí a sabotáže

## Co měříme

World 2000 běží od 1. ledna 2000 se semeny 1701 a 8137. Každý běh začíná vytvořením světa a pokračuje voláním běžného denního kroku se zapnutými událostmi. Žádnému státu nepředepisujeme válku, operaci ani výsledek útoku. Datum označuje měsíční uzávěrku. Země přibývají a zanikají podle simulace. Rok pozorování jednoho státu odpovídá dvanácti měsíčním záznamům.

- **Operace** zahrnují úspěchy, neúspěchy i pokusy zastavené kontrarozvědkou. Počet ztracených sítí zahrnuje i odhalení při pasivním pozorování, proto se nepřičítá k počtu operací. Způsobilá síť má dosah alespoň 20. K zahájení operace se vyžaduje i příslušný mandát, přípustný cíl a odstup od posledního pokusu.
- **Sabotáž** je dokončená operace s výpadkem konkrétního regionu. Pozorujeme jednou vznik škody. Počet měsíců oprav ani velikost pozdějších výdajů počet incidentů nenavyšují.
- **Vyšetřování** počítáme podle data otevření a uzavření. U uzavřených porovnáváme podezření se skutečným původcem uvnitř simulace. Otevřené případy do úspěšnosti nezahrnujeme.
- **Politické násilí** rozlišuje zmařený plán a uskutečněný útok. U útoku sledujeme přežití bez zranění, zranění a smrt. Samostatně měříme výkonné vedení státu, případně vládnoucího panovníka. Ceremoniální hlavu státu, členy kabinetu a opozici zahrnuje širší součet.
- **Očekávané počty** vznikají součtem měsíčních pravděpodobností před losováním. U výkonného vedení zohledňují podíl způsobilých funkcí, pravděpodobnost zmaření a lhůtu po předchozím úmrtí. Slouží ke kontrole četnosti vzácných jevů napříč oběma světy. Samotné měření nemění stav hry.

## Historické srovnání

[Jones a Olken, 2009, s. 62–63](https://economics.mit.edu/sites/default/files/publications/Assassinations%20AEJ%20Published.pdf) sledují útoky na vedoucí představitele států v letech 1875–2004. V závěru sledovaného období uvádějí zhruba jedno takové úmrtí za dva roky ve světě a roční riziko pod 0,3 % na představitele. Podíl úmrtí mezi vážnými pokusy činil přibližně čtvrtinu. Herní výkonná funkce je přiblížení historické definice. Zmařené plány do srovnání vážných pokusů nevstupují. Podíl 25 % je vstup do modelu, takže shoda v tomto ukazateli sama o sobě nepotvrzuje správnost kalibrace.

[PERSEREC TR 08-05](https://www.dhra.mil/Portals/52/Documents/perserec/tr08-05.pdf) rozlišuje počátek špionáže jednotlivců od jejich pozdějšího odhalení. [Databáze CSIS](https://www.csis.org/analysis/russias-shadow-war-against-west) zahrnuje útoky a plány v konkrétní evropské kampani v letech 2022–2025. Ani jedna řada neposkytuje světový počet sítí nebo dokončených výpadků v období 2000–2009. U těchto jevů ověřujeme vazbu na podmínky, konzistenci účtování a rozdíly mezi semeny. Číselné parametry pro škody, důkazy a chování služeb jsou modelové předpoklady.

## Zjištěné odchylky

Výchozí verze `9c73e686` za 24 měsíců na obou semenech zaznamenala souhrnně 346 operací, 148 výzkumných úspěchů, 198 neúspěchů a žádnou sabotáž. Ztráty sítí se tehdy sledovaly mimo operace. Oba světy měly válčící státy, ale žádnou aktivní hybridní kampaň. Podmínka kampaně současně vylučovala probíhající válku. Válčící služby proto dál směřovaly k výzkumu. Nyní mají samostatnou válečnou prioritu podle platné účasti a po uzavření míru ji ztrácejí. Hráčská vláda zachovává vlastní mandát.

Původní roční pravděpodobnost z katalogu pro smrt prezidenta se používala i pro vznik plánu proti libovolné funkci. Následně ji dále snižovalo zmaření a výběr oběti. [Nové parametry](../INTELLIGENCE.md) oddělují tyto kroky. Roční základ 3,5 % pro všechny plány je volen podle dlouhodobé úrovně rizika pro výkonné vedení. Žádný rok ani země nemají přidělený počet událostí.

Po první úpravě se během dvou let uzavřelo 76 případů, z toho žádný bez výsledku. Původní pevný přírůstek důkazů stačil u odhalené sítě ke vznesení obvinění i při nulové schopnosti služby. Nyní o přírůstku rozhoduje síla kontrarozvědky a kvalita stop v okamžiku otevření případu. Stejná stopa se při každém načtení uložené hry vyhodnotí stejně.

Ve finálním porovnání prvních 24 měsíců se za obě semena otevřelo opět 97 případů. Uzavřelo se 69 oproti 76 před změnou vyšetřování. V 15 případech zůstal původce neurčený. Jedno ze 45 obvinění cizího státu bylo chybné. Průměrná délka uzavřených vyšetřování vzrostla z 87,4 na 116,2 dne. Na konci tohoto období zůstalo otevřených 28 případů.

## Výsledek po opravách

Oba světy dosáhly 1. ledna 2010. Každý prošel 3 653 denními kroky a 120 měsíčními uzávěrkami. Při startu měly 198 států, při poslední uzávěrce 199. Součty zahrnují 47 626 pozorování za stát a měsíc.

| Ukazatel | 1701 | 8137 | Celkem |
|---|---:|---:|---:|
| Zahájené operace | 1 583 | 1 537 | 3 120 |
| Výzkumné úspěchy | 534 | 553 | 1 087 |
| Politické zásahy | 8 | 9 | 17 |
| Výpadky po sabotáži | 41 | 28 | 69 |
| Zastavené kontrarozvědkou | 171 | 171 | 342 |
| Ostatní neúspěchy | 829 | 776 | 1 605 |
| Ztracené sítě včetně pasivních | 218 | 216 | 434 |
| Otevřené případy během běhu | 319 | 292 | 611 |
| Uzavřená vyšetřování | 312 | 285 | 597 |
| Správně označený cizí stát | 218 | 207 | 425 |
| Nesprávně označený cizí stát | 4 | 4 | 8 |
| Potvrzený domácí původ | 27 | 32 | 59 |
| Původ nezjištěn | 63 | 42 | 105 |
| Zmařené plány politického útoku | 22 | 21 | 43 |
| Útoky bez zranění | 14 | 15 | 29 |
| Zranění | 11 | 9 | 20 |
| Úmrtí ve všech sledovaných funkcích | 10 | 3 | 13 |
| Útoky na výkonné vedení po průchodu ochranou | 15 | 17 | 32 |
| Z toho úmrtí | 2 | 1 | 3 |

Z 433 obvinění cizího státu bylo 1,85 % chybných. Uzavřené případy trvaly průměrně 114,5 dne. V každém světě zůstalo sedm otevřených spisů. Mezi první a druhou pětiletkou vzrostl počet operací z 1 420 na 1 700, ale počet sabotáží klesl z 39 na 30.

Sabotáže v 19 zemích zasáhly dopravu (22), elektřinu (17), spojení (8), zbrojní výrobu (8), platby (8) a vojenské zásobování (6). Ve všech 69 případech se zasažená země účastnila války. V žádném z obou běhů nevznikla samostatná hybridní kampaň. Podmíněnou možnost narušení provozu v míru ověřuje test mandátu a ochrany infrastruktury. Četnost takových zásahů mimo válku zůstává neověřená.

## Kontrola náhodných výsledků

V obou finálních bězích dohromady zemřeli tři z 32 napadených výkonných představitelů. Jeden z těchto útoků spadal do lhůty vylučující úmrtí. Součet očekávaných úmrtí byl 9,10. Pro ověření této odchylky jsme zachovali pozorované měsíční podmínky a pouze pro politické násilí přepočítali losování přes 1 024 alternativních semen (1 až 1 024). Tato kontrola nemění politické dějiny ani následné podmínky v pozorovaných světech. Nemá proto stejnou výpovědní hodnotu jako další samostatné běhy světa.

| Výchozí svět | Očekávaná úmrtí | Průměr při opakovaném losování | Podíl úmrtí ze způsobilých útoků |
|---|---:|---:|---:|
| 1701 | 4,45 | 4,50 | 25,40 % |
| 8137 | 4,65 | 4,66 | 25,26 % |

Při kontrolním losování se ponechá měsíční pravděpodobnost plánu, úroveň ochrany, váha výkonné funkce a způsobilost k úmrtí z příslušného řádku CSV. Váha výkonné funkce odpovídá podílu očekávaných útoků na vedení k očekávaným plánům po odečtení pravděpodobnosti zmaření. Pro každý stát a datum se použijí stejné čtyři kanály losování jako v modelu (plán, funkce, ochrana, závažnost).

Při původních semenech kontrola reprodukovala oba zaznamenané počty (2 a 1). U obou světů spadaly do rozmezí mezi 2,5. a 97,5. percentilem (1 až 9 úmrtí). Koeficienty jsme podle náhodného výsledku konkrétní dvojice neupravovali.

## Opakování měření

```sh
mkdir -p .local/intelligence
dotnet build src/WorldSim.Cli -c Release
for seed in 1701 8137
do
  dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll intelligence-audit \
    data/scenarios/00-world.json "$seed" 120 > ".local/intelligence/$seed.csv" || exit 1
done
python3 scripts/intelligence-calibration.py --months 120 .local/intelligence/1701.csv .local/intelligence/8137.csv
```

Pro srovnání prvních dvou let použijte na stejných souborech `--months 24`. Příkaz kontroluje shodná období, různá semena, návaznost měsíčních záznamů, jedinečnost řádků a soulad operací s výsledky.
