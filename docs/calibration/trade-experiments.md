# Kontrola světového obchodu

[Mechanika a původ dat](../TRADE.md) · [Roční výsledky](trade-annual.csv) · [Krizové scénáře](trade-episodes.csv)

## Postup

Kontrola používá běžnou denní simulaci World 2000 se zapnutými událostmi. Pro každé semeno se samostatně zakládá svět a deset krizových scénářů. Dlouhý běh uzavírá všech 312 měsíců od ledna 2000 do prosince 2025. Krizový běh má dva výchozí měsíce, pět měsíců se změnou podmínek a dva měsíce po uvolnění. U válek rozhoduje o pokračování bojů simulace. Krizové podmínky zadává pouze CLI. Běžné hry nemají nastavenou zemi ani datum otřesu.

```sh
dotnet build src/WorldSim.Cli -c Release
mkdir -p .local/trade/worlds .local/trade/episodes
for seed in 42 2000 2047
do
  dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll trade-audit data/scenarios/00-world.json 312 "$seed" world > ".local/trade/worlds/world$seed.csv"
  dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll trade-audit data/scenarios/00-world.json 9 "$seed" control > ".local/trade/episodes/control$seed.csv"
  dotnet src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll trade-audit data/scenarios/00-world.json 9 "$seed" stress > ".local/trade/episodes/stress$seed.csv"
done
python3 scripts/trade-calibration.py .local/trade/worlds .local/trade/episodes docs/calibration
```

Příslušný název ze sloupce Scénář lze předat místo `stress` pro samostatné opakování. Proces s jednotlivým scénářem vrací stejný formát jako dávkový běh.

| Scénář | Zásah | Co měří sloupce before, during a lastTwo |
| --- | --- | --- |
| world | Běžný vývoj včetně spontánních konfliktů | Samostatná tabulka ročních výsledků |
| cars | Zvýšení váhy české poptávky a německé nabídky vozidel a součástek | Český dovoz těchto výrobků z Německa |
| duties | Dodatečná sazba USA na zboží z Číny ve výši 35 procentních bodů | Nákupy USA z Číny včetně služeb |
| chips | Vyhlášení války Číny Tchaj-wanu | Vývoz polovodičů z Tchaj-wanu do všech zemí |
| energy | Rusko omezí vývoz energie do deseti evropských zemí o 95 % | Faktury za energii z Ruska u daných odběratelů |
| suez | Uzavření Suezského průplavu | Podíl uzavřené kapacity |
| hormuz | Omezení Hormuzského průlivu o 90 % | Podíl uzavřené kapacity |
| inland | Odříznutí nákladního tranzitu Ugandy v průmyslovém koši | Dovoz 15 skupin fyzického zboží |
| island | Izolace Palau na testovaných trzích | Dovoz všech 20 skupin |
| currency | Nedostatek deviz Argentiny, dostupných 35 % rozpočtu na nákupy | Dovoz všech 20 skupin |
| war | Rusko, Čína, Indie, Brazílie, Írán, Mexiko, Egypt a JAR proti USA, Austrálii, Argentině, Británii, Kanadě, Francii, Německu a Japonsku | Dovoz USA z Ruska a Číny |

## Význam hodnot

Roční nominální výkon, zahraniční obchod, zásoby rezerv a faktury jsou v milionech běžných USD. Výkon a obchod jsou součty měsíčních hodnot. Rezervy zachycují stav po prosincové uzávěrce. Sloupce s příponou `Observed` sčítají kladné dostupné údaje ze souboru [world-reference.csv](world-reference.csv). Počet pokrytých zemí je vedle každého součtu. V roce 2025 schází například obchod USA. Historická řada má rozdílné pokrytí zemí, a proto samotné porovnání součtů neurčuje přesnost jednotlivých ekonomik. Reálný HDP ve stálých cenách z referenčního souboru nelze přímo srovnávat s nominálním výkonem.

