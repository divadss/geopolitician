# Válka 198 států

Scénář `coalition` začne jedním vyhlášením války mezi Ruskem a USA ve světě roku 2000. Ostatní státy se seřadí podle identifikátoru a střídavě se připojí k oběma stranám. Každá koalice má při vyhlášení 99 států. Jde o zátěžový test. V běžné hře zůstává vstup do války na jednotlivých vládách.

Ve scénáři `global` vyhlašuje 197 zemí válku USA samostatně. Zatěžuje tak jiné části hry než jeden konflikt se společnými cíli, přesuny a sdílením hlášení. Scénář `world` ponechává původní menší koalice. Kontrolní běh `control` nevyhlašuje žádnou dodatečnou válku.

## Jak měření zopakovat

Po sestavení Release spusťte v kořeni repozitáře vybranou kontrolu. Každý běh potřebuje nový výstupní adresář. Prvních 38 kroků zahrnuje i první měsíční uzávěrku a týden po ní. Celý rok s oběma velkými koalicemi je výrazně náročnější.

```bash
dotnet build -c Release
python3 scripts/check-performance.py .local/koalice-38 --cases coalition:38 --workers 1 2 4 --checkpoint-every 7 --min-contact-pairs 20
python3 scripts/check-performance.py .local/koalice-ulozeni --cases coalition:76 --workers 2 --checkpoint-every 31 --verify-reload 62
python3 scripts/check-performance.py .local/koalice-fronty --cases coalition:150 --workers 2 --min-contact-pairs 60 --min-contact-days 30
python3 scripts/check-performance.py .local/koalice-365 --cases coalition:365 --workers 2 --checkpoints --checkpoint-every 31
python3 scripts/check-performance.py .local/ostatni --cases control:125 global:31 world:365 --workers 2 --checkpoints
```

Volba `--verify-reload 62` spustí simulaci ještě jednou. Po 62. dni uloží svět do dočasné databáze SQLite, znovu ji otevře a pokračuje s novou instancí simulátoru. Ověří stav bezprostředně po načtení i další vývoj do posledního dne. Do srovnání výkonu vstupuje pouze nepřerušený běh.

Pro porovnání přidejte k druhému běhu `--baseline` s adresářem prvního měření. Použijte stejnou sadu kontrolních bodů a stejné semeno. Volba `--cli` dovoluje spustit druhé sestavení simulátoru. Při měření starší verze bez nového scénáře použijte v jejím samostatném pracovním adresáři stejné soubory `WarSeries.cs` a `SimulationProfile.cs` z projektu CLI. Simulační knihovny musí pocházet z měřené verze.

Při kolísavém zatížení stroje lze oba sestavené simulátory porovnat po jednotlivých dnech. Obě CLI musí podporovat párové měření. Příklad pro Linux se dvěma dostupnými jádry a druhým pracovním adresářem `../reference` používá následující příkaz.

```bash
taskset -c 0,1 python3 scripts/check-performance.py .local/par \
  --reference-cli ../reference/src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll \
  --cases coalition:38 --workers 2 --checkpoint-every 7
```

Oba procesy udržují vlastní nepřerušenou hru. Vždy počítá jen jeden. Během každé čtveřice dní začíná referenční verze první a čtvrtý den. Čekání na pokyn je mimo měřený krok. Výsledky referenční verze jsou v podadresáři `reference`. Při zadání více počtů procesorů se párově měří první hodnota. Další slouží ke kontrole shody nového sestavení.

Pro test dvaceti pozorovatelů nad dočasnou uloženou hrou spusťte ve složce `web` po instalaci závislostí a sestavení klienta následující příkaz. Tento test používá semeno 2000 stejně jako ostatní měření pozorovatelů. Po každé aktualizaci porovnává pohled sestavený z přírůstků s nově staženým pohledem na stejnou zemi.

```bash
npm run bench:observers -- --countries --coalition --verify --steps=2
```

## Co se porovnává

