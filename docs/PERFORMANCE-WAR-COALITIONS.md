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

## Roční kontrola před změnami pravidel

Pro scénář `coalition:365` se seedem 42 a dvěma pracovníky jsme porovnali původní simulaci z `f3b692c` doplněnou o měření s průběžnou verzí optimalizací zahrnutých později do `94815cd`. Obě sestavení používala původní pravidla pro vstup do války, fronty i přesuny. Při vyhlášení bylo v jedné válce 198 států. Po 280 z 365 kroků zůstávalo v největší válce nejméně 150 států. Poslední den jich bylo 77.

| Ukazatel | Původní běh | Po optimalizaci |
|---|---:|---:|
| Celkem alokováno | 618,94 GB | 141,05 GB |
| Medián alokací běžného dne | 1 759 MB | 401 MB |
| Nové výpočty pozemní části zámořské trasy | 3 148 492 | 417 299 |
| Opakované použití ověřeného úseku | 3 270 915 | 6 002 108 |

Shodlo se všech 14 mezistavů, celý soubor `*.strength.csv` i konečný otisk světa `14331F1EA836A0286AC71913DBD0F2DA05BC1889ECEDA6F33AA63341CFB1B2AD`. Obě verze vyřídily 6 419 407 požadavků na pozemní část trasy. Rozdíl ve sloupcích `road.build` a `road.hit` ukazuje, kolikrát se dalo využít předchozí hledání. Celkový objem alokací klesl o 77,2 %. Zatížení hostitele během obou běhů kolísalo, proto z délky měření neodvozujeme zrychlení na hráčově počítači.

Tento otisk patří k původním pravidlům. Pro pozdější změny mandátů, zásobování a bojů se ověřuje shoda mezi počty pracovníků a po načtení uložené hry na téže verzi.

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

Výchozí počet dvojic závisí na verzi dat a složení ozbrojených sil. V běhu `cc99f7a` se semenem 42 jich bylo 155. Pro posouzení smysluplnosti konkrétního útoku je třeba zkontrolovat také mandát, zálohy, průchodnost trasy a zásobování. I fronta bez střetu může mít na cestě posily. Počet nečinných front tak pomáhá vyhledat případy k prověření.

Volba `--min-contact-pairs 20` v krátkém příkladu vyžaduje alespoň jeden měřený den s 20 různými dvojicemi v boji při současné účasti alespoň 150 států. Ovlivňuje pouze vyhodnocení. Souhrn ukazuje také první otevření, první boj, maxima a počet dní s nejméně 150 účastníky. Při změně herních pravidel se změny průběhu hodnotí samostatně. Pro kontrolu čistých optimalizací patří na obě strany porovnání stejná pravidla.

Delší příklad s `--min-contact-pairs 60 --min-contact-days 30` vyžaduje 30 po sobě jdoucích dní, kdy ve válce zůstává alespoň 150 států a každý den bojuje alespoň 60 různých dvojic sousedů. Jednotlivé dvojice se mohou měnit. Pokles pod kteroukoli mez přeruší řadu. Souhrn uvádí použitý práh `contact_pair_threshold` i nejdelší takovou řadu `longest_contact_streak`. Bez zadaného prahu se délka řady počítá od jedné bojující dvojice.

## Kontrola změn v bojích a přesunech

U optimalizací vybavení na frontě lze porovnat verze `266a912` a `cc99f7a`. V každé verzi spusťte odpovídající příkaz po sestavení Release. Pro porovnání dvou různých sestavení použijte samostatné adresáře.

```bash
python3 scripts/check-performance.py .local/pred --cases coalition:181 --workers 2 --seed 137 --checkpoint-every 31 --verify-reload 155 --min-contact-pairs 60 --min-contact-days 30
python3 scripts/check-performance.py .local/po --cases coalition:181 --workers 4 --seed 137 --checkpoint-every 31 --min-contact-pairs 60 --min-contact-days 30
```

Shodovalo se všech pět průběžných otisků a celé soubory `*.fronts.csv`, `*.strength.csv` a `*.operations.csv`. Obě sestavení i běh po načtení uložené hry skončily otiskem `5397B6C9734916FC126FF9CFC8200601AB3B8EE1FDA07F71AA46EB4924F18B65`. Celkové alokace klesly z 20,63 na 19,66 GB. Lišil se počet pracovníků, proto tento běh slouží hlavně ke kontrole shody výsledků.

V roční zkoušce `cc99f7a` se semenem 42, dvěma pracovníky a načtením po kroku 310 platilo následující.

| Ukazatel | Výsledek |
|---|---:|
| První otevření fronty | 4. 1. 2000 |
| První boj | 5. 1. 2000 |
| Dní s alespoň 150 účastníky | 183 |
| Nejvíce současně otevřených front | 138 |
| Nejvíce front s bojem za den | 126 |
| Nejvíce sousedních dvojic v boji při alespoň 150 účastnících | 82 |
| Nejdelší řada dnů s alespoň 150 účastníky a 60 bojujícími dvojicemi | 121 |

Po 365 krocích měly nepřerušená i znovu načtená hra otisk `3A7A7C9B536AB7CB283C8A2EAD994446D5E84DD26BAD7C45E464C63C83F379BE`. Při změně pravidel, například při opravě sdílení zásob, se může změnit i výsledek války. Pak ověřte opakovatelnost na nové verzi a každou opravu posuďte podle počtů lidí, dostupné kapacity a skutečné polohy jednotek.