Krizové sloupce `before`, `during` a `lastTwo` uvádějí průměry za měsíce 1–2, 3–7 a 8–9. Sloupce `control` a `controlLastTwo` obsahují stejný ukazatel bez zadaného zásahu za měsíce 3–7 a 8–9, `difference` je rozdíl mezi `during` a `control`. Kontrolní běh musí zopakovat všech devět měsíců dlouhého běhu pro všechny zveřejněné ukazatele kromě času výpočtu. Změny objemu fakturace, přepravní doby a podílu nepokryté potřeby se počítají proti stejným pěti měsícům bez zadaného zásahu při stejném semeni. Tím se oddělí část sezónnosti a růstu obchodu. Doba představuje průměr za trasy vážený hodnotou faktur ve dnech. Údaje z testů zboží a služeb nezahrnují samostatné faktury za elektřinu, paliva, jídlo, strategické suroviny a zbrojní zakázky. Souhrnné roční dovozy a vývozy tyto účty zahrnují.

Každý měsíc se ověří peníze na straně dodavatelů a odběratelů, strop nákupů, uzávěrka skladů, zásilky na cestě, shoda meziregionálních dodávek, konečnost cen a mez koncentrace. Souhrnný skript kontroluje i délku řad, výchozí shodu krizových scénářů s příslušným světem, uzavírání průplavů, začátek bojů a návrat dodávek do Ugandy a na Palau. Největší účetní rozdíl udává `maxError`.

## Změny po zkušebních bězích

- Odběr dříve dovezeného zboží pro reexport příliš rychle vyčerpal sklad. Doplnění nyní zohledňuje cílové dny, již vyslané zásilky a zbývající domácí výrobní možnosti.
- Interní ukazatel omezených původních smluv nezachytil skutečný tok energie po výměně dodavatele. Kontrola proto sčítá faktury za energii od zvoleného vývozce. Při kontrole směru byl opraven také zadavatel vývozního omezení. Nová kontrola vyžaduje všech deset aktivních omezení.
- Při doplnění sporu nebo změně hranic se znovu sestavují služby simulace. Původní experiment při tom ztratil zadaný zásah. Opakování přenáší podmínky i jejich ukončení do aktuální instance a přímo kontroluje, zda byly účinné. Původní neúčinné pokusy do výsledků nevstupují.

## Párové srovnání krizí

Tabulka uvádí mediány tří semen. Peněžní údaje jsou měsíční průměry v milionech USD. Sloupce s kontrolou měří stejnou vazbu v běžném světě. Změna je medián procentních změn vypočtených zvlášť pro každé semeno. Podíl dvou mediánů se od ní může lišit.

| Sledovaný tok | Kontrola 3–7 | Zásah 3–7 | Změna | Kontrola 8–9 | Scénář 8–9 |
| --- | ---: | ---: | ---: | ---: | ---: |
| Německá vozidla a díly pro Česko | 105,17 | 259,66 | +146,9 % | 113,56 | 124,88 |
| Nákupy USA z Číny při zavedení cel | 3 411,22 | 1 847,02 | −45,9 % | 3 898,78 | 3 780,51 |
| Vývoz čipů z Tchaj-wanu | 774,39 | 755,30 | −2,9 % | 841,71 | 720,39 |
| Ruská energie pro deset odběratelů | 2 427,40 | 633,67 | −73,9 % | 2 448,71 | 2 007,57 |
| Fyzické zboží do Ugandy | 101,43 | 0 | −100 % | 104,70 | 95,09 |
| Zboží a služby do Palau | 6,64 | 0 | −100 % | 7,04 | 6,29 |
| Zboží a služby do Argentiny | 2 455,83 | 824,16 | −66,4 % | 2 539,88 | 2 337,55 |
| Nákupy USA z Ruska a Číny ve válce | 3 647,98 | 0 | −100 % | 4 154,09 | 0 |

