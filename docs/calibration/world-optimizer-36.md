# World 2000 – optimalizace 36 parametrů

**Varianta 34 prošla všemi kontrolami.** V letech 2018–2025 snížila celkovou chybu o 0,536 %. Nové výchozí nastavení zvyšuje `PowerEfficiencyGain` z 0,00075 na 0,00087. Zbývajících 35 parametrů zůstává stejných. Jde o koeficient měsíčního zlepšování [účinnosti využití elektřiny](../../src/WorldSim.Simulation/PowerMarket.cs). Skutečná změna účinnosti závisí také na financování, technologii, ceně elektřiny a prioritách vlády v oblasti životního prostředí.

| Období | Seed | Původní skóre | Varianta 34 | Změna chyby |
| --- | ---: | ---: | ---: | ---: |
| 2000–2017 | 2000 | 0,960214 | 0,959711 | −0,052 % |
| 2000–2017 | 42 | 0,982967 | 0,981078 | −0,192 % |
| **2000–2017** | **Oba** | **0,971591** | **0,970395** | **−0,123 %** |
| 2018–2025 | 2000 | 1,854832 | 1,849223 | −0,302 % |
| 2018–2025 | 42 | 1,858862 | 1,844557 | −0,770 % |
| **2018–2025** | **Oba** | **1,856847** | **1,846890** | **−0,536 %** |

## Co se změnilo v kontrolních letech

Skóre se zlepšilo u 19 z 31 ukazatelů, u 11 se zhoršilo a u neúspěšných převratů zůstalo stejné. Nejvíce k poklesu souhrnné chyby přispěly těžba ropy, podíl nízkouhlíkové výroby elektřiny, těžba uhlí a čistý dovoz elektřiny. Největší nárůst skóre měla míra vražd. Srovnání zahrnuje i nepřímé změny průběhu simulace. U dvou posloupností událostí nelze například změnu četnosti převratů spolehlivě přičíst účinnosti využití elektřiny.

Pro představu o velikosti odchylek tabulka uvádí průměr ročních mediánů absolutní chyby zemí přes dostupné roky a oba běhy. Souhrnné skóre zohledňuje také velké odchylky a směr chyby, takže se může vyvíjet jinak než samotný medián.

| Ukazatel | Původní nastavení | Varianta 34 |
| --- | ---: | ---: |
| Výroba elektřiny | 22,01 % | 21,56 % |
| Podíl nízkouhlíkové výroby | 27,62 p. b. | 27,39 p. b. |
| Počet obyvatel | 4,534 % | 4,546 % |
| Produktivita práce | 19,15 % | 19,03 % |
| Kumulativní růst reálného HDP | 34,83 p. b. | 35,04 p. b. |

U 111 zemí medián normalizované absolutní chyby klesl, u 85 vzrostl a u jedné se nezměnil. Ze 198 výchozích zemí chybí v porovnání Západní Sahara (`SAH`), pro kterou v kontrolních letech nebylo žádné srovnatelné pozorování. Ke zlepšení došlo například v Číně, USA, Ugandě a na Palau. V Česku se medián změnil z 1,09863 na 1,09865.

Nejvyšší skóre po změně má kumulativní růst reálného HDP (4,80). Další ladění by mělo ověřit, jak se na jeho odchylce v jednotlivých zemích podílí vývoj zaměstnanosti a produktivity. Velké rozdíly zůstávají i v těžbě ropy a skladbě výroby elektřiny.

## Jak probíhal výběr

Každá varianta začínala v lednu 2000 se 198 zeměmi World 2000. Použil jsem dvě stejné posloupnosti náhodných vstupů pro všechny varianty (seedy 2000 a 42). U každého z [36 parametrů](../../src/WorldSim.Simulation/CalibrationParameters.cs) jsem vyzkoušel zvýšení a snížení o desetinu povoleného rozsahu. Ve čtyřech dalších variantách se měnilo všech 36 parametrů současně. Jejich hodnoty určil generátor se seedem 31 z trojúhelníkového rozdělení s vrcholem ve výchozí hodnotě.

Ze [160 sledovaných ukazatelů](world-domains.md) má 31 srovnatelnou historickou řadu a váhu ve skóre. Pro každý ukazatel, rok a běh se kombinuje medián absolutní chyby (65 %), její 90. percentil (25 %) a absolutní hodnota mediánu podepsané chyby (10 %). Výsledek se vydělí [měřítkem ukazatele](../../scripts/world_domains.py) a zprůměruje přes dostupné roky a běhy. Ve výsledném průměru mají ukazatele stejnou váhu. Nižší skóre znamená menší chybu.

Při ladění v letech 2000–2017 snížilo chybu 17 ze 76 variant. Celkem 13 splnilo všechny limity, z nich dvě zlepšily i průměr. Varianta 34 snížila chybu o 0,123 %. Varianta 19 se snížením parametru obchodního úvěru `CreditShare` z 0,12 na 0,07 ji snížila o 0,090 %. Žádná ze čtyř společných změn neprošla limity.