## Kam státy poslaly vojáky

Soubor `*.operations.csv` umožňuje porovnat národní plány s přidělenými jednotkami. Týká se stejných otevřených front jako `*.fronts.csv`.

| Sloupec | Co se počítá |
|---|---|
| `budget_sectors` | Záznamy o sektorech v národních plánech včetně nulových přídělů. |
| `land_contingents`, `under_50` | Dvojice stát a fronta s přiděleným pozemním vojskem včetně posil na cestě. Druhý údaj počítá případy s méně než 50 lidmi v součtu za celý kontingent. Hranice slouží jen k vyhledání drobných oddílů. |
| `marches`, `past_due` | Pohybové rozkazy těchto jednotek a z nich ty, jejichž odhad příjezdu leží v minulosti. Zámořská přeprava má vlastní časový plán. |
| `local_parties` | Počet různých států v roli místního protivníka na alespoň jedné frontě bez příměří. |
| `reports_on_opponent`, `reports_in_region` | Kolik z těchto států má využitelné letecké hlášení o přímém protivníkovi nebo v některém z vlastních bojových regionů. Oba ukazatele se počítají zvlášť. Loď na cestě se nepočítá jako přítomná v cíli. |

## Kontrola na stejných pozicích

Pro samostatnou kontrolu rozkazů posloužily dvě uložené pozice z jedné koaliční války ve verzi `2e01427`. Níže uvedené počty patří k těmto pozicím. Po změně pravidel mohou nové kampaně dojít ke stejnému datu s jinými hranicemi i počty vojáků.

| Stav na konci dne | Účastníci | Otevřené fronty | Fronty v boji | Dvojice sousedů v boji |
|---|---:|---:|---:|---:|
| 14. 4. 2000 | 176 | 128 | 112 | 72 |
| 30. 6. 2000 | 170 | 117 | 116 | 77 |

Při rozdělení dopravy může ze stejného mateřského útvaru zbýt několik příliš malých skupin. Po odeslání ostatních kolon se mohou spojit do družstva na jedné z původních tras. Stále musí zbývat místo v cílovém sektoru, na silnici i v přepravním rozpočtu. V porovnání s `5495abb` se v dubnu zachovalo všech 201 původních přesunů přidělených společným plánem a v červenci všech 218. V obou případech mohlo následující ráno vyrazit šest dalších skupin, celkem 78 a 64 lidí.

Při vyhodnocení klamného útoku rozhoduje skutečná přítomnost obou armád. V červnové pozici splnilo tuto podmínku 12 z 22 původně započtených akcí. Devět z těchto dvanácti se odehrálo na frontě vedené jinou dvojicí států. Porovnání samotných názvů bojujících stran by tedy vyřadilo i účinnou spolupráci spojenců.

Vliv sousedních front vychází z posledního dokončeného dne. Starý výkaz po přerušení bojů zůstává v historii. Testy v `WorldIntegrationTests.FrontReports.cs` ověřují také příměří, postup bez odporu, neuskutečněný příjezd posil a rozdíl mezi zpravodajským hlášením a skutečnou účastí v boji.

## Čtení historie na velkém bojišti

Od verze 9 databáze SQLite ukládá hra pro nový den boje vedle úplného výkazu ve formátu JSON se Zstandardem i stručný přehled pro mapu a časovou řadu. Při prvním otevření se přidá sloupec `battle_days.overview`. Starší řádky se nepřepisují. Pokud přehled chybí, hra ho odvodí z původního JSON. Před návratem ke starší verzi hry je potřeba použít zálohu databáze pořízenou před aktualizací.

Detail zvoleného boje a výchozí odpověď `/battles/{battleId}/history` zachovávají všechny údaje. Parametr `timeline=true` vrací podklady pro graf, vývoj kontroly území, incidenty a příjezdy posil podle státu. Pro každý den platí stejný výběr větve hry, data, horní meze `through` a počtu výkazů `limit`. Poslední známou linii z dřívějšího dne lze zobrazit i za klidu zbraní. Do počtu právě bojujících front se započítá jen v den kontaktu.

V lokální kontrole jsme vzali 154 bojišť jedné koaliční války z 30. června, z toho 152 s linií. Pro porovnání obou cest čtení jsme v dočasné databázi vytvořili i starší den se stejnou skladbou sil a odlišným stavem. Při výběru dne mezi uloženými stavy klesl počet dotazů na výkazy ze 154 na 1 pro seznam a ze 154 na 2 pro detail. Serializované odpovědi se přesně shodovaly. Do počtu nezahrnujeme společné vyhledání uloženého světa.

Pro zátěžovou kontrolu grafu jsme přiřadili 31 největších výkazů z jednoho dne postupně 31 datům jedné modelové bitvy. Vzorek tedy nepopisuje skutečný měsíční průběh této bitvy. Vstup obsahoval skutečnou výzbroj, přesuny a incidenty z linií, bez samostatných výpočtů bojů a účastnických tabulek. Výsledný JSON měl 13 227 548 bajtů ve výchozím režimu a 52 255 bajtů v režimu časové řady. Ve všech 31 pohledech se na obou stranách shodovaly výsledky výpočtů klienta pro kontrolu území, změny směru postupu, stav techniky, škody i doručené posily.