- Uzavření Suezu prodloužilo průměr za fakturované trasy o 1,53 dne a snížilo hodnotu obchodů v koši o 0,53 %. V případě Hormuzu hodnota klesla o 0,17 % a průměrná délka dokončených obchodů o 0,10 dne. Do průměru vstupují jen uskutečněné obchody. Vypadnutí vzdálených dodávek může průměr zkrátit. Z tohoto ukazatele nelze vyvozovat rychlejší průjezd úžinou ani změnu světového obchodu s ropou.
- U polovodičů by prosté srovnání s lednem a únorem ukázalo růst. Vůči stejným měsícům bez války klesl celkový vývoz ve všech třech světech. Válka sama neznamená úplnou námořní blokádu. Část výroby dál nachází jiné odběratele.
- V koaliční válce klesla celosvětová fakturace sledovaného koše o 1,41 % a podíl neuspokojené potřeby vzrostl o 0,72 procentního bodu. U obou válečných scénářů trval konflikt hlavních stran i na konci sledování. Poslední dva měsíce zde zachycují pokračování bojů.
- U krizí se shodovalo prvních devět měsíců kontrolního světa se začátkem dlouhého běhu pro každé semeno. Samostatné opakování prvního roku se semenem 2000 reprodukovalo všech 21 sloupců kromě samostatně měřeného času výpočtu.

## Dlouhý běh 2000–2025

Semena 42, 2000 a 2047 dala celkem 78 ročních pozorování a 30 devítiměsíčních krizových epizod. Do vyhodnocení vstoupilo 36 711 herních dnů. U všech 1 206 měsíčních uzávěrek se ve vypsané přesnosti rovnaly světové dovozy a vývozy. Největší numerický rozdíl v dílčích bilancích byl 5,239 × 10⁻¹⁰ milionu USD. Zvláštní kontrolní opakování se do těchto počtů nezapočítávají.

Údaje v tabulce jsou mediány za tři světy v bilionech běžných USD. V závorkách je počet ekonomik s kladným pozorováním v historické řadě. Pokrytí objednávek je podíl skutečné fakturace na schváleném rozpočtu dvaceti trhů. Poslední sloupec udává průměr měsíčních podílů neuspokojené potřeby po započtení zásob a domácí výroby.

| Rok | Nominální výkon | Vývoz | Vývoz v referenci | Rezervy | Rezervy v referenci | Pokrytí objednávek | Neuspokojená potřeba |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 2000 | 33,74 | 7,42 | 7,34 (157) | 2,09 | 1,77 (167) | 93,94 % | 0,65 % |
| 2005 | 41,93 | 13,36 | 12,11 (161) | 3,91 | 3,96 (168) | 98,96 % | 0,31 % |
| 2010 | 53,35 | 20,65 | 17,83 (164) | 5,64 | 8,92 (172) | 99,13 % | 0,07 % |
| 2015 | 58,92 | 24,73 | 20,03 (171) | 7,09 | 10,40 (173) | 98,01 % | 0,61 % |
| 2020 | 66,34 | 27,73 | 21,26 (170) | 8,23 | 11,98 (169) | 95,09 % | 2,15 % |
| 2024 | 67,86 | 29,07 | 30,11 (163) | 8,41 | 12,16 (161) | 98,28 % | 1,03 % |
| 2025 | 69,45 | 29,31 | 27,08 (135) | 8,71 | 12,46 (129) | 97,22 % | 1,40 % |

V roce 2024 byl vývoz jednotlivých běhů mezi 26,13 a 29,96 bilionu USD. Medián se pohyboval 3,4 % pod dostupným historickým součtem, zatímco v roce 2020 jej o 30,4 % převyšoval. Devizové rezervy se od roku 2010 držely ve vybraných letech přibližně třetinu pod referencí. V roce 2024 dosáhl rozdíl 30,8 %. Jde o přetrvávající odchylku dlouhodobé úrovně rezerv i při vyrovnaných měsíčních účetních tocích.

Sloupec `economies` počítá země s obchodním účtem při prosincové uzávěrce. Při startu jich bylo 198, v prosinci 2025 jich podle semene bylo 255, 292 a 265. Hranice se v průběhu hry mění. Rozdělení státu může převést část dosavadního vnitrostátního odbytu do zahraničního obchodu. Odchylky součtů proto nelze zaměňovat za chybu na stálém vzorku zemí. Přesné porovnání by vyžadovalo sledovat stejné územní celky i po změně hranic a rozlišit zadržování deviz centrální bankou od soukromých zahraničních aktiv.
