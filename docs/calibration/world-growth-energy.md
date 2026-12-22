# Kalibrace růstu HDP, těžby a výroby elektřiny

**Varianta `industry` snížila celkovou chybu v letech 2018–2025 o 5,07 %. Kontrolou převratů neprošla.** Proto je dostupná jako [volitelná sada parametrů](world-growth-energy.json). Ve výchozí hře zůstává nastavení z [předchozí optimalizace](world-optimizer-36.md).

| Období | Seed | Výchozí skóre | Varianta `industry` | Změna chyby |
| --- | ---: | ---: | ---: | ---: |
| 2000–2017 | 2000 | 0,959711 | 0,942417 | −1,80 % |
| 2000–2017 | 42 | 0,981078 | 0,961238 | −2,02 % |
| **2000–2017** | **Oba** | **0,970395** | **0,951827** | **−1,91 %** |
| 2018–2025 | 2000 | 1,849223 | 1,756830 | −5,00 % |
| 2018–2025 | 42 | 1,844557 | 1,749600 | −5,15 % |
| **2018–2025** | **Oba** | **1,846890** | **1,753215** | **−5,07 %** |

## Kontrolní období 2018–2025

Skóre kleslo u 20 z 31 ukazatelů a vzrostlo u 11. Všechny účetní kontroly a původní historické limity pro jednotlivé roky a země prošly. U dovozu v roce 2017 byla rezerva malá. Pro seed 2000 byl medián absolutní chyby 32,97 % při limitu 33,04 %.

| Ukazatel | Změna skóre | Průměr ročních mediánů absolutní chyby před úpravou | Po úpravě |
| --- | ---: | ---: | ---: |
| Kumulativní růst reálného HDP | −2,79 % | 35,04 p. b. | 34,81 p. b. |
| Produktivita práce | −0,81 % | 19,03 % | 18,61 % |
| Těžba ropy | −46,81 % | 113,02 % | 54,38 % |
| Těžba plynu | −12,20 % | 72,96 % | 66,52 % |
| Podíl nízkouhlíkové výroby | −7,94 % | 27,39 p. b. | 25,18 p. b. |
| Celková výroba elektřiny | +1,11 % | 21,56 % | 21,77 % |
| Dovoz | +1,29 % | 35,68 % | 36,59 % |
| Počet obyvatel | −0,76 % | 4,55 % | 4,48 % |

