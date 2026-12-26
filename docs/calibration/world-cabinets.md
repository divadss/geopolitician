# Parlamentní vlády ve World 2000

Kalibrační srovnání vychází z [ParlGov](https://www.parlgov.org/data-info/), Holger Döring, Alexandra Quaas, Maike Hesse a Philip Manow, vývojové vydání z 4. 11. 2023. [Tabulka pozorování](cabinet-benchmark.csv) obsahuje jen kódy zemí, data voleb a jmenování, počty stran a mandátů a příznak dočasné vlády. Hra ji nenačítá.

## Srovnatelnost

Země musí mít ve výchozím roce 2000 výkonnou moc závislou na důvěře parlamentu a zároveň záznamy o parlamentních volbách v ParlGov. Výběr je pevný i při pozdější změně režimu. Jsou v něm zastoupeny především evropské demokracie. Pro ostatní kontinenty, autoritářské režimy a dobu po roce 2022 nelze z výsledků automaticky odvozovat správnou četnost změn vlád.

- V letech 2000 až 2022 proběhlo ve 35 zemích 228 parlamentních voleb. Z 193 intervalů mezi dvěma volbami v téže zemi bylo 34 kratších než 913 dní. Jde o kontrolu rozdělení délek mandátů. Samotná délka neurčuje právní důvod voleb.
- K volbám se přiřazuje první řádná vláda podle mandátu příslušného parlamentu. Chybějící vláda neznamená nulové čekání. Stejné pravidlo platí na konci roku. Vzorek obsahuje 218 takových dvojic. Medián činí 31 dní a 90. percentil 76,6 dne.
- Z 368 řádných vlád bylo 292 vícestranických a 111 bez vlastní nadpoloviční většiny mandátů. Strana, která vládu jen podporuje při hlasování o důvěře, se nepočítá mezi členy vlády. Obě skupiny se mohou překrývat. Změnu bez voleb představuje dalších 150 řádných vlád jmenovaných za stejného parlamentu. Dočasných vlád bylo 50.
- Délka se měří od začátku jedné řádné vlády do začátku další řádné či úřednické vlády. Vlády před prvními pozorovanými volbami a období bez známého následníka se do mediánu nezahrnují. Medián 334 dokončených intervalů je 609 dní. Při dlouhém přerušení ústavního pořádku může tato míra dobu skutečného výkonu úřadu nadhodnotit.
- Skutečné vlády v ParlGov se mohou změnit například po demisi premiéra. Hra sleduje jmenování kabinetu, přímou volbu premiéra a změnu složení vládních stran. Výměna ministra uvnitř jedné strany sama o sobě novou vládou není. Volební jednání, která skončí zrušením prozatímního výsledku, nepřidají druhé volby. Události ve stejný den se pro jeden kabinet započtou jen jednou.

## Vláda v demisi a jednání o podpoře

Dosavadní vláda v demisi si ponechává příslušnost ministrů ke stranám a nemá pravomoc běžně schvalovat reformy nebo vysílat novou vojenskou výpravu. Jmenovaná úřednická vláda má samostatný mandát. Když parlamentní zvyklosti nevyžadují nové hlasování a stejné vládní strany se znovu dohodnou na stejném předsednictví, mohou ve funkci pokračovat. Při konstruktivním vyjádření nedůvěry nastává výměna až při volbě nástupce.

Podle [metodiky ParlGov](https://parlgov.org/data/codebook.pdf#page=4) se pouhé pokračování vlády po volbách nebo rozpuštění parlamentu započítá teprve při trvání delším než tři kalendářní měsíce. Skutečné jmenování úřednické vlády a ztráta důvěry s přechodem do demise se počítají samostatně i při kratším trvání. Kalibrační skript vyhodnotí uplynulou dobu až po načtení všech roků daného běhu. Tři měsíce nejsou pravidlem hry. Vláda může skončit i druhý den.

Při sestavení vlády rozhodují volební výsledky, rozdíly v programu, vzájemná důvěra, předchozí spolupráce a ústavní podmínky. Pro délku konzultací je důležitý efektivní počet parlamentních stran, tedy převrácená hodnota součtu čtverců jejich podílů na křeslech, a těsný souboj o vedení. Při jednání o rozpočtu může část opozice tolerovat jednotlivý návrh bez účasti ve vládě. Vzory představují [negativní parlamentarismus v Dánsku](https://www.ft.dk/-/media/sites/ft/pdf/publikationer/folketinget_the-danish-parliament-at-christiansborg_oktober_2025.pdf#page=5) a [dohody o podpoře na Novém Zélandu](https://gg.govt.nz/publications/institute-policy-studies-seminar). Národní zvyklosti a výjimky pro jednotlivé druhy rozpočtových zákonů zastupuje obecné pravidlo o typu hlasování.

## Reprodukce

Z kořene repozitáře lze bez připojení ověřit souhrn referenčních údajů a vyhodnotit [běhy režimů](world-regimes.md) se zapnutými událostmi.

```sh
python3 scripts/test-cabinet-calibration.py
python3 scripts/cabinet-calibration.py
python3 scripts/cabinet-calibration.py .local/regime-audit-*.jsonl
```

Soubor `cabinetYear` uvnitř každého ročního záznamu obsahuje události daného roku. Obecné čítače `ballots` a `terms` jsou naproti tomu kumulativní za všechny země. K výběru kratšího období slouží například přepínač `--until 2004`.

Pro samostatnou kontrolu extrakce se původní soubory ukládají do pracovního adresáře. Vývojové vydání se může na serveru změnit. Před porovnáním je třeba zkontrolovat verzi a součty SHA-256.

```sh
mkdir -p .local/parlgov
base=https://www.parlgov.org/data/parlgov-development_csv-utf-8
curl -fsSL "$base/view_election.csv" -o .local/parlgov/elections.csv
curl -fsSL "$base/view_cabinet.csv" -o .local/parlgov/cabinets.csv
sha256sum .local/parlgov/elections.csv .local/parlgov/cabinets.csv
python3 scripts/cabinet-calibration.py --reference .local/parlgov/observations.csv \
  --extract .local/parlgov/elections.csv .local/parlgov/cabinets.csv
cmp .local/parlgov/observations.csv docs/calibration/cabinet-benchmark.csv
```

| Tabulka | SHA-256 |
| --- | --- |
| view_election | `4b318c36b1cbe8de74af4a3ca77295f86dd420bbba74b5d24099923fee99ac64` |
| view_cabinet | `bd39f73335e8bc49c00d5000ab5a68e7a8c41ca0eb17d8c89ff6d05ba93e6063` |
