# Publikace herního dne

## Provoz

V běžném světě odpovídá 24 hodin skutečného času 91,25 herního dne. Jeden den má tedy přibližně 947 sekund. Server využívá poslední část tohoto intervalu k přípravě jediného následujícího dne. Rozlišuje běžný den, den s válkou, měsíční a roční uzávěrku. Podle délky předchozích výpočtů mění předstih až do 12 sekund. Když se blíží termín pro odpověď, hlasování nebo volby hráčova státu, ponechá celý den otevřený a výpočet spustí při jeho konci. Při rychlostech nad 60 dní za minutu zůstává původní dávkový režim.

Před spuštěním výpočtu se hráčské zásahy zpracují hned. Po spuštění přijímá server rozhodnutí vlády, placené zásahy, nástupy do funkce, odchody a zakládání států do fronty v SQLite. Po zveřejnění dne provede čekající rozhodnutí v pořadí přijetí, ještě před dalším výpočtem. Při novém ověření může žádost zamítnout, například po zániku mandátu. U placených příkazů se přitom uvolní rezervované kredity. U návrhů vlády se lhůta počítá od podání. [Popis rozhraní a obnovy](ARCHITECTURE.md#time-consistency-and-storage)

Předvýpočet lze vypnout nastavením `Simulation:PrepareDays=false` nebo proměnnou prostředí `Simulation__PrepareDays=false`. Čekající pokyny se i tak zpracují. Přechod na databázové schéma 11 zachovává rozehranou hru. Před nasazením zálohujte databázi, starší binární soubor schéma 11 neotevře.

## Postup měření

Z kořene repozitáře spusťte jednotlivé varianty postupně na stejném stroji.

```bash
export DOTNET_PROCESSOR_COUNT=4
dotnet run -c Release --file scripts/benchmark-day.cs -- 45 60 baseline
dotnet run -c Release --file scripts/benchmark-day.cs -- 45 60
dotnet run -c Release --file scripts/benchmark-day.cs -- 32 -4 baseline
dotnet run -c Release --file scripts/benchmark-day.cs -- 32 -4
```

Skript používá celý World 2000, kalendář od 1. ledna 2000 a dočasnou SQLite se standardní kompresí. Nejprve zahřeje samostatný svět včetně uzávěrky. Čas měří od plánovaného konce dne do návratu serverového kroku po uložení a zveřejnění světa. Původní režim používá pravidelný 100ms interval, nový režim přizpůsobí poslední probuzení hranici dne. V rychlosti 60 probíhá měření ve skutečném čase. V rychlosti −4 test přeskočí dlouhé čekání a ponechá poslední dvě sekundy běžného dne a 12 sekund před uzávěrkou. CSV uvádí i počet dní zveřejněných najednou při dohánění. Měření nezahrnuje síť a vykreslení prohlížeče.

## Výsledky

Linux, .NET 11.0.1, čtyři logické procesory. Jeden běh na variantu včetně jedné měsíční uzávěrky. Čas CPU se sčítá přes všechna vlákna. Alokace jsou celkový objem spravovaných alokací během měření.

| Režim | Medián (ms) | Průměr (ms) | P95 (ms) | Uzávěrka (ms) | Maximum (ms) | CPU (s) | Alokace (MB) | Vrchol paměti procesu (MB) |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Běžné tempo, původní | 115,5 | 275,8 | 489,8 | 4676,4 | 4676,4 | 24,94 | 548,6 | 791,8 |
| Běžné tempo, předvýpočet | 17,1 | 49,5 | 72,2 | 934,8 | 934,8 | 23,29 | 565,3 | 806,6 |
| 1 den/s, původní | 156,0 | 369,9 | 2207,6 | 3752,5 | 3752,5 | 26,70 | 616,7 | 807,7 |
| 1 den/s, předvýpočet | 15,6 | 200,1 | 1673,4 | 3142,9 | 3142,9 | 26,45 | 628,0 | 821,8 |

Při běžném tempu se medián zpoždění snížil přibližně o 85 % a při jednom dni za sekundu o 90 %. První den po uzávěrce dostal při pomalejších rychlostech předstih alespoň 1,6 s. Jeho zpoždění kleslo v běžném tempu ze 490 na 17 ms. V rychlém režimu zbývá na přípravu nejvýše sekunda. Pokud závěr měsíce vyžaduje několik sekund, hodiny část zpoždění přenesou na další dny. Při dohánění mohou tyto dny dorazit v jedné dávce.

Cílem je posunout práci před hranici dne. Samotné modely a závěrečný zápis do SQLite stále vyžadují výpočetní čas. Čas CPU mezi jednotlivými běhy kolísal. Při jednom dni za sekundu se ve finálním porovnání lišil o méně než 1 %, objem alokací vzrostl o 1,8 %. Při běžné rychlosti vzrostl objem alokací o 3,1 %. Souběžné vyhodnocení hráčského pokynu může navíc vyžádat samostatnou instanci výpočetního modelu. Časový test probíhal bez hráčských zásahů. Nezahrnoval roční archivaci ani mimořádně rozsáhlou válku.

## Kontrola výsledků

Skript se po uložení znovu připojí k databázi a porovná celý načtený `WorldState` se zveřejněným stavem. Při výpočtu SHA-256 se třídí pouze klíče objektů JSON. Pořadí prvků v polích i číselné zápisy se zachovávají. U obou režimů vyšly tyto shodné otisky.

- 32 dní, `41F64DB434C506E5436DE25627CA1FB6FA9945A5894F9CBA3B10C856EB4C886C`
- 45 dní, `A1837B6B50C5B5B3FA3835B88B5A2160DAFFBC6B4E5EB988D54EFD0234DDFA7C`

Samostatné porovnání s původním sestavením `c6e26c6` zahrnovalo výchozí stav a dny 1, 30, 31 a 45. Ve všech pěti bodech souhlasily hodnoty i pořadí položek v polích. Časové údaje plánovače a identifikátory nových her nejsou součástí `WorldState`.

Záměrnou změnou je den provedení pokynu přijatého během výpočtu. Test s 20 účty porovnává výsledek po zpracování fronty s nezávislým postupným provedením týchž pokynů ve stejném pořadí na počátku nového dne. Při porovnání páruje náhodně generovaný identifikátor události s příslušnou účtenkou. Zvlášť se ověřuje přesná shoda částek, statistických změn i všech ostatních polí. Při samostatném testu `npm run bench:observers -- --push` obdrželo všech 20 klientů právě jednu aktualizaci za každý z pěti ručních kroků a za uzávěrku.