U ropy a plynu uvádím symetrickou chybu. Je to dvojnásobek absolutního rozdílu vydělený součtem absolutních hodnot s minimálním jmenovatelem 1 TWh. Pro těžbu je v kontrolním období k dispozici sedm roků na každý seed. Ostatní řádky vycházejí až z osmi roků. Zdrojové řady a jejich pokrytí popisuje [společný audit](world-domains.md#historické-řady).

Nejvíc pomohla oprava předčasného vyčerpání ložisek. V kontrolních letech klesl počet případů, kdy model vykázal nulovou těžbu ropy při kladné historické produkci, z 216 na 26 přes obě posloupnosti. Chyba těžby se snížila v 36 ze 49 zemí. Přetrvávají velké rozdíly mezi jednotlivými producenty. V Kanadě klesl medián absolutní symetrické chyby z 200 % na 118 %, v Austrálii vzrostl ze 42 % na 82 %.

U růstu reálného HDP se medián absolutní chyby zlepšil ve 108 ze 193 zemí. V Palau klesl z 26,64 na 21,81 procentního bodu. V USA, Číně i Ugandě se naopak zvýšil. Vývoj závisí současně na zaměstnanosti a produkci na pracovníka. U vyspělých zemí se v roce 2017 ve výchozí variantě zhruba devítiprocentní nadhodnocení produktivity částečně vyrušilo s podhodnocením růstu zaměstnanosti. Růst zaměstnanosti zde vychází nepřímo z poměru indexů reálného HDP a produktivity.

## Proč varianta neprošla

Při seedu 2000 se roční absolutní chyby počtu úspěšných i neúspěšných převratů nezměnily. U seedu 42 vzrostl součet absolutních chyb úspěšných převratů za osm let o jednu událost a neúspěšných o dvě. Obě skóre tím překročila tříprocentní toleranci. Jde o chybu ročních počtů za celý svět. Z tohoto rozdílu nelze určit, že v simulaci přibyly právě tři převraty.

## Dodatečné ověření bez dalšího ladění

Po vyhodnocení původní dvojice jsem přidal seedy 777 a 2026 z dřívějších kontrol repozitáře. Parametry i tolerance zůstaly stejné. [Výsledky všech čtyř běhů pro každé nastavení](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/world-growth-energy-expanded.csv) potvrzují pokles celkové chyby v kontrolních letech z 1,848721 na 1,749399 (−5,37 %). Skóre růstu HDP kleslo o 2,10 %, ropy o 48,49 %, plynu o 12,60 % a nízkouhlíkové výroby o 9,05 %. Skóre celkové výroby elektřiny vzrostlo o 0,64 %, dovozu o 1,14 % a populace o 0,21 %.

U úspěšných převratů se chyba zvýšila o 5,71 % a u neúspěšných o 6,90 %. Roční odchylky se kontrolují jednotlivě. Následující tabulka uvádí přímo počty událostí za osm let, aby bylo zřejmé, kterým směrem se změnila simulace.

| Seed | Úspěšné před | Úspěšné po | Neúspěšné před | Neúspěšné po |
| --- | ---: | ---: | ---: | ---: |
| 2000 | 6 | 6 | 10 | 10 |
| 42 | 9 | 4 | 6 | 8 |
| 777 | 12 | 7 | 4 | 4 |
| 2026 | 8 | 8 | 7 | 7 |

[Rozdíly v ročních počtech převratů po zemích](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/world-growth-energy-coups.csv) vznikly pouze na Seychelách, v Bahrajnu a v simulovaném nástupnickém státě na severu Kypru (`REG-CYN`). Historická řada má za stejné období 14 úspěšných a 8 neúspěšných pokusů. Další kontrola by měla odlišit opakované převraty ve stejném státě od prvního převzetí moci a prověřit vliv ekonomických podmínek na loajalitu armády. Tato kalibrace pravidla převratů nemění.

Pro seed 2000 jsem ověřil i opakování celých 26 let v nové verzi CLI. Výchozí běh přesně reprodukoval všechny uložené vzorky dosavadní hry. Běh se souborem parametrů přesně reprodukoval všechny vzorky vybrané varianty včetně pokračování z mezistavu.

## Jak funguje varianta `industry`

- **Růst reálného HDP**. Po prvních pěti letech mohou industrializující se ekonomiky přebírat postupy dodavatelů, i když ještě nemají plně mechanizovanou výrobu. [Výpočet produktivity](../../src/WorldSim.Simulation/DevelopmentModel.cs) vychází z posledních dvanácti měsíců výroby a zaměstnanosti. Dodatečný příspěvek do ročního trendu dosahuje nejvýše 0,035 při plném využití všech předpokladů. Vyžaduje investice nad 8 %, dostupné vstupy, dovednosti a funkční zásobování. Při výstupu na pracovníka od 2 000 USD v cenách výchozího roku nebo při 2,6násobku vlastní počáteční produktivity mizí.
- **Ropa a plyn**. [Průzkum okolí existujících polí](../../src/WorldSim.Simulation/FieldDevelopment.cs) může zvýšit prokázané vytěžitelné zásoby. Vyžaduje kladnou výchozí těžbu, doložené zásoby při startu a dosud nevyčerpané ložisko. Výnos průzkumu klesá s rostoucí zásobou a při zásobě na 20 let počáteční těžby mizí. Po pěti letech se průzkum rozbíhá po dobu 36 měsíců, od 16. roku jeho výnos exponenciálně klesá. Závisí na technologii, ceně a možnostech financování. [Měsíční účet](../../src/WorldSim.Simulation/PowerMarket.cs) nové zásoby započte jednou. Specifické projekty mají přednost. Objem produkce dál omezuje těžební kapacita.
- **Elektřina**. Po úvodních pěti letech mají vítr a fotovoltaika [společný limit pro připojování](../../src/WorldSim.Simulation/PowerGridMarket.cs). Rozestavěné projekty využívají část limitu až do dokončení. Kapacita přípojek závisí na zkušenosti sítě, technologii, energetické politice a výpadcích. Pro plánování rezerv se započítává 80 % dostupného výkonu větru a 75 % slunce. Skutečná výroba nadále závisí na počasí, provozuschopnosti a poptávce.

Všechny koeficienty jsou modelové předpoklady společné pro země se stejnými podmínkami. Do simulace nevstupují budoucí historické hodnoty. Nové zdroje dat nebyly potřeba.

## Výběr a kontrola

Základem byla [varianta 34 z optimalizace 36 parametrů](world-optimizer-36.md) s `PowerEfficiencyGain = 0.00087`. Všech 12 variant začalo s 198 zeměmi v lednu 2000, každá ve dvou bězích se seedy 2000 a 42. Po každé dvojici variant jsem zohlednil výsledky do roku 2017 při návrhu dalších úprav. Experimenty kombinovaly více změn, takže celkový rozdíl nelze připsat jednomu koeficientu.

| Varianty | Co se zkoušelo |
| --- | --- |
| `energy`, `combined` | Zdražení dalších přípojek v rozhodování o investicích, průzkum ropy a ve druhé variantě i úprava produktivity po úvodním období |
| `grid`, `flexible` | Sdílená kapacita přípojek s různou rychlostí růstu a zpomalení produktivity při nízkých reinvesticích |
| `reserve`, `gradual` | Záloha na kolísání výroby a různé prahy zpomalení produktivity zemědělských ekonomik |
| `targeted`, `orders` | Užší okruh příjemců přenosu výrobních postupů a ve druhé variantě zvýšení `FarmExpansion` z 0,90 na 1,00 |
| `appraisal`, `cautious` | Snížení koeficientu průzkumu ropy z 0,85 na 0,60 a 0,45 |
| `fields`, `industry` | Společný postup pro ropu a plyn s koeficienty 0,65 a 0,80. Druhá varianta mírně rozšířila možnosti připojení elektráren a vynechala zpomalení zemědělských ekonomik. |

Nejnižší průměr při ladění měla varianta `grid`. Zhoršila však skóre celkové výroby elektřiny o 5,64 % a překročila další limity. Jediná varianta `industry` prošla všemi kontrolami z let 2000–2017. Pětiletý audit pro seed 2000 měl přesně shodné vzorky s předchozím nastavením. Pro vybranou variantu jsem obnovil oba uložené stavy z ledna 2018 a ověřil, že se při pokračování nezměnily dřívější vzorky.

Kritéria zůstala stejná jako v předchozí optimalizaci. [Souhrnné skóre](../../scripts/world_metrics.py) je průměrem 31 normalizovaných chyb. U každého ukazatele kombinuje medián absolutní chyby (65 %), její 90. percentil (25 %) a absolutní hodnotu mediánu podepsané chyby (10 %). Nižší skóre je lepší. Přijetí vyžaduje lepší průměr v obou obdobích, shodné pokrytí, zachované účetní rovnosti, historické limity a zhoršení každého ukazatele nejvýše o 3 % z větší z hodnot 0,1 a původního skóre. Dvě posloupnosti náhodných událostí a historické období používané už při předchozím vývoji omezují zobecnitelnost výsledků.

## Podklady

- [Průběh ladění](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/world-growth-energy-trials.csv) uvádí skóre po variantách, seedech a ukazatelích v období 2000–2017. Sloupec `flags` uvádí porušené limity.
- [Porovnání 31 ukazatelů](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/world-growth-energy-objectives.csv) obsahuje samostatné skóre pro obě období.
- [Roční chyby](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/world-growth-energy-annual.csv) uvádějí mediány absolutních chyb zemí pro každý rok, ukazatel a seed v původních jednotkách.
- [Výsledky po zemích](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/world-growth-energy-countries.csv) uvádějí mediány absolutních chyb v letech 2018–2025 přes oba běhy. Počet zahrnuje jen srovnatelné dvojice hodnot. Prázdné pole znamená chybějící srovnání.

## Zopakování porovnání

Tři nové koeficienty mají v registru výchozí hodnotu nula. `ManufacturingLearning` přijímá hodnoty do 0,05, `FieldAppraisal` a `GridPlanning` do 1. První určuje intenzitu přenosu postupů, druhý přírůstek vytěžitelných zásob vůči počáteční měsíční produkci a třetí sílu pravidel pro připojení a rezervu. Uvedená sada používá hodnoty 0,035, 0,80 a 1. Každý parametr lze zkoušet i samostatně.

Z kořene repozitáře lze zopakovat porovnání následujícím skriptem v Bashi. Před spuštěním dalšího pokusu zvolte novou složku. Pro rozšířené srovnání doplňte do seznamu seedů hodnoty 777 a 2026.

```bash
set -eu
dotnet build src/WorldSim.Cli -c Release
cli=src/WorldSim.Cli/bin/Release/net11.0/WorldSim.Cli.dll
world=data/scenarios/00-world.json
out=.local/growth-energy-01
mkdir -p "$out"/{before,after}
for seed in 2000 42; do
  dotnet "$cli" audit-all "$world" 9497 "$seed" > "$out/before/$seed.json"
  dotnet "$cli" audit-all "$world" 9497 "$seed" \
    --parameters docs/calibration/world-growth-energy.json --from-year 2000 \
    > "$out/after/$seed.json"
done
python scripts/world-optimizer.py --before "$out"/before/*.json \
  --reports "$out"/after/*.json --start 2000 --split 2017 --end 2025 \
  --tolerance 0.03 --out "$out/comparison"
cat "$out/comparison/decision.json"
```