- Otisk SHA-256 serializovaného stavu světa se počítá mimo měřený krok. Volba `--checkpoints` zahrne dny 125, 180 a 270, pokud je běh překročí. Volba `--checkpoint-every N` přidá pravidelné mezistavy. Poslední den má vždy vlastní otisk.
- Soubor `*.strength.csv` zachycuje výchozí stav a každý další den. Sloupec `largest_war` udává počet různých aktivních účastníků největší jednotlivé mezistátní války. Sloupec `countries` počítá každý stát ve všech takových válkách pouze jednou. Test `coalition` vyžaduje, aby se nejméně v jednom měřeném dni účastnilo téže války 150 nebo více států.
- Sloupce `fronts` a `fighting` zahrnují všechny mezistátní války. První počítá otevřené fronty, druhý vyžaduje dnešní oboustranné nasazení a alespoň jednu část fronty s kladnou dobou boje. Počty formací, přidělených úkolů, přesunů a mobilizovaných vojáků pokrývají celý svět.
- Skript porovnává kalendář kroků, otisky, denní počty a při více hodnotách `--workers` také shodu mezi různými počty logických procesorů. Součet alokovaných bajtů měří objem práce správce paměti. Špičkovou rezidentní paměť procesu uvádí zvlášť údaj `peak`.

## Kolik hranic skutečně zasáhly boje

Soubor `*.fronts.csv` sleduje jedinou vyhlášenou válku od vzniku do míru. Přibude-li později větší konflikt nebo se stejní protivníci střetnou v nové válce, původní řada se na něj nepřepne. Účastníci se započítají po vstupu a vyřadí po odchodu.

| Sloupec | Význam |
|---|---|
| `participants` | Počet různých států v tomto konfliktu. |
| `armed_neighbour_pairs` | Dvojice států s aktivními vojáky na opačných stranách, které spojuje alespoň jeden pozemní přechod. Po vzniku nového státu se hranice přepočítají. Samotná okupace je nemění. |
| `pairs_with_front` | Kolik z těchto dvojic má alespoň jednu otevřenou frontu podle místních protivníků. |
| `pairs_in_contact` | Kolik z nich se dnes na otevřené frontě opravdu střetlo. |
| `open`, `fighting` | Všechny otevřené fronty této války a z nich ty s dnešním bojem. Zahrnují i zámořská vylodění a více os na jedné hranici. |
| `idle_14_days` | Otevřené fronty staré alespoň 14 dní bez jediného aktivního dne a bez sjednaného příměří. |

V testu s výchozím semenem je na začátku 158 takových dvojic. Je to údaj o geografii a členství. Pro posouzení smysluplnosti konkrétního útoku je třeba zkontrolovat také mandát, zálohy, průchodnost trasy a zásobování. I fronta bez střetu může mít na cestě posily. Počet nečinných front tak pomáhá vyhledat případy k prověření.

Volba `--min-contact-pairs 20` v krátkém příkladu vyžaduje alespoň jeden měřený den s 20 různými dvojicemi v boji při současné účasti alespoň 150 států. Ovlivňuje pouze vyhodnocení. Souhrn ukazuje také první otevření, první boj, maxima a počet dní s nejméně 150 účastníky. Při změně herních pravidel se změny průběhu hodnotí samostatně. Pro kontrolu čistých optimalizací patří na obě strany porovnání stejná pravidla.

Delší příklad s `--min-contact-pairs 60 --min-contact-days 30` vyžaduje 30 po sobě jdoucích dní, kdy ve válce zůstává alespoň 150 států a každý den bojuje alespoň 60 různých dvojic sousedů. Jednotlivé dvojice se mohou měnit. Pokles pod kteroukoli mez přeruší řadu. Souhrn uvádí použitý práh `contact_pair_threshold` i nejdelší takovou řadu `longest_contact_streak`. Bez zadaného prahu se délka řady počítá od jedné bojující dvojice.

## Kam státy poslaly vojáky

Soubor `*.operations.csv` umožňuje porovnat národní plány s přidělenými jednotkami. Týká se stejných otevřených front jako `*.fronts.csv`.

| Sloupec | Co se počítá |
|---|---|
| `budget_sectors` | Záznamy o sektorech v národních plánech včetně nulových přídělů. |
| `land_contingents`, `under_50` | Dvojice stát a fronta s přiděleným pozemním vojskem včetně posil na cestě. Druhý údaj počítá případy s méně než 50 lidmi v součtu za celý kontingent. Hranice slouží jen k vyhledání drobných oddílů. |
| `marches`, `past_due` | Pohybové rozkazy těchto jednotek a z nich ty, jejichž odhad příjezdu leží v minulosti. Zámořská přeprava má vlastní časový plán. |
| `local_parties` | Počet různých států v roli místního protivníka na alespoň jedné frontě bez příměří. |
| `reports_on_opponent`, `reports_in_region` | Kolik z těchto států má využitelné letecké hlášení o přímém protivníkovi nebo v některém z vlastních bojových regionů. Oba ukazatele se počítají zvlášť. Loď na cestě se nepočítá jako přítomná v cíli. |