Nejčastějšími překážkami byly dovoz v roce 2017 (25 variant), vývoz v roce 2003 (24), růst HDP Angoly v roce 2004 (20) a četnost neúspěšných převratů (16). Jedna varianta mohla překročit více limitů.

[Optimalizátor](../../scripts/world-optimizer.py) vybral variantu 34 před vyhodnocením let 2018–2025. Přijetí vyžaduje zlepšení průměru v obou obdobích, shodu dostupných pozorování, účetní rovnosti i dodržení historických mezí. Skóre žádného ukazatele nesmí v žádném období vzrůst o více než 3 % z větší z hodnot 0,1 a výchozího skóre ukazatele. Dva běhy a čtyři společné změny stačí k prvnímu posouzení citlivosti. Neprokazují nalezení globálního minima. Kontrolní roky už sloužily při dřívějším vývoji modelu.

## Kontrola ročních bilancí

Původní audit někdy připsal civilní oběti bojů z prvního ledna až do dalšího ročního výkazu. [Opravený audit](../../src/WorldSim.Cli/DomainAudit.cs) měří přírůstky kumulativních ztrát regionů mezi stejnými uzávěrkami jako světová bilance. Pravidla bojů i celkový počet obětí zůstaly stejné.

Při kontrole všech variant se v období ladění problém týkal jen Tádžikistánu ve variantách 62 a 75. Po novém výpočtu obou variant pro oba seedy zůstaly obě mimo limity. V kontrolních letech se chyba objevila v Demokratické republice Kongo, Iráku a Izraeli. Výchozí nastavení i variantu 34 jsem proto pro oba seedy znovu spustil od ledna 2000 do ledna 2026. Všechny čtyři běhy přesně reprodukovaly vzorky z období ladění. Mezi oběma nastaveními bylo možné porovnat 176 060 dvojic hodnot při ladění a 67 444 při kontrole. Samostatný běh bez souboru parametrů s novou výchozí hodnotou přesně reprodukoval všechny vzorky varianty 34 za roky 2000–2004 pro seed 2000.

## Podklady a opakování

- [Všechna nastavení](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/world-optimizer-36-trials.csv) obsahují parametry, skóre a důvody vyřazení za roky 2000–2017. Sloupec `frontier` označuje přípustné varianty, které jiná přípustná varianta nepřekonala bez zhoršení některého ukazatele.
- [Citlivost](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/world-optimizer-36-sensitivity.csv) uvádí 2 232 změn skóre pro jednotlivé parametry, oba směry a 31 ukazatelů.
- [Skóre po ukazatelích](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/world-optimizer-36-objectives.csv) porovnává výchozí nastavení a variantu 34. Sloupec `regression` se týká tříprocentní tolerance. Limity jednotlivých let se kontrolují zvlášť.
- [Výsledky zemí](https://github.com/divadss/geopolitician/blob/600381482aaac974fa3010e969cc6d41f4711742/docs/calibration/world-optimizer-36-countries.csv) uvádějí medián absolutní chyby po vydělení měřítkem ukazatele přes všechna dostupná pozorování země v letech 2018–2025 v obou bězích. Záporná změna značí zlepšení. Tento medián má jiné váhy než celkové skóre.

Výchozí model odpovídá revizi `52496f1c441f6d946693902eb0998c4cb122bd13` s výše popsanou opravou auditu. Pro přesné zopakování v této verzi nejprve v pracovní kopii nastavte výchozí `PowerEfficiencyGain` v `CalibrationParameters.cs` zpět na 0,00075. Z kořene repozitáře lze poté spustit stejný výběr do nové složky. Při měření jsem po vyhodnocení průběžně uvolňoval místo po pomocných CSV. Standardní příkaz je ponechá na disku.

```bash
dotnet build src/WorldSim.Cli -c Release
DOTNET_PROCESSOR_COUNT=1 python scripts/world-optimizer.py \
  --parameters ImportResponse ExportResponse LabourMobility InputDependence ProductionResponse \
    CashRetention InformalityResponse AdjustmentMonths CapitalWear CreditShare FarmExpansion \
    FarmRationing BirthScale MortalityScale MigrationScale UrbanizationScale PowerEfficiencyGain \
    ExtractionPriceResponse CareImpact EducationImpact SkillRetention HealthBurdenPersistence \
    CrimeResponse CoupRisk CoupSuccess ReformRisk ProtestResponse UrbanFertilityGap \
    DefenseUtilization FatalityScale PeaceMomentum NationalConflictPressure RegionalIncidentRisk \
    HybridPressure IntelligenceAdvantage ElectionBias \
  --start 2000 --split 2017 --end 2025 \
  --trials 4 --seed 31 --seeds 2000 42 --tolerance 0.03 \
  --jobs 4 --out .local/world-optimizer-36
```
